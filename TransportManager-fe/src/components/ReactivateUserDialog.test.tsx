import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { User, UserList, UserListItem } from "../api/users";
import { expectDialogIcon } from "../test/dialogIcon";
import { renderApp } from "../test/renderApp";
import { chooseRowMenuItem, getUserRow, openRowMenuItem } from "../test/userRows";
import { createSessionServer, reply, type Reply } from "../test/sessionTestServer";
import {
  rememberedOutcomeHint,
  rememberedOutcomePasswordNote,
  unknownOutcomeMessage,
  unknownOutcomePasswordNote,
} from "../utils/userWriteFailure";
import { findActiveAccountCount, shownActiveAccountCount } from "../test/activeAccounts";
import { expectNoPopUp } from "../test/popUps";

const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const alreadyActiveMessage = "Nalog je već aktivan.";
const limitMessage = "Dostignut je najveći dozvoljeni broj aktivnih naloga.";
const limitExplanation =
  "Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";
const genericFailure = "Nalog nije ponovo aktiviran. Pokušajte ponovo.";
const dialogName = "Ponovna aktivacija korisnika";
const temporaryPassword = "Ab3#kmnpQrst";

function row(username: string, overrides: Partial<UserListItem> = {}): UserListItem {
  return {
    id: `id-${username}`,
    username,
    firstName: "Ime",
    lastName: "Prezime",
    role: "Operator",
    isActive: true,
    email: null,
    phoneNumber: null,
    isLockedOut: false,
    mustChangePassword: false,
    ...overrides,
  };
}

function listWith(activeAccountCount: number): UserList {
  return {
    items: [
      row("administrator", { role: "Administrator" }),
      // Deactivated while locked; a reactivation clears both.
      row("jovan", { firstName: "Jovan", lastName: "Jovanović", isActive: false, isLockedOut: true }),
    ],
    page: 1,
    pageSize: 25,
    totalCount: 2,
    totalPages: 1,
    activeAccountCount,
  };
}

function reactivatedAccount(): User {
  return {
    ...row("jovan", { firstName: "Jovan", lastName: "Jovanović", mustChangePassword: true }),
    concurrencyStamp: "stamp-2",
  };
}

const success: Reply = { status: 200, data: { user: reactivatedAccount(), temporaryPassword } };

const rejection = (status: number, code: string, message: string): Reply => ({
  status,
  data: { code, message },
});

