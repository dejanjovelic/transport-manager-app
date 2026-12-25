import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { UserList, UserListItem } from "../api/users";
import { loginNotices } from "../routes/loginNotices";
import { filterBoxLine, filterBoxTitle, openFilterBox } from "../test/filterBox";
import { renderApp } from "../test/renderApp";
import { chooseRowMenuItem, findUserCard, findUserRow, getUserCard, getUserRow, openRowMenuItem } from "../test/userRows";
import { setScreen, type ScreenLayout } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";
import { activeAccountsCard, findActiveAccountCount, shownActiveAccountCount } from "../test/activeAccounts";

const forbiddenMessage = "Nemate pravo pristupa ovoj stranici.";
const unavailableMessage = "Lista korisnika trenutno nije dostupna.";
const warningText = /Aktivno je \d+ naloga, a dozvoljeno je najviše 6\./;

/** A button of the `Status` switch. */
function statusButton(label: "Aktivni" | "Neaktivni" | "Svi") {
  return within(screen.getByRole("group", { name: "Status" })).getByRole("button", { name: label });
}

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

/** Checks that exactly the layout of `layout` is in the DOM: the table on a wide screen, the cards on a narrow one. */
function expectOnlyLayout(layout: ScreenLayout) {
  const tables = document.querySelectorAll("table");
  const cardLists = document.querySelectorAll(".card-list");
  expect([tables.length, cardLists.length]).toEqual(layout === "wide" ? [1, 0] : [0, 1]);
}

/** Closes the open `Još` menu, as Escape does. */
async function closeMenu() {
  await userEvent.keyboard("{Escape}");
}

/**
 * An item of a row's `Još` menu that a rule blocks stays in the menu (`aria-disabled`, not
 * `disabled`), shows its reason as visible text linked through `aria-describedby`, and a click,
 * Enter, or Space opens nothing and keeps the menu open.
 */
async function expectBlockedMenuItem(username: string, name: string, reason: string, find = getUserRow) {
  const item = await openRowMenuItem(find(username), name);
  expect(item).not.toBeDisabled();
  expect(item).toHaveAttribute("aria-disabled", "true");
  expect(item).toHaveAccessibleDescription(reason);
  const reasonText = document.getElementById(item.getAttribute("aria-describedby")!);
  expect(item).toContainElement(reasonText);
  expect(reasonText).toBeVisible();
  expect(reasonText).toHaveTextContent(reason);
  await userEvent.click(item);
  expect(item).toHaveFocus();
  await userEvent.keyboard("{Enter}");
  await userEvent.keyboard(" ");
  expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  expect(item).toBeInTheDocument();
  await closeMenu();
}

