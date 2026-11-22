import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const roles = ["Administrator", "Operator", "Viewer"];

function driver(overrides: Partial<Driver> & Pick<Driver, "id">): Driver {
  return {
    firstName: "Ime",
    lastName: "Prezime",
    phoneNumber: null,
    note: null,
    isActive: true,
    deactivation: null,
    version: 1,
    ...overrides,
  };
}

function list(items: Driver[], overrides: Partial<DriverList> = {}): DriverList {
  return {
    items,
    page: 1,
    pageSize: 25,
    totalCount: items.length,
    totalPages: items.length === 0 ? 0 : 1,
    ...overrides,
  };
}

function start(route: string, options: { role?: string; drivers?: (config: InternalAxiosRequestConfig) => Reply } = {}) {
  const server = createSessionServer();
  const role = options.role ?? "Viewer";
  server.on("get /auth/session", (config) =>
    reply(config, {
      status: 200,
      data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime },
    }),
  );
  const drivers = options.drivers ?? (() => ({ status: 200, data: list([driver({ id: 1, firstName: "Marko", lastName: "Petrović" })]) }));
  server.on("get /drivers", (config) => reply(config, drivers(config)));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

describe("driver list page", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(roles)("shows the list to a normal %s session", async (role) => {
    const { server } = start("/vozaci", { role });

    expect(await screen.findByRole("heading", { name: "Vozači" })).toBeInTheDocument();
    expect(await screen.findByRole("cell", { name: "Petrović Marko" })).toBeInTheDocument();
    expect(server.calls("get", "/drivers")).toBe(1);
  });

  it.each(roles)("links to the driver list from the side menu for a %s", async (role) => {
    start("/", { role });

    const link = await screen.findByRole("link", { name: "Vozači" });
    expect(link).toHaveAttribute("href", "/vozaci");
    await userEvent.click(link);
    expect(await screen.findByRole("heading", { name: "Vozači" })).toBeInTheDocument();
  });

  it("shows the last name before the first name, the phone number, and the state, without the note", async () => {
    start("/vozaci", {
      drivers: () => ({
        status: 200,
        data: list([
          driver({ id: 1, firstName: "Marko", lastName: "Anić", phoneNumber: "064 123 4567", note: "Vozi noću." }),
          driver({ id: 2, firstName: "Đorđe", lastName: "Đorđević" }),
        ]),
      }),
    });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Prezime i ime",
      "Broj telefona",
      "Status",
    ]);
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows.map((row) => within(row).getAllByRole("cell").map((cell) => cell.textContent))).toEqual([
      ["Anić Marko", "064 123 4567", "Aktivan"],
      ["Đorđević Đorđe", "", "Aktivan"],
    ]);
    expect(screen.queryByText("Vozi noću.")).not.toBeInTheDocument();
  });

  it("requests the default first page", async () => {
    const { server } = start("/vozaci");

    await screen.findByRole("table");
    const requests = server.adapter.mock.calls.filter(([config]) => config.url === "/drivers");
    expect(requests.map(([config]) => config.params)).toEqual([{ page: 1 }]);
  });

  it("moves between pages with the page navigation", async () => {
    const pages: number[] = [];
    start("/vozaci", {
      drivers: (config) => {
        const page = Number(config.params.page);
        pages.push(page);
        return {
          status: 200,
          data: list([driver({ id: page, lastName: `Prezime${page}` })], { page, totalCount: 26, totalPages: 2 }),
        };
      },
    });

    expect(await screen.findByText("Strana 1 od 2")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Prethodna" })).toBeDisabled();
    await userEvent.click(screen.getByRole("button", { name: "Sledeća" }));

    expect(await screen.findByText("Strana 2 od 2")).toBeInTheDocument();
    expect(await screen.findByRole("cell", { name: "Prezime2 Ime" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Sledeća" })).toBeDisabled();
    expect(pages).toEqual([1, 2]);
  });

  it("shows no page navigation for a single page", async () => {
    start("/vozaci");

    await screen.findByRole("table");
    expect(screen.queryByRole("navigation", { name: "Stranice" })).not.toBeInTheDocument();
  });

  it("explains an empty list without a table", async () => {
    start("/vozaci", { drivers: () => ({ status: 200, data: list([]) }) });

    expect(await screen.findByText("Nema vozača za prikaz.")).toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("reports a server failure of the list", async () => {
    start("/vozaci", { drivers: () => ({ status: 500 }) });

    expect(await screen.findByText("Lista vozača trenutno nije dostupna.")).toHaveAttribute("role", "alert");
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });
});
