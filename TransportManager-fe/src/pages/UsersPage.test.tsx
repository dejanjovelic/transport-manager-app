import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { UserList, UserListItem } from "../api/users";
import { loginNotices } from "../routes/loginNotices";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const forbiddenMessage = "Nemate pravo pristupa ovoj stranici.";
const unavailableMessage = "Lista korisnika trenutno nije dostupna.";
const warningText = /Aktivno je \d+ naloga, a dozvoljeno je najviše 6\./;

/**
 * A button blocked by a rule stays focusable (`aria-disabled`, not `disabled`), its reason is
 * a tooltip linked through `aria-describedby`, and a click, Enter, or Space opens nothing.
 */
async function expectBlockedByRule(button: HTMLElement, reason: string) {
  expect(button).not.toBeDisabled();
  expect(button).toHaveAttribute("aria-disabled", "true");
  expect(button).toHaveAccessibleDescription(reason);
  const tooltip = document.getElementById(button.getAttribute("aria-describedby")!);
  expect(tooltip).toHaveAttribute("role", "tooltip");
  expect(tooltip).toHaveTextContent(reason);
  await userEvent.click(button);
  expect(button).toHaveFocus();
  await userEvent.keyboard("{Enter}");
  await userEvent.keyboard(" ");
  expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
}