/** An allowed item of a row's `Još` menu has no blocked state and no explanation. */
async function expectAllowedMenuItem(username: string, name: string, find = getUserRow) {
  const item = await openRowMenuItem(find(username), name);
  expect(item).not.toHaveAttribute("aria-disabled");
  expect(item).not.toHaveAccessibleDescription();
  await closeMenu();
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
      "Korisnik",
      "Uloga",
      "Status",
      "Kontakt",
      "Radnje",
    ]);
    // Each cell's text as a screen reader gets it: the decorative initials are left out, and the
    // parts of a grouped cell (name and username; status and flags; email and phone) are listed.
    const cells = (username: string) =>
      within(getUserRow(username))
        .getAllByRole("cell")
        .map((cell) =>
          Array.from(cell.querySelectorAll(".person__name, .person__username, .status-pill, .row-flag, .contact > *"))
            .map((part) => part.textContent)
            .concat(cell.querySelector(".role-badge")?.textContent ?? []),
        );
    expect(cells("administrator").slice(0, 4)).toEqual([
      ["Petar Petrović", "administrator"],
      ["Administrator"],
      ["Aktivan"],
      ["petar@example.com", "011 123 456"],
    ]);
    expect(cells("operater").slice(0, 4)).toEqual([["Ana Anić", "operater"], ["Operater"], ["Aktivan", "Zaključan"], ["nije uneto"]]);
    expect(cells("posmatrac").slice(0, 4)).toEqual([
      ["Đorđe Đorđević", "posmatrac"],
      ["Posmatrač"],
      ["Aktivan", "Čeka promenu lozinke"],
      ["nije uneto"],
    ]);
    expect(cells("bezuloge").slice(0, 4)).toEqual([
      ["Nikola Nikolić", "bezuloge"],
      ["Neispravna uloga"],
      ["Aktivan"],
      ["nije uneto"],
    ]);

    // The decorative initials are shown but hidden from screen readers, so the row's name starts
    // with the full name.
    const initials = getUserRow("administrator").querySelector(".person__initials");
    expect(initials).toHaveTextContent("PP");
    expect(initials).toHaveAttribute("aria-hidden", "true");
    expect(getUserRow("administrator")).toHaveAccessibleName(/^Petar Petrović administrator Administrator Aktivan /);

    // Each row shows only Izmeni and Još.
    const actions = (username: string) => within(getUserRow(username)).getAllByRole("cell")[4].textContent;
    for (const username of ["administrator", "operater", "posmatrac", "bezuloge"]) {
      expect(actions(username)).toBe("IzmeniJoš");
    }
    // The other actions are in the Još menu, with the status action last. The own row explains why
    // its role cannot be changed, why its password cannot be reset, why it cannot be unlocked, and
    // why it cannot be deactivated. An account that is not locked explains why the unlock is
    // blocked; a locked one does not.
    const menuText = async (username: string) => {
      await userEvent.click(within(getUserRow(username)).getByRole("button", { name: "Još" }));
      const items = screen.getAllByRole("menuitem").map((item) => item.textContent);
      await closeMenu();
      return items;
    };
    expect(await menuText("administrator")).toEqual([
      "Promeni uloguUlogu vašeg naloga može da promeni drugi administrator.",
      "Resetuj lozinkuLozinku vašeg naloga može da resetuje drugi administrator. "
        + "Svoju lozinku menjate preko veze Promeni lozinku.",
      "OtključajVaš nalog može da otključa drugi administrator.",
      "DeaktivirajVaš nalog može da deaktivira drugi administrator.",
    ]);
    expect(await menuText("operater")).toEqual(["Promeni ulogu", "Resetuj lozinku", "Otključaj", "Deaktiviraj"]);
    for (const username of ["posmatrac", "bezuloge"]) {
      expect(await menuText(username)).toEqual([
        "Promeni ulogu",
        "Resetuj lozinku",
        "OtključajNalog nije zaključan.",
        "Deaktiviraj",
      ]);
    }
  });

  describe("active-accounts card", () => {
    const fullNote = "Dostignut je najveći dozvoljeni broj aktivnih naloga.";
    const overNote = (count: number) =>
      `Aktivno je ${count} naloga, a dozvoljeno je najviše 6. Broj aktivnih naloga može se smanjiti samo deaktivacijom.`;

    function startWithCount(activeAccountCount: number) {
      start("/korisnici", {
        users: () => ({ status: 200, data: list([row({ username: "administrator" })], { activeAccountCount }) }),
      });
    }

    function note() {
      return activeAccountsCard()!.querySelector(".stat-card__note")!;
    }

    function bar() {
      return activeAccountsCard()!.querySelector<HTMLElement>(".stat-card__bar")!;
    }

    it.each([
      [0, "Slobodnih mesta: 6.", "0%"],
      [4, "Slobodnih mesta: 2.", `${(4 / 6) * 100}%`],
      [5, "Slobodnih mesta: 1.", `${(5 / 6) * 100}%`],
    ])("shows %i / 6 with the free places, in the normal state, without an alert", async (count, text, width) => {
      startWithCount(count);

      await findActiveAccountCount(count);
      const card = activeAccountsCard()!;
      expect(within(card).getByText("Aktivni nalozi")).toBeInTheDocument();
      expect(note().textContent).toBe(text);
      expect(card.className).toBe("stat-card");
      expect(bar().querySelector("span")!.style.width).toBe(width);
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
      expect(screen.queryByText(warningText)).not.toBeInTheDocument();
    });

    it("shows the reached limit in the amber state, without an alert, at six active accounts", async () => {
      startWithCount(6);

      await findActiveAccountCount(6);
      expect(note().textContent).toBe(fullNote);
      expect(activeAccountsCard()!.className).toBe("stat-card stat-card--full");
      expect(bar().querySelector("span")!.style.width).toBe("100%");
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
      expect(screen.queryByText(warningText)).not.toBeInTheDocument();
    });

    it.each([7, 12])(
      "announces the over-limit text as the card's alert in the red state, with a full bar, at %i",
      async (count) => {
        startWithCount(count);

        await findActiveAccountCount(count);
        const alerts = screen.getAllByRole("alert");
        expect(alerts).toHaveLength(1);
        expect(alerts[0]).toBe(note());
        expect(alerts[0].textContent).toBe(overNote(count));
        expect(screen.getAllByText(warningText)).toHaveLength(1);
        expect(activeAccountsCard()!.className).toBe("stat-card stat-card--over");
        expect(bar().querySelector("span")!.style.width).toBe("100%");
      },
    );

    it.each([0, 4, 6, 7])("hides the icon and the bar from screen readers at %i", async (count) => {
      startWithCount(count);

      await findActiveAccountCount(count);
      expect(bar()).toHaveAttribute("aria-hidden", "true");
      expect(activeAccountsCard()!.querySelector(".stat-card__icon")).toHaveAttribute("aria-hidden", "true");
      expect(within(activeAccountsCard()!).getByText("Aktivni nalozi")).toBeInTheDocument();
    });

    it("keeps the server's count whatever status, role, or search is selected", async () => {
      const seen: unknown[] = [];
      start("/korisnici", {
        users: (config) => {
          seen.push(config.params);
          const params = config.params as { status?: string; role?: string; search?: string };
          const username = `korisnik-${params.status ?? "x"}-${params.role ?? "svi"}-${params.search ?? ""}`;
          return { status: 200, data: list([row({ username })], { activeAccountCount: 4 }) };
        },
      });
      const user = userEvent.setup();
      await findActiveAccountCount(4);

      await user.click(statusButton("Neaktivni"));
      await waitFor(() => expect(seen).toHaveLength(2));
      await findUserRow("korisnik-inactive-svi-");
      expect(shownActiveAccountCount()).toBe("4 / 6");

      await user.selectOptions(screen.getByLabelText("Uloga"), "Viewer");
      await findUserRow("korisnik-inactive-Viewer-");
      expect(shownActiveAccountCount()).toBe("4 / 6");

      await user.type(screen.getByLabelText("Pretraga"), "ana{Enter}");
      await findUserRow("korisnik-inactive-Viewer-ana");
      expect(shownActiveAccountCount()).toBe("4 / 6");
      expect(note()).toHaveTextContent("Slobodnih mesta: 2.");
    });

    it("is absent until the first list has loaded", async () => {
      let release!: () => void;
      const held = new Promise<void>((resolve) => {
        release = resolve;
      });
      const { server } = start("/korisnici");
      server.on("get /users", async (config) => {
        await held;
        return reply(config, { status: 200, data: list([row({ username: "administrator" })], { activeAccountCount: 3 }) });
      });

      expect(await screen.findByText("Učitavanje korisnika...")).toBeInTheDocument();
      expect(activeAccountsCard()).toBeNull();
      expect(screen.queryByText("Aktivni nalozi")).not.toBeInTheDocument();

      release();
      await findActiveAccountCount(3);
    });

    it.each([
      ["a 500", { status: 500 }, unavailableMessage],
      ["a 403", { status: 403 }, forbiddenMessage],
    ] as [string, Reply, string][])("is absent when the first list read fails with %s", async (_answer, answer, message) => {
      start("/korisnici", { users: () => answer });

      expect(await screen.findByText(message)).toBeInTheDocument();
      expect(activeAccountsCard()).toBeNull();
    });

    it.each([
      ["a 500", { status: 500 }, unavailableMessage],
      ["a 403", { status: 403 }, forbiddenMessage],
    ] as [string, Reply, string][])(
      "stays absent after %s while the next list loads, and returns only with the new list's count",
      async (_answer, failure, message) => {
        let reads = 0;
        let release!: () => void;
        const held = new Promise<void>((resolve) => {
          release = resolve;
        });
        const { server } = start("/korisnici");
        server.on("get /users", async (config) => {
          reads += 1;
          if (reads === 1) {
            return reply(config, { status: 200, data: list([row({ username: "prvi" })], { activeAccountCount: 4 }) });
          }
          if (reads === 2) {
            return reply(config, failure);
          }
          await held;
          return reply(config, { status: 200, data: list([row({ username: "treci" })], { activeAccountCount: 5 }) });
        });
        await findActiveAccountCount(4);

        await userEvent.click(statusButton("Neaktivni"));
        expect(await screen.findByText(message)).toBeInTheDocument();
        expect(activeAccountsCard()).toBeNull();

        // The failure forgot the count, so the next read shows no card with the old count.
        await userEvent.click(statusButton("Svi"));
        expect(await screen.findByText("Učitavanje korisnika...")).toBeInTheDocument();
        expect(activeAccountsCard()).toBeNull();

        release();
        await findUserRow("treci");
        expect(shownActiveAccountCount()).toBe("5 / 6");
      },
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

  it.each(["wide", "narrow"] as const)("requests the next page and hides the controls on a single page (%s screen)", async (layout) => {
    setScreen(layout);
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
    expectOnlyLayout(layout);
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
    const status = screen.getByRole("group", { name: "Status" });
    expect(within(status).getAllByRole("button").map((button) => button.textContent)).toEqual(["Aktivni", "Neaktivni", "Svi"]);
    expect(within(status).getByRole("button", { name: "Aktivni" })).toHaveAttribute("aria-pressed", "true");
    expect(optionLabels("Uloga")).toEqual(["Sve uloge", "Administrator", "Operater", "Posmatrač"]);
    expect(screen.getByLabelText("Uloga")).toHaveValue("");
    expect(optionLabels("Sortiranje")).toEqual(["Prezime", "Ime", "Korisničko ime"]);
    expect(screen.getByLabelText("Sortiranje")).toHaveValue("lastName");
    expect(screen.getByLabelText("Pretraga")).toHaveValue("");
    expect(screen.getByRole("button", { name: "Pretraži" })).toBeInTheDocument();
    expect(requests).toEqual([{ page: 1, status: "active", sort: "lastName" }]);
  });

  it.each(["wide", "narrow"] as const)("requests the list with each changed control and returns to the first page (%s screen)", async (layout) => {
    setScreen(layout);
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
    if (layout === "narrow") {
      await openFilterBox(user);
    }
    await user.click(screen.getByRole("button", { name: "Sledeća" }));
    await waitFor(() => expect(last()).toEqual({ page: 2, status: "active", sort: "lastName" }));

    await user.click(statusButton("Neaktivni"));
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
    await user.click(statusButton("Svi"));
    await waitFor(() =>
      expect(last()).toEqual({ page: 1, status: "all", role: "Operator", sort: "firstName", search: "šar" }),
    );

    // Back to every role and an emptied search: neither parameter is sent.
    await user.selectOptions(screen.getByLabelText("Uloga"), "Sve uloge");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "firstName", search: "šar" }));
    await user.clear(screen.getByLabelText("Pretraga"));
    await user.type(screen.getByLabelText("Pretraga"), "{Enter}");
    await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "firstName" }));
    expect(await screen.findByText(`korisnik-${requests.length}`)).toBeInTheDocument();
    expectOnlyLayout(layout);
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

    await user.click(statusButton("Svi"));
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

    const inactiveRow = await findUserRow("neaktivan");
    const activeRow = getUserRow("aktivan");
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

