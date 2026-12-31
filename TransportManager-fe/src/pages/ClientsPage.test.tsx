import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Client, ClientList } from "../api/clients";
import { filterBoxLine, filterBoxTitle, openFilterBox } from "../test/filterBox";
import { renderApp } from "../test/renderApp";
import { setScreen, type ScreenLayout } from "../test/screenWidth";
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
    expect(within(screen.getByRole("list", { name: "Šifarnici" })).getByRole("link", { name: "Klijenti" })).toHaveAttribute("aria-current", "page");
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
    expect(requests.map(([config]) => config.params)).toEqual([{ page: 1, status: "active", sort: "name" }]);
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

  it.each(["wide", "narrow"] as const)("mutes only an inactive client (%s screen)", async (layout) => {
    setScreen(layout);
    start("/klijenti", { clients: () => ({ status: 200, data: list([metalac, { ...sabacTrans, isActive: false }]) }) });

    const record = async (name: string) => (await screen.findByText(name)).closest<HTMLElement>("tr, .record-card")!;
    const className = layout === "wide" ? "users-table__row--inactive" : "client-card--inactive";
    expect(within(await record("Metalac")).getByText("Aktivan")).toHaveClass("status-pill--active");
    expect(await record("Metalac")).not.toHaveClass(className);
    expect(within(await record("Šabac Trans")).getByText("Neaktivan")).toHaveClass("status-pill--inactive");
    expect(await record("Šabac Trans")).toHaveClass(className);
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
  ])("shows the actions column with Izmeni on every row, and Deaktiviraj only to an administrator: %s %s", async (role, offered) => {
    start("/klijenti", { role });

    const table = await screen.findByRole("table");
    expect(within(table).queryAllByRole("columnheader", { name: "Radnje" })).toHaveLength(offered ? 1 : 0);
    expect(within(table).getAllByRole("columnheader")).toHaveLength(offered ? 5 : 4);
    expect(within(table).queryAllByRole("button").map((button) => [button.textContent, button.getAttribute("aria-label")])).toEqual(
      offered
        ? ["Metalac", "Šabac Trans"].flatMap((name) => [
            ["Izmeni", `Izmeni podatke klijenta ${name}`],
            ...(role === "Administrator" ? [["Deaktiviraj", null]] : []),
          ])
        : [],
    );
  });

  it.each(
    (["wide", "narrow"] as const).flatMap((layout) => [
      [layout, "Administrator", ["Izmeni", "Ponovo aktiviraj"]] as const,
      [layout, "Operator", ["Izmeni"]] as const,
      [layout, "Viewer", []] as const,
    ]),
  )("on a %s screen gives an inactive client the actions of a %s: %j, with Izmeni blocked and explained", async (layout, role, labels) => {
    setScreen(layout);
    const { server } = start("/klijenti", {
      role,
      clients: () => ({ status: 200, data: list([metalac, { ...sabacTrans, isActive: false }]) }),
    });
    const record = (await screen.findByText("Šabac Trans")).closest<HTMLElement>("tr, .record-card")!;

    const buttons = within(record).queryAllByRole("button");
    expect(buttons.map((button) => button.textContent)).toEqual(labels);
    if (role === "Viewer") {
      return;
    }
    const edit = buttons[0];
    expect(edit).toHaveAttribute("aria-disabled", "true");
    expect(edit).toHaveAccessibleDescription("Neaktivan klijent se ne može menjati.");
    await userEvent.click(edit);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(server.calls("get", "/clients/2")).toBe(0);
    // The active client's edit is not blocked.
    const activeEdit = screen.getByRole("button", { name: "Izmeni podatke klijenta Metalac" });
    expect(activeEdit).not.toHaveAttribute("aria-disabled");
    await userEvent.click(activeEdit);
    expect(screen.getByRole("dialog", { name: "Izmena podataka klijenta Metalac" })).toBeInTheDocument();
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

describe("client list filters", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    // Ends any printing a failed print test left open, while the page is still mounted.
    act(() => {
      window.dispatchEvent(new Event("afterprint"));
    });
    api.defaults.adapter = originalAdapter;
  });

  /**
   * Starts the list and waits for its first answer. Every read is recorded, and each answer names
   * its request: `Klijent 1` for the first, and so on.
   */
  async function startRecording(layout: ScreenLayout = "wide") {
    setScreen(layout);
    const requests: Record<string, unknown>[] = [];
    const { server } = start("/klijenti", {
      clients: (config) => {
        const params = { ...(config.params as Record<string, unknown>) };
        requests.push(params);
        return {
          status: 200,
          data: list([{ ...metalac, id: requests.length, name: `Klijent ${requests.length}` }], {
            page: Number(params.page),
            totalCount: 26,
            totalPages: 2,
          }),
        };
      },
    });
    expect(await screen.findByText("Klijent 1")).toBeInTheDocument();
    return { server, requests, user: userEvent.setup() };
  }

  function statusButton(name: string) {
    return within(screen.getByRole("group", { name: "Status" })).getByRole("button", { name });
  }

  function expectBox(title: string, line: string) {
    expect(filterBoxTitle().textContent).toBe(title);
    expect(filterBoxLine().textContent).toBe(line);
  }

  it("offers every control with its visible label and plain option texts", async () => {
    const { requests } = await startRecording();

    const labels = Array.from(document.querySelectorAll(".filter-bar .filter-bar__label")).map((label) => label.textContent);
    expect(labels).toEqual(["Status", "Sortiranje", "Pretraga"]);
    const status = screen.getByRole("group", { name: "Status" });
    expect(within(status).getAllByRole("button").map((button) => [button.textContent, button.getAttribute("aria-pressed")])).toEqual([
      ["Aktivni", "true"],
      ["Neaktivni", "false"],
      ["Svi", "false"],
    ]);
    const sort = screen.getByLabelText("Sortiranje");
    expect(within(sort).getAllByRole("option").map((option) => option.textContent)).toEqual(["Naziv", "Grad"]);
    expect(sort).toHaveValue("name");
    expect(screen.getByLabelText("Pretraga")).toHaveValue("");
    expect(screen.getByLabelText("Pretraga")).toHaveAttribute("placeholder", "Naziv, grad ili PIB");
    expect(requests).toEqual([{ page: 1, status: "active", sort: "name" }]);
  });

  it.each(["wide", "narrow"] as const)(
    "requests the list with each changed control and returns to the first page (%s screen)",
    async (layout) => {
      const { requests, user } = await startRecording(layout);
      const last = () => requests.at(-1);
      const nextPage = async () => {
        await user.click(await screen.findByRole("button", { name: "Sledeća" }));
        await waitFor(() => expect(last()).toMatchObject({ page: 2 }));
      };
      if (layout === "narrow") {
        await openFilterBox(user);
      }

      await nextPage();
      await user.click(statusButton("Svi"));
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "name" }));
      expect(statusButton("Svi")).toHaveAttribute("aria-pressed", "true");

      await nextPage();
      await user.selectOptions(screen.getByLabelText("Sortiranje"), "Grad");
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "city" }));

      // Typing alone sends nothing; the search applies on Pretraži, trimmed, from page 1.
      await nextPage();
      const countBeforeTyping = requests.length;
      await user.type(screen.getByLabelText("Pretraga"), "  100-123  ");
      expect(requests).toHaveLength(countBeforeTyping);
      await user.click(screen.getByRole("button", { name: "Pretraži" }));
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "city", search: "100-123" }));

      // Enter applies the search too; an emptied search is not sent.
      await nextPage();
      await user.clear(screen.getByLabelText("Pretraga"));
      await user.type(screen.getByLabelText("Pretraga"), "bor{Enter}");
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "city", search: "bor" }));
      await user.clear(screen.getByLabelText("Pretraga"));
      await user.click(statusButton("Neaktivni"));
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "inactive", sort: "city" }));
      expect(await screen.findByText(`Klijent ${requests.length}`)).toBeInTheDocument();
    },
  );

  it.each([
    ["the status", () => userEvent.click(statusButton("Neaktivni")), { status: "inactive" }],
    ["the sort", () => userEvent.selectOptions(screen.getByLabelText("Sortiranje"), "Grad"), { sort: "city" }],
  ] as const)("applies typed but unsubmitted search text, trimmed, with a change of %s", async (_control, change, changed) => {
    const { requests, user } = await startRecording();
    await user.type(screen.getByLabelText("Pretraga"), " šab ");
    expect(requests).toHaveLength(1);

    await change();

    await waitFor(() => expect(requests).toHaveLength(2));
    expect(requests[1]).toEqual({ page: 1, status: "active", sort: "name", ...changed, search: "šab" });
    expect(screen.getByLabelText("Pretraga")).toHaveValue(" šab ");
  });

  it("sends no request when the already selected status button is clicked", async () => {
    const { requests, user } = await startRecording();
    await user.type(screen.getByLabelText("Pretraga"), "bor");

    await user.click(statusButton("Aktivni"));
    // The next real change is the next request, so a request from the click above would show between.
    await user.click(statusButton("Svi"));

    await waitFor(() => expect(requests.at(-1)).toMatchObject({ status: "all" }));
    expect(requests).toEqual([
      { page: 1, status: "active", sort: "name" },
      { page: 1, status: "all", sort: "name", search: "bor" },
    ]);
  });

  it("never shows the previous list under a newly selected status whose read fails", async () => {
    const { server } = await startRecording();
    server.on("get /clients", (config) => reply(config, { status: 500 }));

    await userEvent.click(statusButton("Neaktivni"));

    expect(await screen.findByRole("alert")).toHaveTextContent("Lista klijenata trenutno nije dostupna.");
    expect(statusButton("Neaktivni")).toHaveAttribute("aria-pressed", "true");
    expect(screen.queryByText("Klijent 1")).not.toBeInTheDocument();
  });

  it("starts with a closed filter box on a narrow screen and shows only applied filters in it, never the sort", async () => {
    const { user } = await startRecording("narrow");

    expectBox("Filteri", "Aktivni");
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("search")).not.toBeInTheDocument();

    await openFilterBox(user);
    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Grad");
    expectBox("Filteri", "Aktivni");
    await user.type(screen.getByLabelText("Pretraga"), " petr ");
    expectBox("Filteri", "Aktivni");
    await user.click(screen.getByRole("button", { name: "Pretraži" }));
    expectBox("Filteri (1)", "Aktivni · „petr“");
    await user.click(statusButton("Neaktivni"));
    expectBox("Filteri (2)", "Neaktivni · „petr“");

    await user.click(filterBoxTitle());
    expect(screen.queryByRole("search")).not.toBeInTheDocument();
    expectBox("Filteri (2)", "Neaktivni · „petr“");
  });

  it("has no filter box on a wide screen or in print, where the filters are always visible", async () => {
    await startRecording("wide");
    expect(document.querySelector(".filter-box")).toBeNull();
    expect(screen.getByRole("search")).toBeVisible();

    setScreen("narrow");
    expect(filterBoxTitle()).toBeVisible();
    window.dispatchEvent(new Event("beforeprint"));
    expect(document.querySelector(".filter-box")).toBeNull();
    expect(screen.getByRole("search")).toBeVisible();
  });
});