function row(overrides: Partial<UserListItem> & Pick<UserListItem, "username">): UserListItem {
  return {
    id: `id-${overrides.username}`,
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

function list(items: UserListItem[], overrides: Partial<UserList> = {}): UserList {
  return {
    items,
    page: 1,
    pageSize: 25,
    totalCount: items.length,
    totalPages: items.length === 0 ? 0 : 1,
    activeAccountCount: items.length,
    ...overrides,
  };
}

function start(route: string, options: { role?: string; users?: (config: InternalAxiosRequestConfig) => Reply } = {}) {
  const server = createSessionServer();
  if (options.role !== undefined) {
    const role = options.role;
    server.on("get /auth/session", (config) =>
      reply(config, {
        status: 200,
        data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime },
      }),
    );
  }
  const users = options.users ?? (() => ({ status: 200, data: list([row({ username: "administrator" })]) }));
  server.on("get /users", (config) => reply(config, users(config)));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

describe("user list page", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(["Operator", "Viewer"])("sends a normal %s session to the home page without a message", async (role) => {
    const { server } = start("/korisnici", { role });

    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Korisnici" })).not.toBeInTheDocument();
    expect(screen.queryByText(forbiddenMessage)).not.toBeInTheDocument();
    expect(server.calls("get", "/users")).toBe(0);
  });

  it("shows every column, the role and status labels, the flags and the invalid-role marker", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({
            username: "administrator",
            firstName: "Petar",
            lastName: "Petrović",
            role: "Administrator",
            email: "petar@example.com",
            phoneNumber: "011 123 456",
          }),
          row({ username: "operater", firstName: "Ana", lastName: "Anić", role: "Operator", isLockedOut: true }),
          row({ username: "posmatrac", firstName: "Đorđe", lastName: "Đorđević", role: "Viewer", mustChangePassword: true }),
          row({ username: "bezuloge", firstName: "Nikola", lastName: "Nikolić", role: null }),
        ]),
      }),
    });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Korisničko ime",
      "Ime i prezime",
      "Uloga",
      "Status",
      "E-pošta",
      "Telefon",
      "Oznake",
      "Radnje",
    ]);
    const cells = (username: string) =>
      within(screen.getByRole("row", { name: new RegExp(`^${username} `) }))
        .getAllByRole("cell")
        .map((cell) => cell.textContent);
    // The session's own row (administrator) also explains why its role cannot be changed, why its
    // password cannot be reset, why it cannot be unlocked, and why it cannot be deactivated here.
    // An account that is not locked explains why the unlock is blocked; a locked one does not.
    const actions = "Izmeni podatkePromeni uloguResetuj lozinkuOtključajNalog nije zaključan.Deaktiviraj";
    expect(cells("administrator")).toEqual([
      "administrator", "Petar Petrović", "Administrator", "Aktivan", "petar@example.com", "011 123 456", "",
      "Izmeni podatkePromeni uloguUlogu vašeg naloga može da promeni drugi administrator."
        + "Resetuj lozinkuLozinku vašeg naloga može da resetuje drugi administrator. "
        + "Svoju lozinku menjate preko veze Promeni lozinku."
        + "OtključajVaš nalog može da otključa drugi administrator."
        + "DeaktivirajVaš nalog može da deaktivira drugi administrator.",
    ]);
    expect(cells("operater")).toEqual([
      "operater", "Ana Anić", "Operater", "Aktivan", "", "", "Zaključan",
      "Izmeni podatkePromeni uloguResetuj lozinkuOtključajDeaktiviraj",
    ]);
    expect(cells("posmatrac")).toEqual([
      "posmatrac", "Đorđe Đorđević", "Posmatrač", "Aktivan", "", "", "Čeka promenu lozinke", actions,
    ]);
    expect(cells("bezuloge")).toEqual(["bezuloge", "Nikola Nikolić", "Neispravna uloga", "Aktivan", "", "", "", actions]);
  });

  it("shows the active-account count without a warning at six active accounts", async () => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" })], { activeAccountCount: 6 }) }),
    });

    expect(await screen.findByText("Aktivnih naloga: 6")).toBeInTheDocument();
    expect(screen.queryByText(warningText)).not.toBeInTheDocument();
  });

  it("warns while more than six accounts are active", async () => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" })], { activeAccountCount: 7 }) }),
    });

    expect(await screen.findByText("Aktivnih naloga: 7")).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Aktivno je 7 naloga, a dozvoljeno je najviše 6. Broj aktivnih naloga može se smanjiti samo deaktivacijom.",
    );
  });

  it("shows the forbidden message for an empty 403 and keeps the session", async () => {
    const { server } = start("/korisnici", { users: () => ({ status: 403 }) });

    expect(await screen.findByText(forbiddenMessage)).toHaveAttribute("role", "alert");
    expect(screen.getByRole("heading", { name: "Korisnici" })).toBeInTheDocument();
    expect(screen.queryByText(unavailableMessage)).not.toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Prijava" })).not.toBeInTheDocument();
    expect(server.calls("post", "/auth/sign-out")).toBe(0);
  });

  it("ends the session on a 401 without ever showing the list error or the forbidden message", async () => {
    const seen = new Set<string>();
    const observer = new MutationObserver(() => {
      const text = document.body.textContent ?? "";
      for (const message of [forbiddenMessage, unavailableMessage]) {
        if (text.includes(message)) {
          seen.add(message);
        }
      }
    });
    observer.observe(document.body, { childList: true, subtree: true, characterData: true });
    try {
      start("/korisnici", { users: () => ({ status: 401 }) });

      expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(loginNotices.sessionExpired);
      expect(screen.queryByRole("heading", { name: "Korisnici" })).not.toBeInTheDocument();
    } finally {
      observer.disconnect();
    }
    expect([...seen]).toEqual([]);
  });

  it("shows the general list error for a server error", async () => {
    start("/korisnici", { users: () => ({ status: 500 }) });

    expect(await screen.findByText(unavailableMessage)).toHaveAttribute("role", "alert");
    expect(screen.queryByText(forbiddenMessage)).not.toBeInTheDocument();
  });

  it("requests the next page and hides the controls on a single page", async () => {
    const requestedPages: unknown[] = [];
    start("/korisnici", {
      users: (config) => {
        const page = Number((config.params as { page: number }).page);
        requestedPages.push(page);
        return {
          status: 200,
          data: list([row({ username: `korisnik-strana-${page}` })], {
            page,
            totalCount: 26,
            totalPages: 2,
            activeAccountCount: 6,
          }),
        };
      },
    });
    const user = userEvent.setup();

    expect(await screen.findByText("korisnik-strana-1")).toBeInTheDocument();
    expect(screen.getByText("Strana 1 od 2")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Prethodna" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "Sledeća" }));

    expect(await screen.findByText("korisnik-strana-2")).toBeInTheDocument();
    expect(screen.getByText("Strana 2 od 2")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Sledeća" })).toBeDisabled();
    expect(requestedPages).toEqual([1, 2]);
  });

  it("offers the status, role, sort and search controls and first requests the default view", async () => {
    const requests: unknown[] = [];
    start("/korisnici", {
      users: (config) => {
        requests.push({ ...(config.params as object) });
        return { status: 200, data: list([row({ username: "administrator" })]) };
      },
    });

    expect(await screen.findByRole("table")).toBeInTheDocument();
    const optionLabels = (label: string) =>
      within(screen.getByLabelText(label)).getAllByRole("option").map((option) => option.textContent);
    expect(optionLabels("Status")).toEqual(["Aktivni", "Neaktivni", "Svi"]);
    expect(screen.getByLabelText("Status")).toHaveValue("active");
    expect(optionLabels("Uloga")).toEqual(["Sve uloge", "Administrator", "Operater", "Posmatrač"]);
    expect(screen.getByLabelText("Uloga")).toHaveValue("");
    expect(optionLabels("Sortiranje")).toEqual(["Prezime", "Ime", "Korisničko ime"]);
    expect(screen.getByLabelText("Sortiranje")).toHaveValue("lastName");
    expect(screen.getByLabelText("Pretraga")).toHaveValue("");
    expect(screen.getByRole("button", { name: "Pretraži" })).toBeInTheDocument();
    expect(requests).toEqual([{ page: 1, status: "active", sort: "lastName" }]);
  });

  it("requests the list with each changed control and returns to the first page", async () => {
    const requests: Record<string, unknown>[] = [];
    start("/korisnici", {
      users: (config) => {
        const params = { ...(config.params as Record<string, unknown>) };
        requests.push(params);
        const page = Number(params.page);
        return {
          status: 200,
          data: list([row({ username: `korisnik-${requests.length}` })], { page, totalCount: 26, totalPages: 2 }),
        };
      },
    });
    const user = userEvent.setup();
    const last = () => requests.at(-1);

    expect(await screen.findByText("korisnik-1")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Sledeća" }));
    await waitFor(() => expect(last()).toEqual({ page: 2, status: "active", sort: "lastName" }));

    await user.selectOptions(screen.getByLabelText("Status"), "Neaktivni");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "inactive", sort: "lastName" }));

    await user.click(await screen.findByRole("button", { name: "Sledeća" }));
    await waitFor(() => expect(last()).toEqual({ page: 2, status: "inactive", sort: "lastName" }));
    await user.selectOptions(screen.getByLabelText("Uloga"), "Operater");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "inactive", role: "Operator", sort: "lastName" }));

    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Ime");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "inactive", role: "Operator", sort: "firstName" }));

    // Typing alone sends nothing; the search applies on submit, trimmed.
    const countBeforeTyping = requests.length;
    await user.type(screen.getByLabelText("Pretraga"), "  šar  ");
    expect(requests.length).toBe(countBeforeTyping);
    await user.click(screen.getByRole("button", { name: "Pretraži" }));
    await waitFor(() =>
      expect(last()).toEqual({ page: 1, status: "inactive", role: "Operator", sort: "firstName", search: "šar" }),
    );

    await user.click(await screen.findByRole("button", { name: "Sledeća" }));
    await waitFor(() => expect(last()).toMatchObject({ page: 2, search: "šar" }));
    await user.selectOptions(screen.getByLabelText("Status"), "Svi");
    await waitFor(() =>
      expect(last()).toEqual({ page: 1, status: "all", role: "Operator", sort: "firstName", search: "šar" }),
    );

    // Back to every role and an emptied search: neither parameter is sent.
    await user.selectOptions(screen.getByLabelText("Uloga"), "Sve uloge");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "firstName", search: "šar" }));
    await user.clear(screen.getByLabelText("Pretraga"));
    await user.type(screen.getByLabelText("Pretraga"), "{Enter}");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "firstName" }));
  });

  it("applies typed but unsubmitted search text, trimmed, when a select changes", async () => {
    const requests: Record<string, unknown>[] = [];
    start("/korisnici", {
      users: (config) => {
        requests.push({ ...(config.params as Record<string, unknown>) });
        return { status: 200, data: list([row({ username: `korisnik-${requests.length}` })]) };
      },
    });
    const user = userEvent.setup();
    const last = () => requests.at(-1);

    expect(await screen.findByText("korisnik-1")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Pretraga"), "  šar ");
    expect(requests).toHaveLength(1);

    await user.selectOptions(screen.getByLabelText("Status"), "Svi");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "lastName", search: "šar" }));

    await user.clear(screen.getByLabelText("Pretraga"));
    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Ime");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "firstName" }));

    await user.type(screen.getByLabelText("Pretraga"), "lj");
    await user.selectOptions(screen.getByLabelText("Uloga"), "Posmatrač");
    await waitFor(() =>
      expect(last()).toEqual({ page: 1, status: "all", role: "Viewer", sort: "firstName", search: "lj" }),
    );
    expect(screen.getByLabelText("Pretraga")).toHaveValue("lj");
  });

  it("visibly marks inactive accounts", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "aktivan", isActive: true }),
          row({ username: "neaktivan", isActive: false }),
        ]),
      }),
    });

    const inactiveRow = await screen.findByRole("row", { name: /^neaktivan / });
    const activeRow = screen.getByRole("row", { name: /^aktivan / });
    expect(inactiveRow).toHaveClass("users-table__row--inactive");
    expect(within(inactiveRow).getByText("Neaktivan")).toHaveClass("user-flag", "user-flag--inactive");
    expect(activeRow).not.toHaveClass("users-table__row--inactive");
    expect(within(activeRow).queryByText("Neaktivan")).not.toBeInTheDocument();
  });

  it("shows no page controls when everything fits on one page", async () => {
    start("/korisnici");

    expect(await screen.findByRole("table")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("navigation", { name: "Stranice" })).not.toBeInTheDocument());
  });
});

