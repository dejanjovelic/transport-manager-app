import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { User, UserList, UserListItem } from "../api/users";
import { expectDialogIcon } from "../test/dialogIcon";
import { renderApp } from "../test/renderApp";
import { chooseRowMenuItem, getUserRow } from "../test/userRows";
import {
  createSessionServer,
  reply,
  type Reply,
} from "../test/sessionTestServer";
import {
  rememberedOutcomeHint,
  unknownOutcomeMessage,
  unknownOutcomePasswordNote,
} from "../utils/userWriteFailure";
import { findActiveAccountCount } from "../test/activeAccounts";
import { expectNoPopUp, popUpTexts } from "../test/popUps";

const conflictMessage =
  "Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
const busyMessage =
  "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const roleMessage = "Izabrana uloga nije ispravna.";
const genericFailure = "Uloga korisnika nije sačuvana. Pokušajte ponovo.";
const loadFailure = "Podaci korisnika trenutno nisu dostupni.";
const sessionsHint =
  "Promena uloge završava sve sesije ovog korisnika; korisnik će morati ponovo da se prijavi.";
const dialogName = "Promena uloge korisnika";

function row(
  username: string,
  overrides: Partial<UserListItem> = {},
): UserListItem {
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

function account(overrides: Partial<User> = {}): User {
  return {
    ...row("marko", { firstName: "Marko", lastName: "Marković" }),
    concurrencyStamp: "stamp-1",
    ...overrides,
  };
}

const rejection = (status: number, code: string, message: string): Reply => ({
  status,
  data: { code, message },
});

/** Answers each read and each save with the next reply in order; the last one repeats. */
async function start({
  reads = [{ status: 200, data: account() }],
  saves = [],
}: {
  reads?: Reply[];
  saves?: Reply[];
}) {
  const server = createSessionServer();
  server.on("get /users", (config) =>
    reply(config, { status: 200, data: list }),
  );
  const readReplies = [...reads];
  server.on("get /users/id-marko", (config) =>
    reply(
      config,
      readReplies.length > 1 ? readReplies.shift()! : readReplies[0],
    ),
  );
  const saveReplies = [...saves];
  const bodies: unknown[] = [];
  const headers: unknown[] = [];
  server.on(
    "put /users/id-marko/role",
    (config: InternalAxiosRequestConfig) => {
      bodies.push(JSON.parse(config.data as string));
      headers.push(config.headers["X-CSRF-TOKEN"]);
      return reply(
        config,
        saveReplies.length > 1 ? saveReplies.shift()! : saveReplies[0],
      );
    },
  );
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/korisnici");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await findActiveAccountCount(2, { timeout: 10_000 });
  return { server, bodies, headers, ...rendered };
}

const markoRow = () => getUserRow("marko");
// While a dialog is open, the page underneath is aria-hidden, so role queries must include it.
const hiddenMarkoRow = () =>
  getUserRow("marko", { hidden: true });

/** Opens the dialog and waits until the fresh read has filled the form. */
async function openDialog() {
  await chooseRowMenuItem(markoRow(), "Promeni ulogu");
  const dialog = screen.getByRole("dialog", { name: dialogName });
  await within(dialog).findByLabelText("Uloga");
  return dialog;
}

async function save(dialog: HTMLElement) {
  await userEvent.click(
    within(dialog).getByRole("button", { name: "Sačuvaj" }),
  );
  await waitFor(() =>
    expect(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    ).toBeEnabled(),
  );
}

describe("change role dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("shows the shield icon circle above the title, hidden from screen readers", async () => {
    await start({});

    const dialog = await openDialog();

    expectDialogIcon(dialog, "shield", "info");
  });

  it("reads the account again on every open, even with cached data, and saves the newest stamp", async () => {
    const { server, bodies } = await start({
      reads: [
        { status: 200, data: account() },
        { status: 200, data: account({ concurrencyStamp: "stamp-2" }) },
      ],
      saves: [
        {
          status: 200,
          data: account({ role: "Viewer", concurrencyStamp: "stamp-3" }),
        },
      ],
    });

    let dialog = await openDialog();
    expect(server.calls("get", "/users/id-marko")).toBe(1);
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Otkaži" }),
    );

    dialog = await openDialog();
    expect(server.calls("get", "/users/id-marko")).toBe(2);
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );

    await waitFor(() =>
      expect(
        screen.queryByRole("dialog", { name: dialogName }),
      ).not.toBeInTheDocument(),
    );
    expect(bodies).toEqual([{ role: "Viewer", concurrencyStamp: "stamp-2" }]);
  });

  it("shows the loading text, then the username, the current role, the sessions hint, and focuses the role choice", async () => {
    const { server } = await start({});
    server.state.latencyMs = 100;

    await chooseRowMenuItem(markoRow(), "Promeni ulogu");
    const dialog = screen.getByRole("dialog", { name: dialogName });
    expect(
      within(dialog).getByText("Učitavanje podataka korisnika..."),
    ).toBeInTheDocument();
    expect(within(dialog).queryByLabelText("Uloga")).not.toBeInTheDocument();

    const select = await within(dialog).findByLabelText("Uloga");
    await waitFor(() => expect(select).toHaveFocus());
    expect(select).toHaveValue("Operator");
    expect(within(dialog).getByText("marko")).toBeInTheDocument();
    expect(
      within(dialog).getByText("Operater", { selector: "strong" }),
    ).toBeInTheDocument();
    expect(select).toHaveAccessibleDescription(sessionsHint);
    expect(
      within(dialog)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual(["Izaberite ulogu", "Administrator", "Operater", "Posmatrač"]);
  });

  it("does not move focus back to the role choice when it reloads after a 409", async () => {
    await start({
      reads: [
        { status: 200, data: account() },
        { status: 200, data: account({ concurrencyStamp: "stamp-2" }) },
      ],
      saves: [rejection(409, "USER_VERSION_CONFLICT", conflictMessage)],
    });
    const dialog = await openDialog();
    const saveButton = within(dialog).getByRole("button", { name: "Sačuvaj" });
    saveButton.focus();

    await userEvent.keyboard("{Enter}");
    await waitFor(() =>
      expect(within(dialog).getByRole("alert")).toHaveTextContent(
        conflictMessage,
      ),
    );

    expect(within(dialog).getByLabelText("Uloga")).not.toHaveFocus();
  });

  it("sends the chosen role with the stamp and the anti-forgery header", async () => {
    const { bodies, headers } = await start({
      saves: [{ status: 200, data: account({ role: "Administrator" }) }],
    });
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Administrator",
    );

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );

    await waitFor(() => expect(bodies).toHaveLength(1));
    expect(bodies[0]).toEqual({
      role: "Administrator",
      concurrencyStamp: "stamp-1",
    });
    expect(headers).toEqual(["token"]);
  });

  it("starts with no role chosen for a Neispravna uloga account and requires a choice before sending", async () => {
    const { bodies } = await start({
      reads: [{ status: 200, data: account({ role: null }) }],
      saves: [
        {
          status: 200,
          data: account({ role: "Viewer", concurrencyStamp: "stamp-2" }),
        },
      ],
    });
    const dialog = await openDialog();
    const select = within(dialog).getByLabelText("Uloga");
    expect(select).toHaveValue("");
    expect(within(dialog).getByText("Neispravna uloga")).toBeInTheDocument();

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );
    expect(await within(dialog).findByText(roleMessage)).toHaveClass(
      "field-error",
    );
    expect(select).toHaveAttribute("aria-invalid", "true");
    expect(bodies).toHaveLength(0);

    await userEvent.selectOptions(select, "Viewer");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );
    await waitFor(() =>
      expect(
        screen.queryByRole("dialog", { name: dialogName }),
      ).not.toBeInTheDocument(),
    );
    expect(bodies).toEqual([{ role: "Viewer", concurrencyStamp: "stamp-1" }]);
  });

  it("updates the row and the cached account from the response without reading the list again", async () => {
    const updated = account({ role: "Viewer", concurrencyStamp: "stamp-2" });
    const { server, queryClient } = await start({
      saves: [{ status: 200, data: updated }],
    });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );

    await waitFor(() =>
      expect(
        screen.queryByRole("dialog", { name: dialogName }),
      ).not.toBeInTheDocument(),
    );
    expect(within(markoRow()).getByText("Posmatrač")).toBeInTheDocument();
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(
      updated,
    );
    const cachedLists = queryClient
      .getQueryCache()
      .findAll({ queryKey: ["users", "list"] });
    const cachedRow = (cachedLists[0].state.data as UserList).items.find(
      (item) => item.id === "id-marko",
    );
    expect(cachedRow).not.toHaveProperty("concurrencyStamp");
    expect(server.calls("get", "/users")).toBe(listReads);
    expect(popUpTexts()).toEqual(["Uloga korisnika marko je promenjena."]);
  });

  it("shows no pop-up when the role saved is the one the account already has", async () => {
    // The server's no-op: the same role with the same stamp that was sent.
    const { bodies } = await start({ saves: [{ status: 200, data: account() }] });
    const dialog = await openDialog();
    expect(within(dialog).getByLabelText("Uloga")).toHaveValue("Operator");

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );

    await waitFor(() =>
      expect(
        screen.queryByRole("dialog", { name: dialogName }),
      ).not.toBeInTheDocument(),
    );
    expect(bodies).toEqual([{ role: "Operator", concurrencyStamp: "stamp-1" }]);
    expectNoPopUp();
  });

  it("after a 409 shows the conflict message, resets the choice to the reloaded role, and saves with the new stamp", async () => {
    const reloaded = account({ role: "Viewer", concurrencyStamp: "stamp-2" });
    const { server, bodies, queryClient } = await start({
      reads: [
        { status: 200, data: account() },
        { status: 200, data: reloaded },
      ],
      saves: [
        rejection(409, "USER_VERSION_CONFLICT", conflictMessage),
        {
          status: 200,
          data: account({ role: "Administrator", concurrencyStamp: "stamp-3" }),
        },
      ],
    });
    const listReads = server.calls("get", "/users");
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Administrator",
    );

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(
      conflictMessage,
    );
    expect(server.calls("get", "/users/id-marko")).toBe(2);
    // The chosen role is replaced by the newer state, which the row shows as well.
    expect(within(dialog).getByLabelText("Uloga")).toHaveValue("Viewer");
    expect(
      within(dialog).getByText("Posmatrač", { selector: "strong" }),
    ).toBeInTheDocument();
    expect(within(hiddenMarkoRow()).getByText("Posmatrač")).toBeInTheDocument();
    expect(queryClient.getQueryData(["users", "detail", "id-marko"])).toEqual(
      reloaded,
    );
    expect(server.calls("get", "/users")).toBe(listReads);

    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Administrator",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toEqual({
      role: "Administrator",
      concurrencyStamp: "stamp-2",
    });
  });

  it("after a 409 for a Neispravna uloga account resets the choice to none", async () => {
    await start({
      reads: [
        { status: 200, data: account() },
        {
          status: 200,
          data: account({ role: null, concurrencyStamp: "stamp-2" }),
        },
      ],
      saves: [rejection(409, "USER_VERSION_CONFLICT", conflictMessage)],
    });
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );

    await save(dialog);

    expect(within(dialog).getByLabelText("Uloga")).toHaveValue("");
    expect(
      within(dialog).getByText("Neispravna uloga", { selector: "strong" }),
    ).toBeInTheDocument();
  });

  it("adds the remembered-outcome hint to a 409 after an unknown outcome", async () => {
    await start({
      reads: [
        { status: 200, data: account() },
        { status: 200, data: account({ concurrencyStamp: "stamp-2" }) },
      ],
      saves: [
        "network-error",
        rejection(409, "USER_VERSION_CONFLICT", conflictMessage),
      ],
    });
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );

    await save(dialog);
    await save(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
  });

  it.each([
    [
      "LAST_ACTIVE_ADMINISTRATOR",
      "Mora ostati bar jedan aktivan administrator.",
    ],
    [
      "ACCOUNT_INACTIVE",
      "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.",
    ],
    ["USER_NOT_FOUND", "Korisnik nije pronađen."],
  ])(
    "shows the %s rejection as a form error and keeps the dialog open",
    async (code, message) => {
      await start({
        saves: [
          rejection(code === "USER_NOT_FOUND" ? 404 : 400, code, message),
        ],
      });
      const dialog = await openDialog();
      await userEvent.selectOptions(
        within(dialog).getByLabelText("Uloga"),
        "Viewer",
      );

      await save(dialog);

      expect(within(dialog).getByRole("alert")).toHaveTextContent(message);
      expect(within(dialog).getByLabelText("Uloga")).toHaveValue("Viewer");
    },
  );

  it("shows the own-account rejection as a form error", async () => {
    const message =
      "Ovu radnju nad vašim nalogom može da izvrši drugi administrator.";
    await start({
      saves: [rejection(403, "OWN_ACCOUNT_ACTION_FORBIDDEN", message)],
    });
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(message);
    expectNoPopUp();
  });

  it("shows a role field error beside the field and any other field error as a form error", async () => {
    await start({
      saves: [
        { status: 400, data: { errors: { role: [roleMessage] } } },
        {
          status: 400,
          data: {
            errors: { concurrencyStamp: ["Verzija naloga je obavezna."] },
          },
        },
      ],
    });
    const dialog = await openDialog();

    await save(dialog);
    expect(within(dialog).getByText(roleMessage)).toHaveClass("field-error");
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();

    await save(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailure);
  });

  it("keeps the choice and the dialog open on DATABASE_BUSY and saves again only by hand", async () => {
    const { server } = await start({
      saves: [
        rejection(503, "DATABASE_BUSY", busyMessage),
        {
          status: 200,
          data: account({ role: "Viewer", concurrencyStamp: "stamp-2" }),
        },
      ],
    });
    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(within(dialog).getByLabelText("Uloga")).toHaveValue("Viewer");
    expect(server.calls("put", "/users/id-marko/role")).toBe(1);
    expectNoPopUp();

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );
    await waitFor(() =>
      expect(
        screen.queryByRole("dialog", { name: dialogName }),
      ).not.toBeInTheDocument(),
    );
    expect(server.calls("put", "/users/id-marko/role")).toBe(2);
    expect(popUpTexts()).toEqual(["Uloga korisnika marko je promenjena."]);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])(
    "treats %s as an unknown outcome, marks the list and the account stale, and resends nothing",
    async (_name, outcome) => {
      const { server, queryClient } = await start({ saves: [outcome] });
      const listReads = server.calls("get", "/users");
      const dialog = await openDialog();
      await userEvent.selectOptions(
        within(dialog).getByLabelText("Uloga"),
        "Viewer",
      );

      await save(dialog);

      const alert = within(dialog).getByRole("alert");
      expect(alert).toHaveTextContent(unknownOutcomeMessage);
      expect(alert).not.toHaveTextContent(unknownOutcomePasswordNote);
      expect(within(dialog).getByLabelText("Uloga")).toHaveValue("Viewer");
      const stale = queryClient
        .getQueryCache()
        .findAll({ queryKey: ["users"] });
      expect(stale.some((query) => query.queryKey[1] === "detail")).toBe(true);
      expect(stale.every((query) => query.state.isInvalidated)).toBe(true);
      expect(server.calls("put", "/users/id-marko/role")).toBe(1);
      expect(server.calls("get", "/users")).toBe(listReads);
      expect(server.calls("get", "/users/id-marko")).toBe(1);
      expectNoPopUp();
    },
  );

  it("cannot be closed while a save is in flight, and closes on Escape otherwise", async () => {
    const { server } = await start({
      saves: [
        {
          status: 200,
          data: account({ role: "Viewer", concurrencyStamp: "stamp-2" }),
        },
      ],
    });
    await openDialog();
    await userEvent.keyboard("{Escape}");
    expect(
      screen.queryByRole("dialog", { name: dialogName }),
    ).not.toBeInTheDocument();

    const dialog = await openDialog();
    await userEvent.selectOptions(
      within(dialog).getByLabelText("Uloga"),
      "Viewer",
    );
    server.state.latencyMs = 200;
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Sačuvaj" }),
    );

    expect(
      within(dialog).getByRole("button", { name: "Otkaži" }),
    ).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(
      screen.getByRole("dialog", { name: dialogName }),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(
        screen.queryByRole("dialog", { name: dialogName }),
      ).not.toBeInTheDocument(),
    );
  });

  it("offers a retry when the account cannot be read", async () => {
    const { server } = await start({
      reads: [{ status: 500 }, { status: 200, data: account() }],
    });

    await chooseRowMenuItem(markoRow(), "Promeni ulogu");
    const dialog = screen.getByRole("dialog", { name: dialogName });
    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      loadFailure,
    );
    expect(within(dialog).queryByLabelText("Uloga")).not.toBeInTheDocument();

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Pokušaj ponovo" }),
    );

    const select = await within(dialog).findByLabelText("Uloga");
    expect(select).toHaveValue("Operator");
    await waitFor(() => expect(select).toHaveFocus());
    expect(server.calls("get", "/users/id-marko")).toBe(2);
  });
});