describe("user list in the new look", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  /** Records the query parameters of every list read and answers each with one row named after it. */
  function startRecording() {
    const requests: Record<string, unknown>[] = [];
    const started = start("/korisnici", {
      users: (config) => {
        requests.push({ ...(config.params as Record<string, unknown>) });
        return {
          status: 200,
          data: list([row({ username: `korisnik-${requests.length}` })], { totalCount: 26, totalPages: 2 }),
        };
      },
    });
    return { ...started, requests };
  }

  it("shows the title and Novi korisnik with its icon in the page head, without the TransportManager line", async () => {
    start("/korisnici");

    const heading = await screen.findByRole("heading", { level: 1, name: "Korisnici" });
    const head = heading.closest(".page-head")!;
    expect(head).not.toBeNull();
    const create = within(head as HTMLElement).getByRole("button", { name: "Novi korisnik" });
    expect(create.querySelector("svg.lucide-user-plus")).toHaveAttribute("aria-hidden", "true");
    expect(document.querySelector(".users-page .eyebrow")).toBeNull();
  });

  it("offers the status switch as a group of pressed-state buttons that Tab reaches one by one", async () => {
    startRecording();
    await screen.findByText("korisnik-1");

    expect(screen.getByRole("group", { name: "Status" })).toBeInTheDocument();
    expect(statusButton("Aktivni")).toHaveAttribute("aria-pressed", "true");
    expect(statusButton("Neaktivni")).toHaveAttribute("aria-pressed", "false");
    expect(statusButton("Svi")).toHaveAttribute("aria-pressed", "false");
    // The visible label above the switch names the group.
    expect(screen.getByText("Status", { selector: ".filter-bar__label" })).toBeVisible();

    statusButton("Aktivni").focus();
    await userEvent.tab();
    expect(statusButton("Neaktivni")).toHaveFocus();
    await userEvent.tab();
    expect(statusButton("Svi")).toHaveFocus();
  });

  it("applies a newly selected status at once with the current search text and page 1", async () => {
    const { requests } = startRecording();
    const user = userEvent.setup();
    const last = () => requests.at(-1);

    expect(await screen.findByText("korisnik-1")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Sledeća" }));
    await waitFor(() => expect(last()).toEqual({ page: 2, status: "active", sort: "lastName" }));
    // Typed, not submitted: the switch takes it along, trimmed.
    await user.type(screen.getByLabelText("Pretraga"), " šar ");

    await user.click(statusButton("Neaktivni"));

    await waitFor(() => expect(last()).toEqual({ page: 1, status: "inactive", sort: "lastName", search: "šar" }));
    expect(statusButton("Neaktivni")).toHaveAttribute("aria-pressed", "true");
    expect(statusButton("Aktivni")).toHaveAttribute("aria-pressed", "false");
  });

  it("sends no request when the already selected status button is clicked", async () => {
    const { requests } = startRecording();
    const user = userEvent.setup();

    expect(await screen.findByText("korisnik-1")).toBeInTheDocument();
    // On page 2 with typed text, applying the selected value again would read page 1 with the
    // text, so a wrong request could not hide behind the cache.
    await user.click(screen.getByRole("button", { name: "Sledeća" }));
    expect(await screen.findByText("korisnik-2")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Pretraga"), "šar");

    await user.click(statusButton("Aktivni"));

    // The next real change is the next request, so a request from the click above would show
    // up between the two.
    await user.click(statusButton("Svi"));
    await waitFor(() => expect(requests).toHaveLength(3));
    expect(requests).toEqual([
      { page: 1, status: "active", sort: "lastName" },
      { page: 2, status: "active", sort: "lastName" },
      { page: 1, status: "all", sort: "lastName", search: "šar" },
    ]);
  });

  it.each([
    [500, "Lista korisnika trenutno nije dostupna."],
    [403, "Nemate pravo pristupa ovoj stranici."],
  ])(
    "never shows the previous list under a newly selected status whose read fails with %i",
    async (status, message) => {
      const { server } = start("/korisnici", {
        users: () => ({ status: 200, data: list([row({ username: "aktivni-korisnik" })]) }),
      });
      expect(await screen.findByText("aktivni-korisnik")).toBeInTheDocument();
      let release!: () => void;
      const held = new Promise<void>((resolve) => {
        release = resolve;
      });
      server.on("get /users", async (config) => {
        await held;
        return reply(config, { status });
      });

      await userEvent.click(statusButton("Neaktivni"));

      // The new value shows at once, and the previous list is gone while the read waits.
      expect(statusButton("Neaktivni")).toHaveAttribute("aria-pressed", "true");
      expect(screen.getByText("Učitavanje korisnika...")).toBeInTheDocument();
      expect(screen.queryByText("aktivni-korisnik")).not.toBeInTheDocument();
      expect(screen.queryByRole("table")).not.toBeInTheDocument();

      release();

      expect(await screen.findByText(message)).toHaveAttribute("role", "alert");
      expect(statusButton("Neaktivni")).toHaveAttribute("aria-pressed", "true");
      expect(screen.queryByText("aktivni-korisnik")).not.toBeInTheDocument();
      expect(screen.queryByRole("table")).not.toBeInTheDocument();
      expect(screen.queryByText("Učitavanje korisnika...")).not.toBeInTheDocument();
    },
  );

  describe("while a new status loads", () => {
    afterEach(() => {
      vi.restoreAllMocks();
    });

    it.each([
      [
        "a list",
        { status: 200, data: list([row({ username: "neaktivni-korisnik", isActive: false })], { activeAccountCount: 2 }) },
        "neaktivni-korisnik",
      ],
      ["a 500", { status: 500 }, unavailableMessage],
      ["a 403", { status: 403 }, forbiddenMessage],
    ] as [string, Reply, string][])(
      "keeps the card with the last count and the list area's height without old rows, then releases the height on %s",
      async (answerName, answer, shownAfter) => {
        // jsdom has no layout, so the list area reports a fixed measured height.
        vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockImplementation(function (this: HTMLElement) {
          return this.classList.contains("list-panel__body") ? 320 : 0;
        });
        const { server } = start("/korisnici", {
          users: () => ({ status: 200, data: list([row({ username: "aktivni-korisnik" })]) }),
        });
        expect(await screen.findByText("aktivni-korisnik")).toBeInTheDocument();
        const card = activeAccountsCard()!;
        const listBody = document.querySelector<HTMLElement>(".list-panel .list-panel__body")!;
        expect(shownActiveAccountCount()).toBe("1 / 6");
        expect(listBody.style.minHeight).toBe("");
        let release!: () => void;
        const held = new Promise<void>((resolve) => {
          release = resolve;
        });
        server.on("get /users", async (config) => {
          await held;
          return reply(config, answer);
        });

        await userEvent.click(statusButton("Neaktivni"));

        // The count does not depend on the filters, so the card stays with the last count; the
        // list area keeps its height and holds only the loading line.
        expect(activeAccountsCard()).toBe(card);
        expect(shownActiveAccountCount()).toBe("1 / 6");
        expect(document.querySelector(".list-panel .list-panel__body")).toBe(listBody);
        expect(listBody.style.minHeight).toBe("320px");
        expect(listBody).toHaveTextContent(/^Učitavanje korisnika\.\.\.$/);
        expect(screen.queryByText("aktivni-korisnik")).not.toBeInTheDocument();
        expect(screen.queryByRole("table")).not.toBeInTheDocument();

        release();

        expect(await within(listBody).findByText(shownAfter)).toBeInTheDocument();
        expect(listBody.style.minHeight).toBe("");
        // The new list brings its own count; a failure removes the card.
        if (answerName === "a list") {
          expect(activeAccountsCard()).toBe(card);
          expect(shownActiveAccountCount()).toBe("2 / 6");
        } else {
          expect(activeAccountsCard()).toBeNull();
        }
        expect(screen.queryByText("Učitavanje korisnika...")).not.toBeInTheDocument();
      },
    );
  });

  it("keeps every filter's visible label and plain sort options without a Sortiraj: prefix", async () => {
    start("/korisnici");
    await screen.findByRole("table");

    const labels = Array.from(document.querySelectorAll(".filter-bar .filter-bar__label")).map((label) => label.textContent);
    expect(labels).toEqual(["Status", "Uloga", "Sortiranje", "Pretraga"]);
    const sortOptions = within(screen.getByLabelText("Sortiranje")).getAllByRole("option").map((option) => option.textContent);
    expect(sortOptions).toEqual(["Prezime", "Ime", "Korisničko ime"]);
    for (const option of sortOptions) {
      expect(option).not.toMatch(/sortiraj/i);
    }
    expect(within(screen.getByLabelText("Uloga")).getAllByRole("option")[0]).toHaveTextContent(/^Sve uloge$/);
  });

  it("puts the labelled search field with its magnifier and search key inside the search landmark", async () => {
    start("/korisnici");
    await screen.findByRole("table");

    const landmark = screen.getByRole("search");
    const field = within(landmark).getByRole("textbox", { name: "Pretraga" });
    expect(field).toBe(screen.getByLabelText("Pretraga"));
    expect(field).toHaveAttribute("enterkeyhint", "search");
    // A plain text field: browsers show no built-in clear ✕ that could empty it without searching.
    expect(field).toHaveAttribute("type", "text");
    const icon = field.parentElement!.querySelector("svg.lucide-search");
    expect(icon).not.toBeNull();
    expect(icon).toHaveAttribute("aria-hidden", "true");
    expect(within(landmark).getByRole("button", { name: "Pretraži" })).toHaveAttribute("type", "submit");
  });

  it("shows the empty-list text in the empty-state look, without a reset button, and the pager line", async () => {
    start("/korisnici", { users: () => ({ status: 200, data: list([]) }) });

    const text = await screen.findByText("Nema korisnika za prikaz.");
    const box = text.closest(".empty-state")!;
    expect(box).not.toBeNull();
    expect(box.querySelector(".empty-state__icon")).toHaveAttribute("aria-hidden", "true");
    expect(box.querySelector("svg.lucide-search-x")).not.toBeNull();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Poništi filtere" })).not.toBeInTheDocument();
    expect(document.querySelector(".pager__summary")).toHaveTextContent(/^Prikazano 0 od 0$/);
    expect(screen.queryByRole("navigation", { name: "Stranice" })).not.toBeInTheDocument();
  });

  it("shows how many rows this page has out of all results next to the page buttons", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "prvi" }), row({ username: "drugi" })], { totalCount: 27, totalPages: 2 }),
      }),
    });

    await screen.findByText("prvi");
    const pager = document.querySelector(".pager")!;
    expect(pager.querySelector(".pager__summary")).toHaveTextContent(/^Prikazano 2 od 27$/);
    expect(within(pager as HTMLElement).getByRole("navigation", { name: "Stranice" })).toHaveTextContent("Strana 1 od 2");
  });

  it("shows the pager line without page buttons when everything fits on one page", async () => {
    start("/korisnici");

    await screen.findByRole("table");
    expect(document.querySelector(".pager__summary")).toHaveTextContent(/^Prikazano 1 od 1$/);
    expect(screen.queryByRole("navigation", { name: "Stranice" })).not.toBeInTheDocument();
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

    await findActiveAccountCount(5);
    const button = screen.getByRole("button", { name: "Novi korisnik" });
    expect(button).toBeEnabled();
    expect(button).not.toHaveAttribute("aria-disabled");
    expect(screen.queryByText(disabledText)).not.toBeInTheDocument();
  });

  it.each([6, 7])("is blocked, not hidden, with its reason as a tooltip at %i active accounts", async (count) => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" })], { activeAccountCount: count }) }),
    });

    await findActiveAccountCount(count);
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
    within(getUserRow(username)).getByRole("button", {
      name: `Izmeni podatke korisnika ${username}`,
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
      await expectAllowedMenuItem(username, "Promeni ulogu");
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
    await expectBlockedMenuItem("administrator", "Promeni ulogu", ownText);
    await expectAllowedMenuItem("petar2", "Promeni ulogu");
  });

  it("is blocked, not hidden, with its reason as visible text for a deactivated account", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "bivsi", isActive: false })], {
          activeAccountCount: 1,
        }),
      }),
    });

    await screen.findByRole("table");
    await expectBlockedMenuItem("bivsi", "Promeni ulogu", inactiveText);
  });

  it("opens the change role dialog for the row's account", async () => {
    const { server } = start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator" }), row({ username: "marko" })]) }),
    });
    server.on("get /users/id-marko", (config) =>
      reply(config, { status: 200, data: { ...row({ username: "marko" }), concurrencyStamp: "stamp-1" } }),
    );

    await screen.findByRole("table");
    await chooseRowMenuItem(getUserRow("marko"), "Promeni ulogu");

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

  const rowActions = (username: string) => within(getUserRow(username));
  const deactivateItem = (username: string) => openRowMenuItem(getUserRow(username), "Deaktiviraj");

  it("is the last item of the Još menu, not a row button, and the keyboard reaches it also when blocked", async () => {
    start("/korisnici", {
      users: () => ({ status: 200, data: list([row({ username: "administrator", role: "Administrator" })]) }),
    });

    await screen.findByRole("table");
    expect(rowActions("administrator").queryByRole("button", { name: "Deaktiviraj" })).not.toBeInTheDocument();
    rowActions("administrator").getByRole("button", { name: "Još" }).focus();
    // Up on Još opens the menu on its last item.
    await userEvent.keyboard("{ArrowUp}");

    const item = screen.getByRole("menuitem", { name: "Deaktiviraj" });
    expect(item).toHaveFocus();
    expect(item).toHaveAttribute("aria-disabled", "true");
    expect(item).toHaveAccessibleDescription(ownText);
    expect(item.querySelector("svg.lucide-user-minus")).toHaveAttribute("aria-hidden", "true");
  });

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
      const item = await deactivateItem(username);
      expect(item).not.toHaveAttribute("aria-disabled");
      expect(item).not.toHaveAccessibleDescription();
      await closeMenu();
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
    await expectBlockedMenuItem("administrator", "Deaktiviraj", ownText);
    await closeMenu();
    expect(await deactivateItem("petar2")).not.toHaveAttribute("aria-disabled");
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
    expect(await openRowMenuItem(getUserRow("bivsi"), "Ponovo aktiviraj")).toBeInTheDocument();
    expect(rowActions("bivsi").queryByRole("menuitem", { name: "Deaktiviraj" })).not.toBeInTheDocument();
    await closeMenu();
    await expectBlockedByRule(rowActions("bivsi").getByRole("button", { name: "Izmeni podatke korisnika bivsi" }), inactiveEditText);
    await expectBlockedMenuItem("bivsi", "Promeni ulogu", inactiveEditText);
    expect(server.calls("post", "/users/id-bivsi/deactivate")).toBe(0);
    expect(server.calls("get", "/users/id-bivsi")).toBe(0);
  });

  it("opens the confirmation for the row's account, and closing it returns focus to Još", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "marko", firstName: "Marko", lastName: "Marković" })]),
      }),
    });

    await screen.findByRole("table");
    await chooseRowMenuItem(getUserRow("marko"), "Deaktiviraj");

    const dialog = screen.getByRole("dialog", { name: "Deaktivacija korisnika" });
    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));
    expect(rowActions("marko").getByRole("button", { name: "Još" })).toHaveFocus();
  });
});

