import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
import { renderApp } from "../test/renderApp";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const roles = ["Administrator", "Operator", "Viewer"];

function driver(overrides: Partial<Driver> & Pick<Driver, "id">): Driver {
  return {
    firstName: "Ime",
    lastName: "Prezime",
    phoneNumber: null,
    note: null,
    currentVehicle: null,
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

  it("shows the last name before the first name, the phone number, the vehicle, and the state, without the note", async () => {
    start("/vozaci", {
      drivers: () => ({
        status: 200,
        data: list([
          driver({
            id: 1,
            firstName: "Marko",
            lastName: "Anić",
            phoneNumber: "064 123 4567",
            note: "Vozi noću.",
            currentVehicle: { id: 3, plate: "BG 253-KL" },
          }),
          driver({ id: 2, firstName: "Đorđe", lastName: "Đorđević" }),
        ]),
      }),
    });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Prezime i ime",
      "Broj telefona",
      "Vozilo",
      "Status",
    ]);
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows.map((row) => within(row).getAllByRole("cell").map((cell) => cell.textContent))).toEqual([
      ["Anić Marko", "064 123 4567", "BG 253-KL", "Aktivan"],
      ["Đorđević Đorđe", "nije uneto", "Bez vozila", "Aktivan"],
    ]);
    // The missing phone number and vehicle are muted italic text that a screen reader reads as written.
    const empty = within(rows[1]).getAllByRole("cell");
    expect(empty[1]).toHaveAccessibleName("nije uneto");
    expect(within(empty[1]).getByText("nije uneto")).toHaveClass("empty-value");
    expect(empty[2]).toHaveAccessibleName("Bez vozila");
    expect(within(empty[2]).getByText("Bez vozila")).toHaveClass("empty-value");
    expect(screen.queryByText("—")).not.toBeInTheDocument();
    expect(screen.queryByText("Vozi noću.")).not.toBeInTheDocument();
  });

  it("hides the row-actions column from a Viewer, so the list has no empty column", async () => {
    start("/vozaci", { role: "Viewer" });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader")).toHaveLength(4);
    expect(within(table).queryByRole("columnheader", { name: "Radnje" })).not.toBeInTheDocument();
    expect(within(within(table).getAllByRole("row")[1]).getAllByRole("cell")).toHaveLength(4);
    expect(within(table).queryByRole("button")).not.toBeInTheDocument();
  });

  it.each(["Operator", "Administrator"])("shows the row-actions column with Izmeni to an %s", async (role) => {
    start("/vozaci", { role });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Prezime i ime",
      "Broj telefona",
      "Vozilo",
      "Status",
      "Radnje",
    ]);
    const cells = within(within(table).getAllByRole("row")[1]).getAllByRole("cell");
    expect(cells).toHaveLength(5);
    expect(within(cells[4]).getAllByRole("button").map((button) => button.textContent)).toEqual(["Izmeni"]);
    // The visible label is short; the accessible name is the full action with the driver's name.
    const edit = within(cells[4]).getByRole("button");
    expect(edit).toHaveAccessibleName(`Izmeni podatke vozača ${cells[0].textContent}`);
    expect(edit.querySelector("svg.lucide-pencil")).toHaveAttribute("aria-hidden", "true");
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

  it("shows the state as a pill and mutes an inactive driver's row", async () => {
    start("/vozaci", {
      drivers: () => ({
        status: 200,
        data: list([
          driver({ id: 1, firstName: "Marko", lastName: "Anić" }),
          driver({ id: 2, firstName: "Jovan", lastName: "Bojić", isActive: false }),
        ]),
      }),
    });

    const activeRow = (await screen.findByRole("cell", { name: "Anić Marko" })).closest("tr")!;
    const inactiveRow = screen.getByRole("cell", { name: "Bojić Jovan" }).closest("tr")!;
    expect(within(activeRow).getByText("Aktivan")).toHaveClass("status-pill", "status-pill--active");
    expect(within(inactiveRow).getByText("Neaktivan")).toHaveClass("status-pill", "status-pill--inactive");
    expect(activeRow).not.toHaveClass("users-table__row--inactive");
    expect(inactiveRow).toHaveClass("users-table__row--inactive");
  });

  it("shows the page head and the pager line with the shown and total counts", async () => {
    start("/vozaci", {
      drivers: () => ({
        status: 200,
        data: list([driver({ id: 1 }), driver({ id: 2 })], { totalCount: 27, totalPages: 2 }),
      }),
    });

    const heading = await screen.findByRole("heading", { level: 1, name: "Vozači" });
    expect(heading.parentElement).toHaveClass("page-head");
    await screen.findByRole("table");
    expect(document.querySelector(".pager__summary")).toHaveTextContent("Prikazano 2 od 27");
  });

  describe("on a narrow screen", () => {
    beforeEach(() => {
      setScreen("narrow");
    });

    it("shows one card per driver with the name, the phone, and the vehicle, without a table, state pill, or actions", async () => {
      start("/vozaci", {
        drivers: () => ({
          status: 200,
          data: list([
            driver({
              id: 1,
              firstName: "Marko",
              lastName: "Anić",
              phoneNumber: "064 123 4567",
              note: "Vozi noću.",
              currentVehicle: { id: 3, plate: "BG 253-KL" },
            }),
            driver({ id: 2, firstName: "Jovan", lastName: "Bojić", isActive: false }),
          ]),
        }),
      });

      await screen.findByRole("heading", { name: "Anić Marko" });
      const cards = Array.from(document.querySelectorAll<HTMLElement>(".card-list > .record-card"));
      expect(screen.queryByRole("table")).not.toBeInTheDocument();
      expect(cards.map((card) => within(card).getByRole("heading").textContent)).toEqual(["Anić Marko", "Bojić Jovan"]);
      const facts = (card: HTMLElement) =>
        Array.from(card.querySelectorAll(".record-card__middle dl > div")).map((fact) => [
          fact.querySelector("dt")?.textContent,
          fact.querySelector("dd")?.textContent,
        ]);
      expect(cards[0].querySelector(".record-card__middle .contact")).toHaveTextContent("064 123 4567");
      expect(facts(cards[0])).toEqual([["Vozilo", "BG 253-KL"]]);
      // A driver without a phone number shows only the vehicle line, here `Bez vozila`, and no `nije uneto`.
      expect(cards[1].querySelector(".record-card__middle .contact")).toBeNull();
      expect(facts(cards[1])).toEqual([["Vozilo", "Bez vozila"]]);
      expect(within(cards[1]).getByText("Bez vozila")).toHaveClass("empty-value");
      expect(within(cards[1]).queryByText("nije uneto")).not.toBeInTheDocument();
      expect(screen.queryByText("—")).not.toBeInTheDocument();
      for (const card of cards) {
        expect(within(card).queryByText(/^(Aktivan|Neaktivan)$/)).not.toBeInTheDocument();
        expect(within(card).queryByRole("button")).not.toBeInTheDocument();
        expect(card.querySelector(".record-card__actions")).toBeNull();
      }
      expect(screen.queryByText("Vozi noću.")).not.toBeInTheDocument();
      expect(document.querySelector(".pager__summary")).toHaveTextContent("Prikazano 2 od 2");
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
      expect(screen.getByRole("heading", { name: "Prezime1 Ime" })).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Prethodna" })).toBeDisabled();
      await userEvent.click(screen.getByRole("button", { name: "Sledeća" }));

      expect(await screen.findByText("Strana 2 od 2")).toBeInTheDocument();
      expect(await screen.findByRole("heading", { name: "Prezime2 Ime" })).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Sledeća" })).toBeDisabled();
      expect(screen.queryByRole("table")).not.toBeInTheDocument();
      expect(pages).toEqual([1, 2]);
    });

    it("explains an empty list without cards", async () => {
      start("/vozaci", { drivers: () => ({ status: 200, data: list([]) }) });

      expect(await screen.findByText("Nema vozača za prikaz.")).toBeInTheDocument();
      expect(document.querySelector(".card-list")).toBeNull();
    });
  });
});
