import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Client, ClientList } from "../api/clients";
import { renderApp } from "../test/renderApp";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const roles = ["Administrator", "Operator", "Viewer"];

const metalac: Client = { id: 1, name: "Metalac", city: "Gornji Milanovac", taxNumber: "100-123.456", isActive: true, version: 1 };
const sabacTrans: Client = { id: 2, name: "Šabac Trans", city: "Šabac", taxNumber: "ATU12345678", isActive: true, version: 4 };

function list(items: Client[], overrides: Partial<ClientList> = {}): ClientList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: items.length === 0 ? 0 : 1, ...overrides };
}

function start(route: string, options: { anonymous?: boolean; role?: string; clients?: (config: InternalAxiosRequestConfig) => Reply } = {}) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, options.anonymous
      ? { status: 401 }
      : { status: 200, data: { ...testUser, role: options.role ?? "Viewer", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  const clients = options.clients ?? (() => ({ status: 200, data: list([metalac, sabacTrans]) }));
  server.on("get /clients", (config) => reply(config, clients(config)));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

describe("client list page", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(roles)("opens from Klijenti under Šifarnici in the side menu for a %s", async (role) => {
    start("/", { role });

    const group = await screen.findByRole("list", { name: "Šifarnici" });
    const link = within(group).getByRole("link", { name: "Klijenti" });
    expect(link).toHaveAttribute("href", "/klijenti");
    await userEvent.click(link);

    expect(await screen.findByRole("heading", { name: "Klijenti", level: 1 })).toBeInTheDocument();
    expect(await screen.findByRole("cell", { name: "Metalac" })).toBeInTheDocument();
    expect(within(screen.getByRole("list", { name: "Šifarnici" })).getByRole("link")).toHaveAttribute("aria-current", "page");
  });

  it("sends an anonymous visitor to sign-in without reading clients", async () => {
    const { server } = start("/klijenti", { anonymous: true });

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(server.calls("get", "/clients")).toBe(0);
  });

  it("shows the name, city, tax number, and state in the order of the server, and requests the first page", async () => {
    const { server } = start("/klijenti");

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader").map((header) => header.textContent)).toEqual(["Naziv", "Grad", "PIB", "Status"]);
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows.map((row) => within(row).getAllByRole("cell").map((cell) => cell.textContent))).toEqual([
      ["Metalac", "Gornji Milanovac", "100-123.456", "Aktivan"],
      ["Šabac Trans", "Šabac", "ATU12345678", "Aktivan"],
    ]);
    expect(screen.getByText(/^Prikazano/)).toHaveTextContent("Prikazano 2 od 2");
    const requests = server.adapter.mock.calls.filter(([config]) => config.url === "/clients");
    expect(requests.map(([config]) => config.params)).toEqual([{ page: 1 }]);
  });

  it("shows cards with the name as the heading and no table on a narrow screen", async () => {
    setScreen("narrow");
    start("/klijenti");

    const heading = await screen.findByRole("heading", { name: "Metalac", level: 2 });
    const card = heading.closest<HTMLElement>(".record-card")!;
    expect(within(card).getByText("Aktivan")).toBeInTheDocument();
    expect(within(card).getAllByRole("term").map((term) => term.textContent)).toEqual(["Grad", "PIB"]);
    expect(within(card).getAllByRole("definition").map((value) => value.textContent)).toEqual(["Gornji Milanovac", "100-123.456"]);
    expect(document.querySelectorAll(".record-card")).toHaveLength(2);
    expect(document.querySelector("table")).toBeNull();
  });

  it("shows no cards on a wide screen", async () => {
    start("/klijenti");

    await screen.findByRole("table");
    expect(document.querySelector(".card-list")).toBeNull();
  });

  it.each([
    ["Operator", true],
    ["Administrator", true],
    ["Viewer", false],
  ])("offers Novi klijent to the right roles: %s %s", async (role, offered) => {
    start("/klijenti", { role });

    await screen.findByRole("table");
    expect(screen.queryAllByRole("button", { name: "Novi klijent" })).toHaveLength(offered ? 1 : 0);
  });

  it.each([
    ["Operator", true],
    ["Administrator", true],
    ["Viewer", false],
  ])("shows the actions column with Izmeni on every row to the right roles: %s %s", async (role, offered) => {
    start("/klijenti", { role });

    const table = await screen.findByRole("table");
    expect(within(table).queryAllByRole("columnheader", { name: "Radnje" })).toHaveLength(offered ? 1 : 0);
    expect(within(table).getAllByRole("columnheader")).toHaveLength(offered ? 5 : 4);
    expect(within(table).queryAllByRole("button").map((button) => [button.textContent, button.getAttribute("aria-label")])).toEqual(
      offered
        ? [
            ["Izmeni", "Izmeni podatke klijenta Metalac"],
            ["Izmeni", "Izmeni podatke klijenta Šabac Trans"],
          ]
        : [],
    );
  });

  it.each([
    ["Operator", 2],
    ["Viewer", 0],
  ])("shows Izmeni on the cards to the right roles: %s %s", async (role, count) => {
    setScreen("narrow");
    start("/klijenti", { role });

    await screen.findByRole("heading", { name: "Metalac", level: 2 });
    expect(screen.queryAllByRole("button", { name: /^Izmeni podatke klijenta / })).toHaveLength(count);
    expect(document.querySelectorAll(".record-card__actions")).toHaveLength(count);
  });

  it("moves between pages", async () => {
    start("/klijenti", {
      clients: (config) => {
        const page = Number(config.params.page);
        return { status: 200, data: list([{ ...metalac, id: page, name: `Klijent ${page}` }], { page, totalCount: 26, totalPages: 2 }) };
      },
    });

    expect(await screen.findByRole("cell", { name: "Klijent 1" })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Sledeća" }));

    expect(await screen.findByRole("cell", { name: "Klijent 2" })).toBeInTheDocument();
    expect(screen.getByText("Strana 2 od 2")).toBeInTheDocument();
  });

  it("shows the empty text without a table", async () => {
    start("/klijenti", { clients: () => ({ status: 200, data: list([]) }) });

    expect(await screen.findByText("Nema klijenata za prikaz.")).toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("shows the list failure text on a server error", async () => {
    start("/klijenti", { clients: () => ({ status: 500 }) });

    await waitFor(() => expect(screen.getByRole("alert")).toHaveTextContent("Lista klijenata trenutno nije dostupna."));
    expect(screen.queryByText("Učitavanje klijenata...")).not.toBeInTheDocument();
  });
});