describe("side-menu entry for the user list", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("is shown to an administrator and opens the user list", async () => {
    start("/");
    const user = userEvent.setup();

    const link = await screen.findByRole("link", { name: "Korisnici" });
    expect(link).toHaveAttribute("href", "/korisnici");
    await user.click(link);

    expect(await screen.findByRole("heading", { name: "Korisnici" })).toBeInTheDocument();
  });

  it.each(["Operator", "Viewer"])("is hidden from a %s", async (role) => {
    start("/", { role });

    expect(await screen.findByRole("link", { name: "Promeni lozinku" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Korisnici" })).not.toBeInTheDocument();
  });
});

describe("create action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const disabledText =
    "Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("is enabled below six active accounts", async () => {
    start("/korisnici", { users: () => ({ status: 200, data: list([row({ username: "administrator" })], { activeAccountCount: 5 }) }) });

    await screen.findByText("Aktivnih naloga: 5");
    const button = screen.getByRole("button", { name: "Novi korisnik" });
    expect(button).toBeEnabled();
    expect(button).not.toHaveAttribute("aria-disabled");
    expect(screen.queryByText(disabledText)).not.toBeInTheDocument();
  });

  it.each([6, 7])("is blocked, not hidden, with its reason as a tooltip at %i active accounts", async (count) => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" })], { activeAccountCount: count }) }),
    });

    await screen.findByText(`Aktivnih naloga: ${count}`);
    await expectBlockedByRule(screen.getByRole("button", { name: "Novi korisnik" }), disabledText);
  });

  it("is disabled, as waiting for the server, until the list and its active-account count have loaded", async () => {
    start("/korisnici", { users: () => ({ status: 500, data: { code: "UNEXPECTED_ERROR", message: "x" } }) });

    expect(await screen.findByText(unavailableMessage)).toBeInTheDocument();
    const button = screen.getByRole("button", { name: "Novi korisnik" });
    expect(button).toBeDisabled();
    expect(button).not.toHaveAttribute("aria-disabled");
    expect(button).not.toHaveAccessibleDescription();
  });
});