describe("reactivate action on the user list", () => {
  const originalAdapter = api.defaults.adapter;
  const limitText =
    "Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  const rowActions = (username: string) => within(getUserRow(username));
  const reactivateItem = (username: string) => openRowMenuItem(getUserRow(username), "Ponovo aktiviraj");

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

  it("is the last menu item only on deactivated accounts, where active accounts have the deactivate item", async () => {
    startWithCount(2);

    await screen.findByRole("table");
    for (const username of ["administrator", "aktivan"]) {
      expect(await openRowMenuItem(getUserRow(username), "Deaktiviraj")).toBeInTheDocument();
      expect(rowActions(username).queryByRole("menuitem", { name: "Ponovo aktiviraj" })).not.toBeInTheDocument();
      await closeMenu();
    }
    expect(rowActions("bivsi").queryByRole("button", { name: "Ponovo aktiviraj" })).not.toBeInTheDocument();
    const item = await reactivateItem("bivsi");
    expect(within(rowActions("bivsi").getByRole("menu")).getAllByRole("menuitem").at(-1)).toBe(item);
    expect(item.querySelector("svg.lucide-user-check")).toHaveAttribute("aria-hidden", "true");
    expect(rowActions("bivsi").queryByRole("menuitem", { name: "Deaktiviraj" })).not.toBeInTheDocument();
  });

  it.each([0, 1, 5])("is enabled without an explanation at %i active accounts", async (count) => {
    startWithCount(count);

    await screen.findByRole("table");
    const item = await reactivateItem("bivsi");
    expect(item).not.toHaveAttribute("aria-disabled");
    expect(item).not.toHaveAccessibleDescription();
  });

  it.each([6, 7])("is blocked, not hidden, with the limit explanation at %i active accounts", async (count) => {
    const { server } = startWithCount(count);

    await screen.findByRole("table");
    await expectBlockedMenuItem("bivsi", "Ponovo aktiviraj", limitText);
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
    await chooseRowMenuItem(getUserRow("bivsi"), "Ponovo aktiviraj");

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
      await expectAllowedMenuItem(username, "Resetuj lozinku");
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
    await expectBlockedMenuItem("administrator", "Resetuj lozinku", ownText);
    await expectAllowedMenuItem("petar2", "Resetuj lozinku");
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
    await expectBlockedMenuItem("bivsi", "Resetuj lozinku", inactiveText);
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
    await chooseRowMenuItem(getUserRow("marko"), "Resetuj lozinku");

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
      await expectAllowedMenuItem(username, "Otključaj");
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
    await expectBlockedMenuItem("administrator", "Otključaj", ownText);
    await expectAllowedMenuItem("drugi", "Otključaj");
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
    await expectBlockedMenuItem("bivsi", "Otključaj", inactiveText);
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
    await expectBlockedMenuItem("marko", "Otključaj", notLockedText);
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
    await chooseRowMenuItem(getUserRow("marko"), "Otključaj");

    const dialog = screen.getByRole("dialog", { name: "Otključavanje korisnika" });
    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
  });
});

