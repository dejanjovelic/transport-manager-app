import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { User, UserList, UserListItem } from "../api/users";
import { renderApp } from "../test/renderApp";
import { getUserRow } from "../test/userRows";
import { createSessionServer, reply, type Reply } from "../test/sessionTestServer";
import { rememberedOutcomeHint, unknownOutcomeMessage, unknownOutcomePasswordNote } from "../utils/userWriteFailure";
import { findActiveAccountCount } from "../test/activeAccounts";
import { expectNoPopUp, popUpTexts } from "../test/popUps";

const conflictMessage = "Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const emailMessage = "E-pošta nije u ispravnom formatu ili je duža od 256 karaktera.";
const firstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
const genericFailure = "Podaci korisnika nisu sačuvani. Pokušajte ponovo.";
const loadFailure = "Podaci korisnika trenutno nisu dostupni.";
const dialogName = "Izmena podataka korisnika";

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
  items: [row("administrator", { role: "Administrator" }), row("marko", { firstName: "Marko", lastName: "Marković" })],
  page: 1,
  pageSize: 25,
  totalCount: 2,
  totalPages: 1,
  activeAccountCount: 2,
};

function account(overrides: Partial<User> = {}): User {
  return {
    ...row("marko", { firstName: "Marko", lastName: "Marković", email: "marko@firma.rs", phoneNumber: "064 111" }),
    concurrencyStamp: "stamp-1",
    ...overrides,
  };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

/** Answers each read and each save with the next reply in order; the last one repeats. */
async function start({ reads = [{ status: 200, data: account() }], saves = [] }: { reads?: Reply[]; saves?: Reply[] }) {
  const server = createSessionServer();
  server.on("get /users", (config) => reply(config, { status: 200, data: list }));
  const readReplies = [...reads];
  server.on("get /users/id-marko", (config) =>
    reply(config, readReplies.length > 1 ? readReplies.shift()! : readReplies[0]),
  );
  const saveReplies = [...saves];
  const bodies: unknown[] = [];
  const headers: unknown[] = [];
  server.on("put /users/id-marko/profile", (config: InternalAxiosRequestConfig) => {
    bodies.push(JSON.parse(config.data as string));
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
// While a dialog is open, the page underneath is aria-hidden, so role queries must include it.
const hiddenMarkoRow = () => getUserRow("marko", { hidden: true });

/** Opens the dialog and waits until the fresh read has filled the form. */
async function openDialog() {
  await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
  const dialog = screen.getByRole("dialog", { name: dialogName });
  await within(dialog).findByLabelText("Ime");
  return dialog;
}

async function save(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

async function replaceText(element: HTMLElement, text: string) {
  await userEvent.clear(element);
  if (text !== "") {
    await userEvent.type(element, text, { delay: null });
  }
}

describe("edit profile dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as the side panel without an icon, with focus on the panel itself while loading", async () => {
    const { server } = await start({});
    server.state.latencyMs = 100;

    await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
    const dialog = screen.getByRole("dialog", { name: dialogName });

    expect(dialog).toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon")).toBeNull();
    expect(within(dialog).getByText("Učitavanje podataka korisnika...")).toBeInTheDocument();
    expect(dialog).toHaveFocus();
    expect(within(dialog).getByRole("button", { name: "Zatvori" })).not.toHaveFocus();
    await within(dialog).findByLabelText("Ime");
  });

  it("moves focus to Ime without scrolling when the form appears", async () => {
    const { server } = await start({});
    server.state.latencyMs = 100;
    await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
    const dialog = screen.getByRole("dialog", { name: dialogName });
    const focus = vi.spyOn(HTMLElement.prototype, "focus");

    const firstName = await within(dialog).findByLabelText("Ime");
    await waitFor(() => expect(firstName).toHaveFocus());

    const calls = focus.mock.calls.filter((_, index) => focus.mock.instances[index] === firstName);
    expect(calls).toEqual([[{ preventScroll: true }]]);
    focus.mockRestore();
  });

  it("closes on ✕ (Zatvori) and discards the typed input", async () => {
    await start({});
    let dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Ime"), "Petar");

    await userEvent.click(within(dialog).getByRole("button", { name: "Zatvori" }));

    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
    dialog = await openDialog();
    expect(within(dialog).getByLabelText("Ime")).toHaveValue("Marko");
  });

  it("closes on ✕ while the account is still loading", async () => {
    const { server } = await start({});
    server.state.latencyMs = 200;
    await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
    const dialog = screen.getByRole("dialog", { name: dialogName });

    await userEvent.click(within(dialog).getByRole("button", { name: "Zatvori" }));

    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
  });

  it("reads the account again on every open, even with cached data, and saves the newest stamp", async () => {
    const { server, bodies, queryClient } = await start({
      reads: [{ status: 200, data: account() }, { status: 200, data: account({ concurrencyStamp: "stamp-2" }) }],
      saves: [{ status: 200, data: account({ concurrencyStamp: "stamp-3" }) }],
    });

    let dialog = await openDialog();
    expect(server.calls("get", "/users/id-marko")).toBe(1);
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(account());
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    dialog = await openDialog();
    expect(server.calls("get", "/users/id-marko")).toBe(2);
    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(bodies).toEqual([
      {
        firstName: "Marko",
        lastName: "Marković",
        email: "marko@firma.rs",
        phoneNumber: "064 111",
        concurrencyStamp: "stamp-2",
      },
    ]);
  });

  it("shows the loading text until the fresh read arrives, then the loaded values and the username as text", async () => {
    const { server } = await start({});
    server.state.latencyMs = 100;

    await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
    const dialog = screen.getByRole("dialog", { name: dialogName });
    expect(within(dialog).getByText("Učitavanje podataka korisnika...")).toBeInTheDocument();
    expect(within(dialog).queryByLabelText("Ime")).not.toBeInTheDocument();

    expect(await within(dialog).findByLabelText("Ime")).toHaveValue("Marko");
    expect(within(dialog).getByLabelText("Prezime")).toHaveValue("Marković");
    expect(within(dialog).getByLabelText("E-pošta")).toHaveValue("marko@firma.rs");
    expect(within(dialog).getByLabelText("Broj telefona")).toHaveValue("064 111");
    expect(within(dialog).getByText("marko")).toBeInTheDocument();
    expect(within(dialog).queryByLabelText("Korisničko ime")).not.toBeInTheDocument();
  });

  it("moves focus to the first field when the form appears after loading", async () => {
    const { server } = await start({});
    server.state.latencyMs = 100;

    await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
    const dialog = screen.getByRole("dialog", { name: dialogName });

    const firstName = await within(dialog).findByLabelText("Ime");
    await waitFor(() => expect(firstName).toHaveFocus());
  });

  it("does not move focus back to the first field when it reloads after a 409", async () => {
    await start({
      reads: [{ status: 200, data: account() }, { status: 200, data: account({ concurrencyStamp: "stamp-2" }) }],
      saves: [rejection(409, "USER_VERSION_CONFLICT", conflictMessage)],
    });
    const dialog = await openDialog();
    within(dialog).getByRole("button", { name: "Sačuvaj" }).focus();

    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(within(dialog).getByRole("alert")).toHaveTextContent(conflictMessage));

    expect(within(dialog).getByLabelText("Ime")).not.toHaveFocus();
  });

  it("sends the edited fields with the stamp and the anti-forgery header, without a username", async () => {
    const { bodies, headers } = await start({ saves: [{ status: 200, data: account({ concurrencyStamp: "stamp-2" }) }] });
    const dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Prezime"), "Novaković");
    await replaceText(within(dialog).getByLabelText("Broj telefona"), "");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    expect(bodies[0]).toEqual({
      firstName: "Marko",
      lastName: "Novaković",
      email: "marko@firma.rs",
      phoneNumber: "",
      concurrencyStamp: "stamp-1",
    });
    expect(headers).toEqual(["token"]);
  });

  it("updates the row and the cached account from the response without reading the list again", async () => {
    const updated = account({ lastName: "Novaković", email: null, concurrencyStamp: "stamp-2" });
    const { server, queryClient } = await start({ saves: [{ status: 200, data: updated }] });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Prezime"), "Novaković");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(within(markoRow()).getByText("Marko Novaković")).toBeInTheDocument();
    expect(markoRow()).not.toHaveTextContent("marko@firma.rs");
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(updated);
    const cachedLists = queryClient.getQueryCache().findAll({ queryKey: ["users", "list"] });
    expect(cachedLists.every((query) => !query.state.isInvalidated)).toBe(true);
    const cachedRow = (cachedLists[0].state.data as UserList).items.find((item) => item.id === "id-marko");
    expect(cachedRow).not.toHaveProperty("concurrencyStamp");
    expect(server.calls("get", "/users")).toBe(listReads);
    expect(popUpTexts()).toEqual(["Podaci korisnika marko su sačuvani."]);
  });

  it("confirms with the pop-up also a save that changed nothing", async () => {
    // The server's no-op: the same data with the same stamp.
    const { bodies } = await start({ saves: [{ status: 200, data: account() }] });
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Podaci korisnika marko su sačuvani."]);
  });

  it("shows field errors beside their fields and a field it does not show as a form error", async () => {
    await start({
      saves: [
        { status: 400, data: { errors: { email: [emailMessage], firstName: [firstNameMessage] } } },
        { status: 400, data: { errors: { concurrencyStamp: ["Verzija naloga je obavezna."] } } },
      ],
    });
    const dialog = await openDialog();

    await save(dialog);
    expect(within(dialog).getByLabelText("E-pošta")).toHaveAttribute("aria-invalid", "true");
    expect(within(dialog).getByText(emailMessage)).toHaveClass("field-error");
    expect(within(dialog).getByLabelText("Ime")).toHaveAttribute("aria-invalid", "true");
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();

    await save(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailure);
  });

  it("checks that the names are filled before sending anything", async () => {
    const { bodies } = await start({});
    const dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Ime"), "   ");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    expect(await within(dialog).findByText(firstNameMessage)).toBeInTheDocument();
    expect(bodies).toHaveLength(0);
  });

  it("after a 409 shows the conflict message, reloads the account, and saves again with the new stamp", async () => {
    const reloaded = account({ firstName: "Marija", email: null, concurrencyStamp: "stamp-2" });
    const { server, bodies, queryClient } = await start({
      reads: [{ status: 200, data: account() }, { status: 200, data: reloaded }],
      saves: [rejection(409, "USER_VERSION_CONFLICT", conflictMessage), { status: 200, data: reloaded }],
    });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Ime"), "Uneto");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(server.calls("get", "/users/id-marko")).toBe(2);
    // The typed value is replaced by the newer state, which the row shows as well.
    expect(within(dialog).getByLabelText("Ime")).toHaveValue("Marija");
    expect(within(dialog).getByLabelText("E-pošta")).toHaveValue("");
    expect(within(hiddenMarkoRow()).getByText("Marija Marković")).toBeInTheDocument();
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(reloaded);
    expect(server.calls("get", "/users")).toBe(listReads);

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toMatchObject({ firstName: "Marija", email: "", concurrencyStamp: "stamp-2" });
  });

  it("reloads after a 409 even when the account is no longer in the list's current page or filter", async () => {
    const reloaded = account({ lastName: "Drugi", concurrencyStamp: "stamp-2" });
    const { server, queryClient } = await start({
      reads: [{ status: 200, data: account() }, { status: 200, data: reloaded }],
      saves: [rejection(409, "USER_VERSION_CONFLICT", conflictMessage)],
    });
    const dialog = await openDialog();
    // The list no longer contains the account, as after a filter or page change.
    for (const query of queryClient.getQueryCache().findAll({ queryKey: ["users", "list"] })) {
      queryClient.setQueryData(query.queryKey, { ...list, items: [list.items[0]] });
    }

    await save(dialog);

    expect(server.calls("get", "/users/id-marko")).toBe(2);
    expect(within(dialog).getByLabelText("Prezime")).toHaveValue("Drugi");
    expect(within(dialog).getByRole("alert")).toHaveTextContent(conflictMessage);
  });

  it("adds the remembered-outcome hint to a 409 after an unknown outcome", async () => {
    await start({
      reads: [{ status: 200, data: account() }, { status: 200, data: account({ concurrencyStamp: "stamp-2" }) }],
      saves: ["network-error", rejection(409, "USER_VERSION_CONFLICT", conflictMessage)],
    });
    const dialog = await openDialog();

    await save(dialog);
    await save(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
  });

  it("shows a 409 without the hint when no earlier attempt had an unknown outcome", async () => {
    await start({ saves: [rejection(409, "USER_VERSION_CONFLICT", conflictMessage)] });
    const dialog = await openDialog();

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
  });

  it("shows the inactive-account rejection as a form error", async () => {
    const inactive = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";
    await start({ saves: [rejection(400, "ACCOUNT_INACTIVE", inactive)] });
    const dialog = await openDialog();

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(inactive);
    expectNoPopUp();
  });

  it("keeps the input and the dialog open on DATABASE_BUSY and saves again only by hand", async () => {
    const { server } = await start({
      saves: [rejection(503, "DATABASE_BUSY", busyMessage), { status: 200, data: account({ concurrencyStamp: "stamp-2" }) }],
    });
    const dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Ime"), "Uneto");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(within(dialog).getByLabelText("Ime")).toHaveValue("Uneto");
    expect(server.calls("put", "/users/id-marko/profile")).toBe(1);
    expectNoPopUp();

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
    expect(server.calls("put", "/users/id-marko/profile")).toBe(2);
    expect(popUpTexts()).toEqual(["Podaci korisnika marko su sačuvani."]);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])("treats %s as an unknown outcome, marks the list and the account stale, and resends nothing", async (_name, outcome) => {
    const { server, queryClient } = await start({ saves: [outcome] });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();
    await replaceText(within(dialog).getByLabelText("Ime"), "Uneto");

    await save(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(unknownOutcomeMessage);
    expect(alert).not.toHaveTextContent(unknownOutcomePasswordNote);
    expect(within(dialog).getByLabelText("Ime")).toHaveValue("Uneto");
    const stale = queryClient.getQueryCache().findAll({ queryKey: ["users"] });
    expect(stale.some((query) => query.queryKey[1] === "detail")).toBe(true);
    expect(stale.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("put", "/users/id-marko/profile")).toBe(1);
    expect(server.calls("get", "/users")).toBe(listReads);
    expect(server.calls("get", "/users/id-marko")).toBe(1);
    expectNoPopUp();
  });

  it("cannot be closed while a save is in flight", async () => {
    const { server } = await start({ saves: [{ status: 200, data: account({ concurrencyStamp: "stamp-2" }) }] });
    const dialog = await openDialog();
    server.state.latencyMs = 200;

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Zatvori" })).toBeDisabled();
    await userEvent.click(within(dialog).getByRole("button", { name: "Zatvori" }));
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogName })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument());
  });

  it("closes on Escape when no save is in flight", async () => {
    await start({});
    await openDialog();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("dialog", { name: dialogName })).not.toBeInTheDocument();
  });

  it("offers a retry when the account cannot be read", async () => {
    const { server } = await start({ reads: [{ status: 500 }, { status: 200, data: account() }] });

    await userEvent.click(within(markoRow()).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
    const dialog = screen.getByRole("dialog", { name: dialogName });
    expect(await within(dialog).findByRole("alert")).toHaveTextContent(loadFailure);
    expect(within(dialog).queryByLabelText("Ime")).not.toBeInTheDocument();

    await userEvent.click(within(dialog).getByRole("button", { name: "Pokušaj ponovo" }));

    expect(await within(dialog).findByLabelText("Ime")).toHaveValue("Marko");
    expect(server.calls("get", "/users/id-marko")).toBe(2);
  });
});