describe("edit action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const inactiveText = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const editButton = (username: string) =>
    within(screen.getByRole("row", { name: new RegExp(`^${username} `) })).getByRole("button", {
      name: "Izmeni podatke",
    });

  it("is enabled for an active account, including the administrator's own", async () => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" }), row({ username: "marko" })]) }),
    });

    await screen.findByRole("table");
    for (const username of ["administrator", "marko"]) {
      expect(editButton(username)).toBeEnabled();
      expect(editButton(username)).not.toHaveAttribute("aria-disabled");
      expect(editButton(username)).not.toHaveAccessibleDescription();
    }
    expect(screen.queryByText(inactiveText)).not.toBeInTheDocument();
  });

  it("is blocked, not hidden, with its reason as a tooltip for a deactivated account", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "bivsi", isActive: false })], {
          activeAccountCount: 1,
        }),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(editButton("bivsi"), inactiveText);
    expect(server.calls("get", "/users/id-bivsi")).toBe(0);
    expect(editButton("administrator")).toBeEnabled();
  });
});

describe("role action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const inactiveText = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";
  const ownText = "Ulogu vašeg naloga može da promeni drugi administrator.";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const roleButton = (username: string) =>
    within(screen.getByRole("row", { name: new RegExp(`^${username} `) })).getByRole("button", {
      name: "Promeni ulogu",
    });

  it("is enabled without an explanation for another active account, including one without exactly one role", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator", role: "Administrator" }),
          row({ username: "drugi", role: "Administrator" }),
          row({ username: "marko" }),
          row({ username: "bezuloge", role: null }),
        ]),
      }),
    });

    await screen.findByRole("table");
    for (const username of ["drugi", "marko", "bezuloge"]) {
      expect(roleButton(username)).toBeEnabled();
      expect(roleButton(username)).not.toHaveAttribute("aria-disabled");
      expect(roleButton(username)).not.toHaveAccessibleDescription();
    }
  });

  it("is blocked, not hidden, on the administrator's own row, recognized by the session's username", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        // Another account with the same first and last name is not the own row.
        data: list([
          row({ username: "administrator", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
          row({ username: "petar2", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
        ]),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(roleButton("administrator"), ownText);
    expect(roleButton("petar2")).toBeEnabled();
  });

  it("can be reached with Tab when blocked, and Escape hides its tooltip until focus moves away", async () => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator", role: "Administrator" })]) }),
    });

    await screen.findByRole("table");
    const ownRow = within(screen.getByRole("row", { name: /^administrator / }));
    ownRow.getByRole("button", { name: "Izmeni podatke" }).focus();
    await userEvent.tab();
    const button = roleButton("administrator");
    expect(button).toHaveFocus();
    // jsdom applies no styles, so the hidden state is read from the class the stylesheet uses.
    const wrapper = button.closest(".blocked-action")!;
    expect(wrapper).not.toHaveClass("blocked-action--dismissed");

    await userEvent.keyboard("{Escape}");
    expect(button).toHaveFocus();
    expect(wrapper).toHaveClass("blocked-action--dismissed");
    expect(button).toHaveAccessibleDescription(ownText);

    await userEvent.tab({ shift: true });
    expect(wrapper).not.toHaveClass("blocked-action--dismissed");
  });

  it("is blocked, not hidden, with its reason as a tooltip for a deactivated account", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "bivsi", isActive: false })], {
          activeAccountCount: 1,
        }),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(roleButton("bivsi"), inactiveText);
  });

  it("opens the change role dialog for the row's account", async () => {
    const { server } = start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" }), row({ username: "marko" })]) }),
    });
    server.on("get /users/id-marko", (config) =>
      reply(config, { status: 200, data: { ...row({ username: "marko" }), concurrencyStamp: "stamp-1" } }),
    );

    await screen.findByRole("table");
    await userEvent.click(roleButton("marko"));

    const dialog = screen.getByRole("dialog", { name: "Promena uloge korisnika" });
    expect(await within(dialog).findByLabelText("Uloga")).toHaveValue("Operator");
  });
});