describe("more-actions menu on the user list", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  const buttonNames = (username: string) =>
    within(within(getUserRow(username)).getAllByRole("cell")[4])
      .getAllByRole("button")
      .map((button) => button.textContent);

  it("leaves exactly Izmeni and Još on every row", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list(
          [row({ username: "administrator" }), row({ username: "marko" }), row({ username: "bivsi", isActive: false })],
          { activeAccountCount: 2 },
        ),
      }),
    });

    await screen.findByRole("table");
    expect(buttonNames("administrator")).toEqual(["Izmeni", "Još"]);
    expect(buttonNames("marko")).toEqual(["Izmeni", "Još"]);
    expect(buttonNames("bivsi")).toEqual(["Izmeni", "Još"]);
    // The edit button's accessible name is the full action with the username, with the pencil
    // icon before the text.
    const icon = (username: string, name: string | RegExp) =>
      within(getUserRow(username)).getByRole("button", { name }).querySelector("svg")?.getAttribute("class");
    expect(within(getUserRow("marko")).getByRole("button", { name: "Izmeni podatke korisnika marko" })).toHaveTextContent(/^Izmeni$/);
    expect(icon("marko", "Izmeni podatke korisnika marko")).toContain("lucide-pencil");
    const more = within(getUserRow("marko")).getByRole("button", { name: "Još" });
    expect(more).toHaveAttribute("aria-haspopup", "menu");
    expect(more).toHaveAttribute("aria-expanded", "false");
  });

  it("closes before the chosen dialog opens, and closing the dialog returns focus to Još", async () => {
    start("/korisnici", {
      users: () => ({
        status: 200,
        data: list([row({ username: "administrator" }), row({ username: "marko", isLockedOut: true })]),
      }),
    });

    await screen.findByRole("table");
    await chooseRowMenuItem(getUserRow("marko"), "Otključaj");

    const dialog = screen.getByRole("dialog", { name: "Otključavanje korisnika" });
    expect(screen.queryByRole("menu", { hidden: true })).not.toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(within(getUserRow("marko")).getByRole("button", { name: "Još" })).toHaveFocus();
  });

  it("opens upward, fully inside the window, on the last row of a full page", async () => {
    const users = Array.from({ length: 25 }, (_, index) => row({ username: `korisnik${String(index + 1).padStart(2, "0")}` }));
    start("/korisnici", {
      users: () => ({ status: 200, data: list(users, { totalCount: 30, totalPages: 2, activeAccountCount: 6 }) }),
    });
    await screen.findByRole("table");
    const windowHeight = window.innerHeight;
    const lastMore = within(getUserRow("korisnik25")).getByRole("button", { name: "Još" });
    const box = (left: number, top: number, width: number, height: number) =>
      ({ left, top, width, height, right: left + width, bottom: top + height, x: left, y: top, toJSON: () => ({}) }) as DOMRect;
    // The last row's Još sits just above the window's bottom edge, with no room for the menu below.
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) {
      if (this === lastMore) {
        return box(900, windowHeight - 50, 60, 34);
      }
      if (this.getAttribute("role") === "menu") {
        return box(0, 0, 240, 210);
      }
      return box(0, 0, 0, 0);
    });

    await userEvent.click(lastMore);

    const menu = within(getUserRow("korisnik25")).getByRole("menu");
    expect(menu).toHaveAttribute("data-side", "above");
    const top = parseFloat(menu.style.top);
    expect(top).toBe(windowHeight - 50 - 6 - 210);
    expect(top).toBeGreaterThanOrEqual(8);
    expect(parseFloat(menu.style.left) + 240).toBeLessThanOrEqual(window.innerWidth - 8);
    expect(within(menu).getByRole("menuitem", { name: "Promeni ulogu" })).toHaveFocus();
  });
});

