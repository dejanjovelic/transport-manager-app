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
import { findActiveAccountCount } from "../test/activeAccounts";
import { expectNoPopUp, popUpTexts } from "../test/popUps";

const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const inactiveMessage = "Nalog je neaktivan i ne može se otključati.";
const genericFailure = "Nalog nije otključan. Pokušajte ponovo.";
const dialogName = "Otključavanje korisnika";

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

const list: UserList = {
  items: [
    row("administrator", { role: "Administrator" }),
    row("marko", { firstName: "Marko", lastName: "Marković", isLockedOut: true, mustChangePassword: true }),
  ],
  page: 1,
  pageSize: 25,
  totalCount: 2,
  totalPages: 1,
  activeAccountCount: 2,
};

function unlockedAccount(): User {
  return {
    ...row("marko", { firstName: "Marko", lastName: "Marković", isLockedOut: false, mustChangePassword: true }),
    concurrencyStamp: "stamp-2",
  };
}

const rejection = (status: number, code: string, message: string): Reply => ({
  status,
  data: { code, message },
});

/** Answers each unlock with the next reply in order; the last one repeats. */
async function start({ saves = [] }: { saves?: Reply[] }) {
  const server = createSessionServer();
  server.on("get /users", (config) => reply(config, { status: 200, data: list }));
  const saveReplies = [...saves];
  const bodies: unknown[] = [];
  const headers: unknown[] = [];
  server.on("post /users/id-marko/unlock", (config: InternalAxiosRequestConfig) => {
    bodies.push(config.data);
    headers.push(config.headers["X-CSRF-TOKEN"]);
    return reply(config, saveReplies.length > 1 ? saveReplies.shift()! : saveReplies[0]);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/korisnici");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await findActiveAccountCount(2, { timeout: 10_000 });
  return { server, bodies, headers, ...rendered };
}

const markoRow = () => getUserRow("marko");

async function openDialog() {
  await chooseRowMenuItem(markoRow(), "Otključaj");
  return screen.getByRole("dialog", { name: dialogName });
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Otključaj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Otključaj" })).toBeEnabled());
}

describe("unlock user dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("shows the lock-open icon circle above the title, hidden from screen readers", async () => {
    await start({});

    const dialog = await openDialog();

    expectDialogIcon(dialog, "lock-open", "info");
  });

  it("names the account, says the password and sessions stay, has no input, and focuses Otkaži", async () => {
    await start({});

    const dialog = await openDialog();

    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
    expect(dialog).toHaveTextContent("Lozinka i sesije se ne menjaju.");
    expect(dialog.querySelectorAll("input, textarea, select")).toHaveLength(0);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toHaveFocus();
  });

  it("sends no request until confirmed, and Otkaži closes without one", async () => {
    const { server } = await start({ saves: [{ status: 200, data: unlockedAccount() }] });

    const dialog = await openDialog();
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
    expect(server.calls("post", "/users/id-marko/unlock")).toBe(0);
  });

  it("sends no body with the anti-forgery header, then removes the Zaključan flag and blocks the action", async () => {
    const { server, bodies, headers, queryClient } = await start({
      saves: [{ status: 200, data: unlockedAccount() }],
    });
    const listReads = server.calls("get", "/users");
    expect(within(markoRow()).getByText("Zaključan")).toBeInTheDocument();
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Otključaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(bodies).toEqual([undefined]);
    expect(headers[0]).toEqual(expect.any(String));
    expect(headers[0]).not.toBe("");
    expect(popUpTexts()).toEqual(["Nalog marko je otključan."]);
    // The row is updated from the response without a refetch; the other flag stays.
    expect(within(markoRow()).queryByText("Zaključan")).not.toBeInTheDocument();
    expect(within(markoRow()).getByText("Čeka promenu lozinke")).toBeInTheDocument();
    expect(server.calls("get", "/users")).toBe(listReads);
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(unlockedAccount());
    const unlock = await openRowMenuItem(markoRow(), "Otključaj");
    expect(unlock).toHaveAttribute("aria-disabled", "true");
    expect(unlock).toHaveAccessibleDescription("Nalog nije zaključan.");
  });

  it.each([
    [400, "ACCOUNT_INACTIVE", inactiveMessage],
    [403, "OWN_ACCOUNT_ACTION_FORBIDDEN", "Ovu radnju nad vašim nalogom može da izvrši drugi administrator."],
    [404, "USER_NOT_FOUND", "Korisnik nije pronađen."],
  ])("shows the %i %s rejection as a form error and keeps the dialog open", async (status, code, message) => {
    await start({ saves: [rejection(status, code, message)] });
    const dialog = await openDialog();

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(message);
    expect(alert).not.toHaveTextContent(rememberedOutcomeHint);
    expect(screen.getByRole("dialog", { name: dialogName })).toBeInTheDocument();
    expectNoPopUp();
  });

  it("shows the generic failure for an empty 403 or a server error", async () => {
    await start({ saves: [{ status: 403 }, { status: 500 }] });
    const dialog = await openDialog();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailure);

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailure);
    expectNoPopUp();
  });

  it("keeps the dialog open on DATABASE_BUSY and confirms again only by hand", async () => {
    const { server } = await start({
      saves: [rejection(503, "DATABASE_BUSY", busyMessage), { status: 200, data: unlockedAccount() }],
    });
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(server.calls("post", "/users/id-marko/unlock")).toBe(1);

    await userEvent.click(within(dialog).getByRole("button", { name: "Otključaj" }));
    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(server.calls("post", "/users/id-marko/unlock")).toBe(2);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])("treats %s as an unknown outcome, marks the list stale, and resends nothing", async (_name, outcome) => {
    const { server, queryClient } = await start({ saves: [outcome] });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(unknownOutcomeMessage);
    expect(alert).not.toHaveTextContent(unknownOutcomePasswordNote);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["users", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    // The row is not changed, because the outcome is unknown. The page behind the open dialog is
    // inert, so the row is found outside the accessibility tree.
    const hiddenRow = getUserRow("marko", { hidden: true });
    expect(within(hiddenRow).getByText("Zaključan")).toBeInTheDocument();
    expect(server.calls("post", "/users/id-marko/unlock")).toBe(1);
    expect(server.calls("get", "/users")).toBe(listReads);
  });

  it("after an unknown outcome, a repeated unlock that succeeds as a no-op closes the dialog and updates the row", async () => {
    await start({ saves: ["network-error", { status: 200, data: unlockedAccount() }] });
    const dialog = await openDialog();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomePasswordNote);
    expectNoPopUp();

    await userEvent.click(within(dialog).getByRole("button", { name: "Otključaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(within(markoRow()).queryByText("Zaključan")).not.toBeInTheDocument();
    // An account that was no longer locked is unlocked all the same, so the text is true.
    expect(popUpTexts()).toEqual(["Nalog marko je otključan."]);
  });

  it("cannot be closed while the request is in flight, and closes on Escape otherwise", async () => {
    const { server } = await start({ saves: [{ status: 200, data: unlockedAccount() }] });
    await openDialog();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();

    const dialog = await openDialog();
    server.state.latencyMs = 200;
    await userEvent.click(within(dialog).getByRole("button", { name: "Otključaj" }));

    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otključavanje…" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogName })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
  });
});
