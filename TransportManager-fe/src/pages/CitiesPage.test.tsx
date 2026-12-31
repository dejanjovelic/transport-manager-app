import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { City, CityList } from "../api/cities";
import { renderApp } from "../test/renderApp";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const roles = ["Administrator", "Operator", "Viewer"];

const serbia = { id: 40, name: "Srbija", code: "RS" };
const czechia = { id: 9, name: "Češka", code: "CZ" };
const bor: City = { id: 1, name: "Bor", postalCode: "19210", country: serbia, isActive: true, version: 1 };
const prague: City = { id: 2, name: "Prag", postalCode: "110 00", country: czechia, isActive: true, version: 4 };

function list(items: City[], overrides: Partial<CityList> = {}): CityList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: items.length === 0 ? 0 : 1, ...overrides };
}

function start(route: string, options: { anonymous?: boolean; role?: string; cities?: (config: InternalAxiosRequestConfig) => Reply } = {}) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, options.anonymous
      ? { status: 401 }
      : { status: 200, data: { ...testUser, role: options.role ?? "Viewer", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  const cities = options.cities ?? (() => ({ status: 200, data: list([bor, prague]) }));
  server.on("get /cities", (config) => reply(config, cities(config)));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

describe("city list page", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(roles)("opens from Gradovi under Šifarnici in the side menu for a %s", async (role) => {
    start("/", { role });

    const group = await screen.findByRole("list", { name: "Šifarnici" });
    const link = within(group).getByRole("link", { name: "Gradovi" });
    expect(link).toHaveAttribute("href", "/gradovi");
    await userEvent.click(link);

    expect(await screen.findByRole("heading", { name: "Gradovi", level: 1 })).toBeInTheDocument();
    expect(await screen.findByRole("cell", { name: "Bor" })).toBeInTheDocument();
    const entries = within(screen.getByRole("list", { name: "Šifarnici" })).getAllByRole("link");
    expect(entries.map((entry) => [entry.textContent, entry.getAttribute("aria-current")])).toEqual([
      ["Klijenti", null],
      ["Gradovi", "page"],
    ]);
  });

  it("sends an anonymous visitor to sign-in without reading cities", async () => {
    const { server } = start("/gradovi", { anonymous: true });

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(server.calls("get", "/cities")).toBe(0);
  });

  it("shows the name, postal code, country, and state in the order of the server, and requests the first page", async () => {
    const { server } = start("/gradovi");

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Naziv",
      "Poštanski broj",
      "Država",
      "Status",
    ]);
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows.map((row) => within(row).getAllByRole("cell").map((cell) => cell.textContent))).toEqual([
      ["Bor", "19210", "Srbija", "Aktivan"],
      ["Prag", "110 00", "Češka", "Aktivan"],
    ]);
    expect(screen.getByText(/^Prikazano/)).toHaveTextContent("Prikazano 2 od 2");
    expect(document.querySelector(".card-list")).toBeNull();
    const requests = server.adapter.mock.calls.filter(([config]) => config.url === "/cities");
    expect(requests.map(([config]) => config.params)).toEqual([{ page: 1 }]);
  });

  it("shows cards with the name as the heading and no table on a narrow screen", async () => {
    setScreen("narrow");
    start("/gradovi");

    const heading = await screen.findByRole("heading", { name: "Prag", level: 2 });
    const card = heading.closest<HTMLElement>(".record-card")!;
    expect(within(card).getByText("Aktivan")).toBeInTheDocument();
    expect(within(card).getAllByRole("term").map((term) => term.textContent)).toEqual(["Poštanski broj", "Država"]);
    expect(within(card).getAllByRole("definition").map((value) => value.textContent)).toEqual(["110 00", "Češka"]);
    expect(document.querySelectorAll(".record-card")).toHaveLength(2);
    expect(document.querySelector("table")).toBeNull();
  });

  it.each([
    ["Operator", true],
    ["Administrator", true],
    ["Viewer", false],
  ])("offers Novi grad to the right roles: %s %s", async (role, offered) => {
    start("/gradovi", { role });

    await screen.findByRole("table");
    expect(screen.queryAllByRole("button", { name: "Novi grad" })).toHaveLength(offered ? 1 : 0);
  });

  it("moves between pages", async () => {
    const { server } = start("/gradovi", {
      cities: (config) => ({
        status: 200,
        data: Number(config.params.page) === 1
          ? list([bor], { totalCount: 26, totalPages: 2 })
          : list([prague], { page: 2, totalCount: 26, totalPages: 2 }),
      }),
    });

    await screen.findByRole("cell", { name: "Bor" });
    await userEvent.click(screen.getByRole("button", { name: /sledeća/i }));

    expect(await screen.findByRole("cell", { name: "Prag" })).toBeInTheDocument();
    const requests = server.adapter.mock.calls.filter(([config]) => config.url === "/cities");
    expect(requests.map(([config]) => config.params.page)).toEqual([1, 2]);
  });

  it("shows the empty text without a table", async () => {
    start("/gradovi", { cities: () => ({ status: 200, data: list([]) }) });

    expect(await screen.findByText("Nema gradova za prikaz.")).toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("shows the list failure text on a server error", async () => {
    start("/gradovi", { cities: () => ({ status: 500 }) });

    await waitFor(() => expect(screen.getByRole("alert")).toHaveTextContent("Lista gradova trenutno nije dostupna."));
  });
});