describe("empty contact values on the user list", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    setScreen("wide");
  });

  const users = () =>
    list([
      row({ username: "samoemail", email: "ana@example.com" }),
      row({ username: "samotelefon", phoneNumber: "060 111 222" }),
      row({ username: "bezkontakta" }),
    ]);

  it("shows only the contact values that exist, and one muted nije uneto when both are missing", async () => {
    start("/korisnici", { users: () => ({ status: 200, data: users() }) });

    await findUserRow("bezkontakta");
    const contact = (username: string) => within(getUserRow(username)).getAllByRole("cell")[3];
    const lines = (username: string) => Array.from(contact(username).querySelectorAll(".contact > *")).map((line) => line.textContent);
    expect(lines("samoemail")).toEqual(["ana@example.com"]);
    expect(lines("samotelefon")).toEqual(["060 111 222"]);
    expect(within(contact("samotelefon")).getByText("060 111 222")).toHaveClass("contact__phone");
    expect(lines("bezkontakta")).toEqual(["nije uneto"]);
    expect(within(contact("bezkontakta")).getByText("nije uneto")).toHaveClass("empty-value");
    expect(contact("bezkontakta")).toHaveAccessibleName("nije uneto");
    expect(screen.queryByText("—")).not.toBeInTheDocument();
  });

  it("leaves the contact block out of the card of a user with neither email nor phone", async () => {
    setScreen("narrow");
    start("/korisnici", { users: () => ({ status: 200, data: users() }) });

    const card = await findUserCard("bezkontakta");
    expect(card.querySelector(".contact")).toBeNull();
    expect(within(card).queryByText("nije uneto")).not.toBeInTheDocument();
    expect(Array.from(getUserCard("samoemail").querySelectorAll(".contact > *")).map((line) => line.textContent)).toEqual(["ana@example.com"]);
    expect(Array.from(getUserCard("samotelefon").querySelectorAll(".contact > *")).map((line) => line.textContent)).toEqual(["060 111 222"]);
  });
});