describe("deactivate action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const ownText = "Vaš nalog može da deaktivira drugi administrator.";
  const inactiveEditText = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const rowActions = (username: string) => within(screen.getByRole("row", { name: new RegExp(`^${username} `) }));
  const deactivateButton = (username: string) => rowActions(username).getByRole("button", { name: "Deaktiviraj" });

  it("is enabled without an explanation for another active account of any role", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator", role: "Administrator" }),
          row({ username: "drugi", role: "Administrator" }),
          row({ username: "marko" }),
          row({ username: "bezuloge", role: null }),
        ]),
      }),
    });

    await screen.findByRole("table");
    for (const username of ["drugi", "marko", "bezuloge"]) {
      expect(deactivateButton(username)).toBeEnabled();
      expect(deactivateButton(username)).not.toHaveAttribute("aria-disabled");
      expect(deactivateButton(username)).not.toHaveAccessibleDescription();
    }
  });

  it("is blocked, not hidden, on the administrator's own row, recognized by the session's username", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        // Another account with the same first and last name is not the own row.
        data: list([
          row({ username: "administrator", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
          row({ username: "petar2", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
        ]),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(deactivateButton("administrator"), ownText);
    expect(deactivateButton("petar2")).toBeEnabled();
    expect(server.calls("post", "/users/id-administrator/deactivate")).toBe(0);
  });

  it("is not shown on a deactivated account, whose edit and role actions are blocked with their reasons", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "bivsi", isActive: false })], {
          activeAccountCount: 1,
        }),
      }),
    });

    await screen.findByRole("table");
    // The reactivation takes the deactivation's place on a deactivated row (user decision, Slice 08).
    expect(rowActions("bivsi").queryByRole("button", { name: "Deaktiviraj" })).not.toBeInTheDocument();
    expect(rowActions("bivsi").getByRole("button", { name: "Ponovo aktiviraj" })).toBeInTheDocument();
    await expectBlockedByRule(rowActions("bivsi").getByRole("button", { name: "Izmeni podatke" }), inactiveEditText);
    await expectBlockedByRule(rowActions("bivsi").getByRole("button", { name: "Promeni ulogu" }), inactiveEditText);
    expect(server.calls("post", "/users/id-bivsi/deactivate")).toBe(0);
    expect(server.calls("get", "/users/id-bivsi")).toBe(0);
  });

  it("opens the confirmation for the row's account", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "marko", firstName: "Marko", lastName: "Marković" })]),
      }),
    });

    await screen.findByRole("table");
    await userEvent.click(deactivateButton("marko"));

    const dialog = screen.getByRole("dialog", { name: "Deaktivacija korisnika" });
    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
  });
});

