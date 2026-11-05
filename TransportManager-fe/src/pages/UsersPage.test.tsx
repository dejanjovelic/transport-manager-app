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
    ]);
    const cells = (username: string) =>
      within(screen.getByRole("row", { name: new RegExp(`^${username} `) }))
        .getAllByRole("cell")
        .map((cell) => cell.textContent);
    expect(cells("administrator")).toEqual([
      "administrator", "Petar Petrović", "Administrator", "Aktivan", "petar@example.com", "011 123 456", "",
    ]);
    expect(cells("operater")).toEqual(["operater", "Ana Anić", "Operater", "Aktivan", "", "", "Zaključan"]);
    expect(cells("posmatrac")).toEqual([
      "posmatrac", "Đorđe Đorđević", "Posmatrač", "Aktivan", "", "", "Čeka promenu lozinke",
    ]);
    expect(cells("bezuloge")).toEqual(["bezuloge", "Nikola Nikolić", "Neispravna uloga", "Aktivan", "", "", ""]);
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

  it("shows no page controls when everything fits on one page", async () => {
    start("/korisnici");

    expect(await screen.findByRole("table")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("navigation", { name: "Stranice" })).not.toBeInTheDocument());
  });
});

describe("home page link to the user list", () => {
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