describe("user list on a narrow screen", () => {
  const originalAdapter = api.defaults.adapter;
  const ownDeactivateText = "Vaš nalog može da deaktivira drugi administrator.";
  const inactiveEditText = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  const users = () =>
    list(
      [
        row({ username: "administrator", firstName: "Petar", lastName: "Petrović", role: "Administrator" }),
        row({
          username: "marko",
          firstName: "Marko",
          lastName: "Marković",
          email: "marko@example.com",
          phoneNumber: "060 123 456",
          isLockedOut: true,
          mustChangePassword: true,
        }),
        row({ username: "bivsi", firstName: "Bivši", lastName: "Korisnik", isActive: false, role: "Viewer" }),
      ],
      { activeAccountCount: 2 },
    );

  function startWithUsers() {
    return start("/korisnici", { users: () => ({ status: 200, data: users() }) });
  }

  const actionNames = (card: HTMLElement) =>
    within(card.querySelector<HTMLElement>(".record-card__actions")!)
      .getAllByRole("button")
      .map((button) => button.textContent);

  it("shows one card per user, with no table, and the table with no cards on a wide screen", async () => {
    setScreen("narrow");
    const { unmount } = startWithUsers();

    await findUserCard("marko");
    expect(screen.getAllByRole("listitem").filter((item) => item.classList.contains("record-card"))).toHaveLength(3);
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.queryAllByRole("row")).toHaveLength(0);
    await openFilterBox();
    // The active-accounts card, the filter bar, and the pager stay around the cards.
    expect(activeAccountsCard()).toBeInTheDocument();
    expect(screen.getByRole("search")).toBeInTheDocument();
    expect(screen.getByText(/Prikazano/)).toBeInTheDocument();
    unmount();

    setScreen("wide");
    startWithUsers();
    await findUserRow("marko");
    expect(document.querySelector(".card-list, .record-card")).toBeNull();
  });

  it("shows the user's data in the card's top, middle, and bottom areas, with the full name as its heading", async () => {
    setScreen("narrow");
    startWithUsers();

    const card = await findUserCard("marko");
    const top = within(card.querySelector<HTMLElement>(".record-card__top")!);
    const middle = within(card.querySelector<HTMLElement>(".record-card__middle")!);
    const heading = within(card).getByRole("heading", { level: 2 });
    expect(heading).toHaveTextContent(/^Marko Marković$/);
    expect(top.getByRole("heading")).toBe(heading);
    expect(top.getByText("marko", { exact: true })).toBeInTheDocument();
    expect(top.getByText("Aktivan")).toBeInTheDocument();
    expect(top.getByText("MM")).toHaveAttribute("aria-hidden", "true");
    expect(middle.getByText("Operater")).toBeInTheDocument();
    expect(middle.getByText("Zaključan")).toBeInTheDocument();
    expect(middle.getByText("Čeka promenu lozinke")).toBeInTheDocument();
    expect(middle.getByText("marko@example.com")).toBeInTheDocument();
    expect(middle.getByText("060 123 456")).toBeInTheDocument();
    expect(actionNames(card)).toEqual(["Izmeni", "Još"]);
    const editButton = within(card).getByRole("button", { name: "Izmeni podatke korisnika marko" });
    expect(heading.compareDocumentPosition(editButton) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();

    const inactive = getUserCard("bivsi");
    expect(within(inactive).getByRole("heading")).toHaveTextContent("Bivši Korisnik");
    expect(within(inactive).getByText("Neaktivan")).toBeInTheDocument();
    expect(within(inactive).getByText("Posmatrač")).toBeInTheDocument();
    expect(inactive).toHaveClass("user-card--inactive");
    expect(getUserCard("marko")).not.toHaveClass("user-card--inactive");
    expect(actionNames(inactive)).toEqual(["Izmeni", "Još"]);
  });

  it("opens the deactivation confirmation from a card", async () => {
    setScreen("narrow");
    startWithUsers();

    await chooseRowMenuItem(await findUserCard("marko"), "Deaktiviraj");

    const dialog = screen.getByRole("dialog", { name: "Deaktivacija korisnika" });
    expect(within(dialog).getByText("marko", { selector: "strong" })).toBeInTheDocument();
    expect(dialog).toHaveTextContent("(Marko Marković)");
  });

  it("opens the edit panel from a card", async () => {
    setScreen("narrow");
    const { server } = startWithUsers();

    await userEvent.click(within(await findUserCard("marko")).getByRole("button", { name: "Izmeni podatke korisnika marko" }));

    expect(screen.getByRole("dialog", { name: "Izmena podataka korisnika" })).toBeInTheDocument();
    await waitFor(() => expect(server.calls("get", "/users/id-marko")).toBe(1));
  });

  it("blocks the same card actions with the same reasons as on the row", async () => {
    setScreen("narrow");
    startWithUsers();
    await findUserCard("marko");

    await expectBlockedMenuItem("administrator", "Deaktiviraj", ownDeactivateText, getUserCard);
    await closeMenu();
    await expectBlockedByRule(within(getUserCard("bivsi")).getByRole("button", { name: "Izmeni podatke korisnika bivsi" }), inactiveEditText);
    await expectBlockedMenuItem("administrator", "Promeni ulogu", "Ulogu vašeg naloga može da promeni drugi administrator.", getUserCard);
    await expectBlockedMenuItem("administrator", "Otključaj", "Vaš nalog može da otključa drugi administrator.", getUserCard);
    await expectBlockedMenuItem("bivsi", "Promeni ulogu", inactiveEditText, getUserCard);
    await expectBlockedMenuItem(
      "bivsi",
      "Resetuj lozinku",
      "Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.",
      getUserCard,
    );
    await expectBlockedMenuItem("bivsi", "Otključaj", "Nalog je neaktivan i ne može se otključati.", getUserCard);
    await expectAllowedMenuItem("marko", "Otključaj", getUserCard);
    await expectAllowedMenuItem("marko", "Promeni ulogu", getUserCard);
  });

  it("opens the chosen dialog from a card's Još menu", async () => {
    setScreen("narrow");
    startWithUsers();

    await chooseRowMenuItem(await findUserCard("marko"), "Otključaj");

    expect(screen.getByRole("dialog", { name: "Otključavanje korisnika" })).toBeInTheDocument();
    expect(screen.queryByRole("menu", { hidden: true })).not.toBeInTheDocument();
  });

  it("never shows the table on the first render of a narrow screen", async () => {
    setScreen("narrow");
    const tablesAdded: Node[] = [];
    const observer = new MutationObserver((mutations) => {
      for (const mutation of mutations) {
        mutation.addedNodes.forEach((node) => {
          if (node instanceof Element && (node.matches("table") || node.querySelector("table"))) {
            tablesAdded.push(node);
          }
        });
      }
    });
    observer.observe(document.body, { childList: true, subtree: true });

    startWithUsers();
    await findUserCard("marko");
    observer.disconnect();

    expect(tablesAdded).toHaveLength(0);
  });

  describe("printing", () => {
    // Ends any printing a failed test left open, while the page is still mounted (the shared
    // cleanup unmounts it afterwards), so the next test does not start in print mode.
    afterEach(() => {
      act(() => {
        window.dispatchEvent(new Event("afterprint"));
      });
    });

    it("prints the table, swapped in before the print snapshot, and shows the cards again afterwards", async () => {
      setScreen("narrow");
      startWithUsers();
      await findUserCard("marko");

      // Edge and Firefox still report the narrow screen query when printing starts, and the
      // browser takes its snapshot right after the beforeprint handlers, so the check is synchronous.
      window.dispatchEvent(new Event("beforeprint"));
      expectOnlyLayout("wide");
      expect(getUserRow("marko")).toBeInTheDocument();

      act(() => {
        window.dispatchEvent(new Event("afterprint"));
      });
      expectOnlyLayout("narrow");
      expect(getUserCard("marko")).toBeInTheDocument();
    });

    it("closes a card's open Još menu when printing starts", async () => {
      setScreen("narrow");
      startWithUsers();
      await openRowMenuItem(await findUserCard("marko"), "Otključaj");

      window.dispatchEvent(new Event("beforeprint"));
      expect(screen.queryByRole("menu", { hidden: true })).not.toBeInTheDocument();

      act(() => {
        window.dispatchEvent(new Event("afterprint"));
      });
      expect(within(getUserCard("marko")).getByRole("button", { name: "Još" })).toHaveAttribute("aria-expanded", "false");
    });
  });

  describe("crossing the breakpoint", () => {
    /**
     * Crosses the breakpoint and returns every `Još` menu that the new layout drew while it
     * switched, even one drawn for a single render and removed again. A menu shows up in an added
     * or a removed subtree; the menu that was open before the switch is not counted.
     */
    function crossTo(layout: ScreenLayout): Element[] {
      const before = new Set(document.querySelectorAll('[role="menu"]'));
      const seen = new Set<Element>();
      const collect = (mutations: MutationRecord[]) => {
        for (const mutation of mutations) {
          [...Array.from(mutation.addedNodes), ...Array.from(mutation.removedNodes)].forEach((node) => {
            if (node instanceof Element) {
              [node, ...Array.from(node.querySelectorAll("*"))]
                .filter((element) => element.matches('[role="menu"]') && !before.has(element))
                .forEach((element) => seen.add(element));
            }
          });
        }
      };
      const observer = new MutationObserver(collect);
      observer.observe(document.body, { childList: true, subtree: true });
      setScreen(layout);
      collect(observer.takeRecords());
      observer.disconnect();
      return Array.from(seen);
    }

    it("keeps exactly one layout and closes an open Još menu in both directions", async () => {
      const user = userEvent.setup();
      startWithUsers();

      await openRowMenuItem(await findUserRow("marko"), "Otključaj", user);
      expect(screen.getByRole("menu")).toBeInTheDocument();

      expect(crossTo("narrow")).toEqual([]);
      expectOnlyLayout("narrow");
      expect(screen.queryByRole("menu", { hidden: true })).not.toBeInTheDocument();
      expect(within(getUserCard("marko")).getByRole("button", { name: "Još" })).toHaveAttribute("aria-expanded", "false");

      await openRowMenuItem(getUserCard("marko"), "Otključaj", user);
      expect(screen.getByRole("menu")).toBeInTheDocument();

      expect(crossTo("wide")).toEqual([]);
      expectOnlyLayout("wide");
      expect(screen.queryByRole("menu", { hidden: true })).not.toBeInTheDocument();
      expect(within(getUserRow("marko")).getByRole("button", { name: "Još" })).toHaveAttribute("aria-expanded", "false");
    });

    it("closes an open reason bubble in both directions", async () => {
      startWithUsers();
      const tap = (target: Element) => userEvent.pointer({ keys: "[TouchA]", target });
      const bubbleOf = (button: HTMLElement) => document.getElementById(button.getAttribute("aria-describedby")!)!;
      // The blocked Izmeni of the deactivated account keeps its reason bubble on the row and the card.
      const blockedEdit = () =>
        within(document.querySelector<HTMLElement>("table, .card-list")!).getByRole("button", {
          name: "Izmeni podatke korisnika bivsi",
        });

      await findUserRow("marko");
      await tap(blockedEdit());
      expect(bubbleOf(blockedEdit())).toBeVisible();

      setScreen("narrow");
      expectOnlyLayout("narrow");
      expect(bubbleOf(blockedEdit())).not.toBeVisible();
      expect(within(getUserCard("bivsi")).getByRole("button", { name: "Izmeni podatke korisnika bivsi" })).toBe(blockedEdit());

      await tap(blockedEdit());
      expect(bubbleOf(blockedEdit())).toBeVisible();

      setScreen("wide");
      expectOnlyLayout("wide");
      expect(bubbleOf(blockedEdit())).not.toBeVisible();
    });

    it.each([
      ["Deaktiviraj", "Deaktivacija korisnika"],
      ["Izmeni podatke korisnika marko", "Izmena podataka korisnika"],
    ])("keeps the open %s dialog or panel, and the focus in it, in both directions", async (action, title) => {
      startWithUsers();

      const markoRow = await findUserRow("marko");
      if (action === "Deaktiviraj") {
        await chooseRowMenuItem(markoRow, action);
      } else {
        await userEvent.click(within(markoRow).getByRole("button", { name: action }));
      }
      const dialog = screen.getByRole("dialog", { name: title });
      await waitFor(() => expect(dialog).toContainElement(document.activeElement as HTMLElement));
      const focused = document.activeElement;

      setScreen("narrow");
      expectOnlyLayout("narrow");
      expect(screen.getByRole("dialog", { name: title })).toBe(dialog);
      expect(document.activeElement).toBe(focused);

      setScreen("wide");
      expectOnlyLayout("wide");
      expect(screen.getByRole("dialog", { name: title })).toBe(dialog);
      expect(document.activeElement).toBe(focused);
    });
  });
});