describe("reactivate action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const limitText =
    "Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const rowActions = (username: string) => within(screen.getByRole("row", { name: new RegExp(`^${username} `) }));
  const reactivateButton = (username: string) => rowActions(username).getByRole("button", { name: "Ponovo aktiviraj" });

  function startWithCount(activeAccountCount: number) {
    return start("/korisnici", {
      users: () => ({
        status: 200,
        data: list(
          [
            row({ username: "administrator", role: "Administrator" }),
            row({ username: "aktivan" }),
            row({ username: "bivsi", isActive: false, role: "Viewer" }),
          ],
          { activeAccountCount },
        ),
      }),
    });
  }

  it("is shown only on deactivated accounts, where active accounts have the deactivate action", async () => {
    startWithCount(2);

    await screen.findByRole("table");
    for (const username of ["administrator", "aktivan"]) {
      expect(rowActions(username).queryByRole("button", { name: "Ponovo aktiviraj" })).not.toBeInTheDocument();
      expect(rowActions(username).getByRole("button", { name: "Deaktiviraj" })).toBeInTheDocument();
    }
    expect(rowActions("bivsi").queryByRole("button", { name: "Deaktiviraj" })).not.toBeInTheDocument();
  });

  it.each([0, 1, 5])("is enabled without an explanation at %i active accounts", async (count) => {
    startWithCount(count);

    await screen.findByRole("table");
    expect(reactivateButton("bivsi")).toBeEnabled();
    expect(reactivateButton("bivsi")).not.toHaveAttribute("aria-disabled");
    expect(reactivateButton("bivsi")).not.toHaveAccessibleDescription();
  });

  it.each([6, 7])("is blocked, not hidden, with the limit explanation at %i active accounts", async (count) => {
    const { server } = startWithCount(count);

    await screen.findByRole("table");
    await expectBlockedByRule(reactivateButton("bivsi"), limitText);
    expect(server.calls("post", "/users/id-bivsi/reactivate")).toBe(0);
  });

  it("opens the confirmation for the row's account", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator" }),
          row({ username: "bivsi", firstName: "Jovan", lastName: "Jovanović", isActive: false }),
        ], { activeAccountCount: 1 }),
      }),
    });

    await screen.findByRole("table");
    await userEvent.click(reactivateButton("bivsi"));

    const dialog = screen.getByRole("dialog", { name: "Ponovna aktivacija korisnika" });
    expect(within(dialog).getByText("bivsi", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Jovan Jovanović)");
  });
});