/** Answers each reactivation with the next reply in order; the last one repeats. */
async function start({ saves = [], activeAccountCount = 1 }: { saves?: Reply[]; activeAccountCount?: number }) {
  const server = createSessionServer();
  server.on("get /users", (config) => reply(config, { status: 200, data: listWith(activeAccountCount) }));
  const saveReplies = [...saves];
  const bodies: unknown[] = [];
  const headers: unknown[] = [];
  server.on("post /users/id-jovan/reactivate", (config: InternalAxiosRequestConfig) => {
    bodies.push(config.data);
    headers.push(config.headers["X-CSRF-TOKEN"]);
    return reply(config, saveReplies.length > 1 ? saveReplies.shift()! : saveReplies[0]);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/korisnici");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await findActiveAccountCount(activeAccountCount, { timeout: 10_000 });
  return { server, bodies, headers, ...rendered };
}

const jovanRow = () => getUserRow("jovan");

async function openDialog() {
  await chooseRowMenuItem(jovanRow(), "Ponovo aktiviraj");
  return screen.getByRole("dialog", { name: dialogName });
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Aktiviraj" })).toBeEnabled());
}

describe("reactivate user dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("shows the user-check icon circle above the title, hidden from screen readers", async () => {
    await start({});

    const dialog = await openDialog();

    expectDialogIcon(dialog, "user-check", "success");
  });

  it("names the account, explains the new password, has no input, and focuses Otkaži", async () => {
    await start({});

    const dialog = await openDialog();

    expect(within(dialog).getByText("jovan", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Jovan Jovanović)");
    expect(dialog).toHaveTextContent("Korisnik dobija novu privremenu lozinku");
    expect(dialog).toHaveTextContent("Prethodna lozinka više ne važi.");
    expect(dialog.querySelectorAll("input, textarea, select")).toHaveLength(0);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toHaveFocus();
  });

  it("sends no request until confirmed, and Otkaži closes without one", async () => {
    const { server } = await start({ saves: [success] });

    const dialog = await openDialog();
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
    expect(server.calls("post", "/users/id-jovan/reactivate")).toBe(0);
  });

  it("sends no body with the anti-forgery header, opens the one-time dialog, and caches only the user", async () => {
    const { server, bodies, headers, queryClient } = await start({ saves: [success] });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

    const passwordDialog = await screen.findByRole("dialog", { name: "Privremena lozinka" });
    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
    expect(within(passwordDialog).getByText("jovan")).toBeInTheDocument();
    expect(within(passwordDialog).getByText(temporaryPassword)).toBeInTheDocument();
    expect(bodies).toEqual([undefined]);
    expect(headers[0]).toEqual(expect.any(String));
    expect(headers[0]).not.toBe("");
    expect(queryClient.getQueryData(["users", "detail", "id-jovan"])).toEqual(reactivatedAccount());
    // The password reaches the one-time dialog only, never the query cache.
    expect(JSON.stringify(queryClient.getQueryCache().getAll().map((query) => query.state.data))).not.toContain(
      temporaryPassword,
    );

    // The page behind the one-time dialog is inert, so the row is inspected after it closes.
    await userEvent.click(within(passwordDialog).getByRole("button", { name: "Lozinka je kopirana, zatvori" }));
    // The row is updated in place without a list read, and the count includes the account again.
    expect(within(jovanRow()).getByText("Aktivan")).toBeInTheDocument();
    expect(within(jovanRow()).getByText("Čeka promenu lozinke")).toBeInTheDocument();
    expect(within(jovanRow()).queryByText("Zaključan")).not.toBeInTheDocument();
    expect(shownActiveAccountCount()).toBe("2 / 6");
    expect(server.calls("get", "/users")).toBe(listReads);
    // The one-time dialog was the confirmation; no pop-up follows.
    expectNoPopUp();
    // The status action in the menu of the now active row is the deactivation again.
    expect(await openRowMenuItem(jovanRow(), "Deaktiviraj")).toBeInTheDocument();
    expect(within(jovanRow()).queryByRole("menuitem", { name: "Ponovo aktiviraj" })).not.toBeInTheDocument();
  });

  it("blocks the reactivation of the other deactivated accounts at once when the success reaches six", async () => {
    const server = createSessionServer();
    server.on("get /users", (config) =>
      reply(config, {
        status: 200,
        data: {
          ...listWith(5),
          items: [...listWith(5).items, row("milan", { isActive: false })],
          totalCount: 3,
        },
      }),
    );
    server.on("post /users/id-jovan/reactivate", (config) => reply(config, success));
    api.defaults.adapter = server.adapter;
    renderApp("/korisnici");
    await findActiveAccountCount(5, { timeout: 10_000 });
    const milanReactivate = () => openRowMenuItem(getUserRow("milan"), "Ponovo aktiviraj");
    expect(await milanReactivate()).not.toHaveAttribute("aria-disabled");
    await userEvent.keyboard("{Escape}");

    const dialog = await openDialog();
    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));
    const passwordDialog = await screen.findByRole("dialog", { name: "Privremena lozinka" });
    await userEvent.click(within(passwordDialog).getByRole("button", { name: "Lozinka je kopirana, zatvori" }));

    expect(shownActiveAccountCount()).toBe("6 / 6");
    expect(screen.getByRole("button", { name: "Novi korisnik" })).toHaveAttribute("aria-disabled", "true");
    // In the menu, the blocked item keeps its reason as visible text linked to it.
    const blocked = await milanReactivate();
    expect(blocked).toHaveAttribute("aria-disabled", "true");
    expect(blocked).toHaveAccessibleDescription(limitExplanation);
  });

  it.each([
    [400, "ACCOUNT_ALREADY_ACTIVE", alreadyActiveMessage],
    [400, "ACTIVE_ACCOUNT_LIMIT_REACHED", limitMessage],
    [404, "USER_NOT_FOUND", "Korisnik nije pronađen."],
  ])("shows the %i %s rejection as a form error and keeps the dialog open", async (status, code, message) => {
    await start({ saves: [rejection(status, code, message)] });
    const dialog = await openDialog();

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(message);
    expect(alert).not.toHaveTextContent(rememberedOutcomeHint);
    expect(screen.getByRole("dialog", { name: dialogName })).toBeInTheDocument();
    expect(screen.queryByRole("dialog", { name: "Privremena lozinka" })).not.toBeInTheDocument();
  });

  it("shows the generic failure for an empty 403 or a server error", async () => {
    await start({ saves: [{ status: 403 }, { status: 500 }] });
    const dialog = await openDialog();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailure);

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailure);
  });

  it("keeps the dialog open on DATABASE_BUSY and confirms again only by hand", async () => {
    const { server } = await start({ saves: [rejection(503, "DATABASE_BUSY", busyMessage), success] });
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(server.calls("post", "/users/id-jovan/reactivate")).toBe(1);

    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));
    await screen.findByRole("dialog", { name: "Privremena lozinka" });
    expect(server.calls("post", "/users/id-jovan/reactivate")).toBe(2);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])("treats %s as an unknown outcome with the password note, marks the list stale, and resends nothing", async (_name, outcome) => {
    const { server, queryClient } = await start({ saves: [outcome] });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(unknownOutcomeMessage);
    expect(alert).toHaveTextContent(unknownOutcomePasswordNote);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["users", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    // The count is not changed, because the outcome is unknown.
    expect(shownActiveAccountCount()).toBe("1 / 6");
    expect(server.calls("post", "/users/id-jovan/reactivate")).toBe(1);
    expect(server.calls("get", "/users")).toBe(listReads);
  });

  it("adds the remembered-outcome hint and its password note to ACCOUNT_ALREADY_ACTIVE after an unknown outcome", async () => {
    await start({ saves: ["network-error", rejection(400, "ACCOUNT_ALREADY_ACTIVE", alreadyActiveMessage)] });
    const dialog = await openDialog();

    await confirm(dialog);
    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(alreadyActiveMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(alert).toHaveTextContent(rememberedOutcomePasswordNote);
    expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
  });

  it("cannot be closed while the request is in flight, and closes on Escape otherwise", async () => {
    const { server } = await start({ saves: [success] });
    await openDialog();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();

    const dialog = await openDialog();
    server.state.latencyMs = 200;
    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Aktivacija…" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogName })).toBeInTheDocument();
    await screen.findByRole("dialog", { name: "Privremena lozinka" });
  });
});