describe("user list filter box on a narrow screen", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    // Ends any printing a failed print test left open, while the page is still mounted.
    act(() => {
      window.dispatchEvent(new Event("afterprint"));
    });
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  /** Starts the list with every read recorded and waits for its first answer. */
  async function startRecording(layout: ScreenLayout = "narrow") {
    setScreen(layout);
    const requests: Record<string, unknown>[] = [];
    start("/korisnici", {
      users: (config) => {
        requests.push({ ...(config.params as Record<string, unknown>) });
        return { status: 200, data: list([row({ username: "marko" })]) };
      },
    });
    await waitFor(() => expect(document.querySelector("table, .card-list")).toBeInTheDocument());
    return { requests, user: userEvent.setup() };
  }

  function expectBox(title: string, line: string) {
    expect(filterBoxTitle()).toHaveTextContent(title);
    expect(filterBoxTitle().textContent).toBe(title);
    expect(filterBoxLine().textContent).toBe(line);
  }

  it("starts closed, with the title and the status, and no filter control within reach", async () => {
    await startRecording();

    expectBox("Filteri", "Aktivni");
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    expect(filterBoxLine()).toBeVisible();
    expect(screen.queryByRole("search")).not.toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "Status" })).not.toBeInTheDocument();
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Pretraga")).not.toBeVisible();
    // The active-accounts card stays outside the box, above the panel.
    expect(activeAccountsCard()).toBeVisible();
    expect(activeAccountsCard()!.closest(".list-panel")).toBeNull();
  });

  it("shows the changed filters in the title and the line, stays open, and ignores the sort", async () => {
    const { requests, user } = await startRecording();
    await openFilterBox(user);

    await user.click(statusButton("Svi"));
    expectBox("Filteri (1)", "Svi");
    await user.selectOptions(screen.getByLabelText("Uloga"), "Operater");
    expectBox("Filteri (2)", "Svi · Operater");
    await user.selectOptions(screen.getByLabelText("Uloga"), "Sve uloge");
    expectBox("Filteri (1)", "Svi");
    await user.click(statusButton("Aktivni"));
    expectBox("Filteri", "Aktivni");

    const before = [filterBoxTitle().textContent!, filterBoxLine().textContent!] as const;
    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Ime");
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ sort: "firstName" }));
    expectBox(...before);
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("search")).toBeVisible();
  });

  it("shows only an applied search, trimmed, whichever way it is applied", async () => {
    const { requests, user } = await startRecording();
    await openFilterBox(user);
    const search = screen.getByLabelText("Pretraga");

    await user.type(search, " petr ");
    expectBox("Filteri", "Aktivni");
    await user.click(screen.getByRole("button", { name: "Pretraži" }));
    expectBox("Filteri (1)", "Aktivni · „petr“");
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "true");

    // Until the emptied search is applied, the list is still limited by the old one.
    await user.clear(search);
    expectBox("Filteri (1)", "Aktivni · „petr“");
    await user.type(search, "{Enter}");
    expectBox("Filteri", "Aktivni");

    await user.type(search, "ana{Enter}");
    expectBox("Filteri (1)", "Aktivni · „ana“");

    await user.clear(search);
    await user.type(search, "iva");
    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Ime");
    expectBox("Filteri (1)", "Aktivni · „iva“");

    await user.clear(search);
    await user.type(search, "eva");
    await user.selectOptions(screen.getByLabelText("Uloga"), "Operater");
    expectBox("Filteri (2)", "Aktivni · Operater · „eva“");
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ search: "eva" }));
  });

  it("sends no request and keeps the filters and the typed text when it closes or the width crosses the breakpoint", async () => {
    const { requests, user } = await startRecording();
    await openFilterBox(user);
    await user.selectOptions(screen.getByLabelText("Uloga"), "Operater");
    await waitFor(() => expect(requests).toHaveLength(2));
    await user.type(screen.getByLabelText("Pretraga"), "petr");
    const expectKept = () => {
      expect(screen.getByLabelText("Uloga")).toHaveDisplayValue("Operater");
      expect(screen.getByLabelText("Pretraga")).toHaveValue("petr");
      expect(requests).toHaveLength(2);
    };

    await user.click(filterBoxTitle());
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    expectBox("Filteri (1)", "Aktivni · Operater");
    expectKept();

    setScreen("wide");
    expect(document.querySelector(".filter-box")).toBeNull();
    expect(screen.getByRole("search")).toBeVisible();
    expectKept();

    setScreen("narrow");
    expect(screen.queryByRole("search")).not.toBeInTheDocument();
    expectKept();
    await openFilterBox(user);
    expect(screen.getByRole("search")).toBeVisible();
    expectKept();

    // The kept text is still only typed; the next search applies it.
    await user.click(screen.getByRole("button", { name: "Pretraži" }));
    await waitFor(() => expect(requests).toHaveLength(3));
    expect(requests.at(-1)).toMatchObject({ search: "petr" });
  });

  it("does not exist on a wide screen or in print, where the filters are always visible", async () => {
    await startRecording("wide");
    expect(document.querySelector(".filter-box")).toBeNull();
    expect(screen.getByRole("search")).toBeVisible();

    setScreen("narrow");
    expect(filterBoxTitle()).toBeVisible();
    window.dispatchEvent(new Event("beforeprint"));
    expect(document.querySelector(".filter-box")).toBeNull();
    expect(screen.getByRole("search")).toBeVisible();
    expect(screen.getByRole("table")).toBeInTheDocument();
  });
});
