import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { User, UserList, UserListItem } from "../api/users";
import { expectDialogIcon } from "../test/dialogIcon";
import { renderApp } from "../test/renderApp";
import { getUserRow } from "../test/userRows";
import { createSessionServer, reply, type Reply } from "../test/sessionTestServer";
import {
  rememberedOutcomeHint,
  rememberedOutcomePasswordNote,
  unknownOutcomeMessage,
  unknownOutcomePasswordNote,
} from "../utils/userWriteFailure";
import { findActiveAccountCount, shownActiveAccountCount } from "../test/activeAccounts";
import { expectNoPopUp, popUpTexts } from "../test/popUps";

const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const alreadyInactiveMessage = "Nalog je već neaktivan.";
const genericFailure = "Nalog nije deaktiviran. Pokušajte ponovo.";
const dialogName = "Deaktivacija korisnika";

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
    row("marko", { firstName: "Marko", lastName: "Marković" }),
  ],
  page: 1,
  pageSize: 25,
  totalCount: 2,
  totalPages: 1,
  activeAccountCount: 2,
};

function deactivatedAccount(): User {
  return {
    ...row("marko", { firstName: "Marko", lastName: "Marković", isActive: false }),
    concurrencyStamp: "stamp-2",
  };
}

const rejection = (status: number, code: string, message: string): Reply => ({
  status,
  data: { code, message },
});

/** Answers each deactivation with the next reply in order; the last one repeats. */
async function start({ saves = [] }: { saves?: Reply[] }) {
  const server = createSessionServer();
  server.on("get /users", (config) => reply(config, { status: 200, data: list }));
  const saveReplies = [...saves];
  const bodies: unknown[] = [];
  const headers: unknown[] = [];
  server.on("post /users/id-marko/deactivate", (config: InternalAxiosRequestConfig) => {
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
  await userEvent.click(within(markoRow()).getByRole("button", { name: "Deaktiviraj" }));
  return screen.getByRole("dialog", { name: dialogName });
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Deaktiviraj" })).toBeEnabled());
}

describe("deactivate user dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("shows the user-minus icon circle above the title, hidden from screen readers", async () => {
    await start({});

    const dialog = await openDialog();

    expectDialogIcon(dialog, "user-minus", "warn");
    expect(within(dialog).getByRole("button", { name: "Deaktiviraj" })).toHaveClass("danger");
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).not.toHaveClass("danger");
  });

  it("names the account, explains the consequences, has no reason field, and focuses Otkaži", async () => {
    await start({});

    const dialog = await openDialog();

    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
    expect(dialog).toHaveTextContent("sve njegove sesije biće odmah završene");
    expect(within(dialog).queryByRole("textbox")).not.toBeInTheDocument();
    expect(dialog.querySelectorAll("input, textarea, select")).toHaveLength(0);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toHaveFocus();
  });

  it("sends no request until confirmed, and Otkaži closes without one", async () => {
    const { server } = await start({ saves: [{ status: 200, data: deactivatedAccount() }] });

    const dialog = await openDialog();
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
    expect(server.calls("post", "/users/id-marko/deactivate")).toBe(0);
  });

  it("sends no body with the anti-forgery header, then updates the row in place and lowers the active count", async () => {
    const { server, bodies, headers, queryClient } = await start({
      saves: [{ status: 200, data: deactivatedAccount() }],
    });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(bodies).toEqual([undefined]);
    expect(headers[0]).toEqual(expect.any(String));
    expect(headers[0]).not.toBe("");
    expect(popUpTexts()).toEqual(["Nalog marko je deaktiviran."]);
    // The row stays in the active view until the list is read again, now marked inactive.
    expect(within(markoRow()).getByText("Neaktivan")).toBeInTheDocument();
    expect(shownActiveAccountCount()).toBe("1 / 6");
    expect(server.calls("get", "/users")).toBe(listReads);
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(deactivatedAccount());
    // The row's edit action is blocked at once, and the status action becomes the reactivation.
    expect(within(markoRow()).queryByRole("button", { name: "Deaktiviraj" })).not.toBeInTheDocument();
    expect(within(markoRow()).getByRole("button", { name: "Ponovo aktiviraj" })).not.toHaveAttribute("aria-disabled");
    expect(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" })).toHaveAttribute("aria-disabled", "true");
  });

  it.each([
    [400, "ACCOUNT_ALREADY_INACTIVE", alreadyInactiveMessage],
    [400, "LAST_ACTIVE_ADMINISTRATOR", "Mora ostati bar jedan aktivan administrator."],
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
      saves: [rejection(503, "DATABASE_BUSY", busyMessage), { status: 200, data: deactivatedAccount() }],
    });
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(server.calls("post", "/users/id-marko/deactivate")).toBe(1);
    expectNoPopUp();

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(server.calls("post", "/users/id-marko/deactivate")).toBe(2);
    expect(popUpTexts()).toEqual(["Nalog marko je deaktiviran."]);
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
    // The count is not changed, because the outcome is unknown.
    expect(shownActiveAccountCount()).toBe("2 / 6");
    expect(server.calls("post", "/users/id-marko/deactivate")).toBe(1);
    expect(server.calls("get", "/users")).toBe(listReads);
  });

  it("adds the remembered-outcome hint, without the password note, to ACCOUNT_ALREADY_INACTIVE after an unknown outcome", async () => {
    await start({
      saves: ["network-error", rejection(400, "ACCOUNT_ALREADY_INACTIVE", alreadyInactiveMessage)],
    });
    const dialog = await openDialog();

    await confirm(dialog);
    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(alreadyInactiveMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(alert).not.toHaveTextContent(rememberedOutcomePasswordNote);
    expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
  });

  it("cannot be closed while the request is in flight, and closes on Escape otherwise", async () => {
    const { server } = await start({ saves: [{ status: 200, data: deactivatedAccount() }] });
    await openDialog();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();

    const dialog = await openDialog();
    server.state.latencyMs = 200;
    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Deaktivacija…" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogName })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
  });
});