describe("password reset action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const ownText =
    "Lozinku vašeg naloga može da resetuje drugi administrator. Svoju lozinku menjate preko veze Promeni lozinku.";
  const inactiveText = "Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const rowActions = (username: string) => within(screen.getByRole("row", { name: new RegExp(`^${username} `) }));
  const resetButton = (username: string) => rowActions(username).getByRole("button", { name: "Resetuj lozinku" });

  it("is enabled without an explanation for another active account of any role, locked or not", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator", role: "Administrator" }),
          row({ username: "drugi", role: "Administrator" }),
          row({ username: "marko", isLockedOut: true }),
          row({ username: "bezuloge", role: null }),
        ]),
      }),
    });

    await screen.findByRole("table");
    for (const username of ["drugi", "marko", "bezuloge"]) {
      expect(resetButton(username)).toBeEnabled();
      expect(resetButton(username)).not.toHaveAttribute("aria-disabled");
      expect(resetButton(username)).not.toHaveAccessibleDescription();
    }
  });

  it("is blocked, not hidden, on the administrator's own row with the pointer to Promeni lozinku", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
          row({ username: "petar2", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
        ]),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(resetButton("administrator"), ownText);
    expect(resetButton("petar2")).toBeEnabled();
    expect(server.calls("post", "/users/id-administrator/password-reset")).toBe(0);
  });

  it("is blocked, not hidden, on a deactivated account with the pointer to reactivation", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "bivsi", isActive: false })], {
          activeAccountCount: 1,
        }),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(resetButton("bivsi"), inactiveText);
    expect(server.calls("post", "/users/id-bivsi/password-reset")).toBe(0);
  });

  it("opens the confirmation for the row's account", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator" }),
          row({ username: "marko", firstName: "Marko", lastName: "Marković" }),
        ]),
      }),
    });

    await screen.findByRole("table");
    await userEvent.click(resetButton("marko"));

    const dialog = screen.getByRole("dialog", { name: "Resetovanje lozinke" });
    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
  });
});

describe("unlock action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const ownText = "Vaš nalog može da otključa drugi administrator.";
  const inactiveText = "Nalog je neaktivan i ne može se otključati.";
  const notLockedText = "Nalog nije zaključan.";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const rowActions = (username: string) => within(screen.getByRole("row", { name: new RegExp(`^${username} `) }));
  const unlockButton = (username: string) => rowActions(username).getByRole("button", { name: "Otključaj" });

  it("is enabled without an explanation for another active locked account of any role", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator", role: "Administrator" }),
          row({ username: "drugi", role: "Administrator", isLockedOut: true }),
          row({ username: "marko", isLockedOut: true }),
          row({ username: "bezuloge", role: null, isLockedOut: true }),
        ]),
      }),
    });

    await screen.findByRole("table");
    for (const username of ["drugi", "marko", "bezuloge"]) {
      expect(unlockButton(username)).toBeEnabled();
      expect(unlockButton(username)).not.toHaveAttribute("aria-disabled");
      expect(unlockButton(username)).not.toHaveAccessibleDescription();
    }
  });

  it("is blocked, not hidden, on the administrator's own row even when it is locked", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator", role: "Administrator", isLockedOut: true }),
          row({ username: "drugi", role: "Administrator", isLockedOut: true }),
        ]),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(unlockButton("administrator"), ownText);
    expect(unlockButton("drugi")).not.toHaveAttribute("aria-disabled");
    expect(server.calls("post", "/users/id-administrator/unlock")).toBe(0);
  });

  it("is blocked, not hidden, on a deactivated account even when it is locked", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "bivsi", isActive: false, isLockedOut: true })], {
          activeAccountCount: 1,
        }),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(unlockButton("bivsi"), inactiveText);
    expect(server.calls("post", "/users/id-bivsi/unlock")).toBe(0);
  });

  it("is blocked, not hidden, on an active account that is not locked", async () => {
    const { server } = start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "marko" })]),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedByRule(unlockButton("marko"), notLockedText);
    expect(server.calls("post", "/users/id-marko/unlock")).toBe(0);
  });

  it("opens the confirmation for the row's account", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([
          row({ username: "administrator" }),
          row({ username: "marko", firstName: "Marko", lastName: "Marković", isLockedOut: true }),
        ]),
      }),
    });

    await screen.findByRole("table");
    await userEvent.click(unlockButton("marko"));

    const dialog = screen.getByRole("dialog", { name: "Otključavanje korisnika" });
    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
  });
});
