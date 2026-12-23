import { fireEvent, screen, waitFor, within } from "@testing-library/react";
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

/** A cell's text without the closed note bubble, whose text is in the DOM for screen readers. */
function visibleText(cell: HTMLElement): string {
  const copy = cell.cloneNode(true) as HTMLElement;
  copy.querySelectorAll(".reason-bubble").forEach((bubble) => bubble.remove());
  return copy.textContent ?? "";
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

  it("shows the last name before the first name, the phone number, the vehicle, and the state, with the note only in its bubble", async () => {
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
    expect(rows.map((row) => within(row).getAllByRole("cell").map(visibleText))).toEqual([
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
    // The note is not a column: it is only in the closed bubble of the note icon.
    expect(screen.getByText("Vozi noću.").closest(".reason-bubble")).not.toBeVisible();
  });

  it("hides the row-actions column from a Viewer, so the list has no empty column", async () => {
    start("/vozaci", { role: "Viewer" });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader")).toHaveLength(4);
    expect(within(table).queryByRole("columnheader", { name: "Radnje" })).not.toBeInTheDocument();
    expect(within(within(table).getAllByRole("row")[1]).getAllByRole("cell")).toHaveLength(4);
    expect(within(table).queryByRole("button")).not.toBeInTheDocument();
  });

  // The administrator also gets Još with the status action (vehicles-and-drivers Slice 13); an
  // operator has no item in it, so no Još button.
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
    expect(within(cells[4]).getAllByRole("button").map((button) => button.textContent)).toEqual(
      role === "Administrator" ? ["Izmeni", "Još"] : ["Izmeni"],
    );
    // The visible label is short; the accessible name is the full action with the driver's name.
    const edit = within(cells[4]).getByRole("button", { name: /^Izmeni/ });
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

    it("shows one card per driver with the name, the state pill, the phone, and the vehicle, without a table or actions for a Viewer", async () => {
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
      // The state pill is at the top right; an inactive driver's card is muted (vehicles-and-drivers Slice 13).
      expect(within(cards[0].querySelector<HTMLElement>(".record-card__trailing")!).getByText("Aktivan")).toHaveClass(
        "status-pill",
        "status-pill--active",
      );
      expect(within(cards[1].querySelector<HTMLElement>(".record-card__trailing")!).getByText("Neaktivan")).toHaveClass(
        "status-pill",
        "status-pill--inactive",
      );
      expect(cards[0]).not.toHaveClass("driver-card--inactive");
      expect(cards[1]).toHaveClass("driver-card--inactive");
      for (const card of cards) {
        expect(within(card).queryByRole("button", { name: /Izmeni|Još/ })).not.toBeInTheDocument();
        expect(card.querySelector(".record-card__actions")).toBeNull();
      }
      // The note is only in the closed bubble of the note icon.
      expect(screen.getByText("Vozi noću.").closest(".reason-bubble")).not.toBeVisible();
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

  describe("the driver note", () => {
    const note = "Vozi noću.";
    const withNotes = () => ({
      status: 200,
      data: list([
        driver({ id: 1, firstName: "Marko", lastName: "Petrović", note }),
        driver({ id: 2, firstName: "Ana", lastName: "Babić" }),
        driver({ id: 3, firstName: "Jovan", lastName: "Bojić", note: "" }),
        driver({ id: 4, firstName: "Mila", lastName: "Ilić", note: "Samo kombi." }),
      ]),
    });

    async function tap(target: Element) {
      await userEvent.pointer({ keys: "[TouchA]", target });
    }

    async function tabTo(element: HTMLElement) {
      await userEvent.tab();
      while (document.activeElement !== element) {
        await userEvent.tab();
      }
    }

    function bubbleOf(button: HTMLElement): HTMLElement {
      return document.getElementById(button.getAttribute("aria-describedby")!)!;
    }

    /**
     * Gives the note's scrolling box a layout, which jsdom does not compute: a 20 px line, the
     * visible `clientHeight`, the full `scrollHeight`, and a `scrollTop` that keeps its value.
     */
    function layOut(button: HTMLElement, sizes: { clientHeight: number; scrollHeight: number }) {
      const text = bubbleOf(button).querySelector<HTMLElement>(".reason-bubble__scroll")!;
      text.style.lineHeight = "20px";
      let top = 0;
      Object.defineProperty(text, "clientHeight", { configurable: true, value: sizes.clientHeight });
      Object.defineProperty(text, "scrollHeight", { configurable: true, value: sizes.scrollHeight });
      Object.defineProperty(text, "scrollTop", {
        configurable: true,
        get: () => top,
        set: (value: number) => (top = value),
      });
      return text;
    }

    const scrollKeys = ["ArrowDown", "ArrowUp", "PageDown", "PageUp", "Home", "End"];

    it.each(roles)("shows a %s the note icon after the name only for a driver with a note, opening the note on keyboard focus", async (role) => {
      start("/vozaci", { role, drivers: withNotes });

      const table = await screen.findByRole("table");
      const buttons = within(table).getAllByRole("button", { name: /^Napomena:/ });
      expect(buttons.map((button) => button.getAttribute("aria-label"))).toEqual(["Napomena: Petrović Marko", "Napomena: Ilić Mila"]);
      // In the name cell, after the name; no column is added.
      const rows = within(table).getAllByRole("row").slice(1);
      expect(within(rows[0]).getAllByRole("cell")[0]).toContainElement(buttons[0]);
      expect(visibleText(within(rows[0]).getAllByRole("cell")[0])).toBe("Petrović Marko");
      expect(within(rows[1]).queryByRole("button", { name: /^Napomena:/ })).not.toBeInTheDocument();
      expect(within(rows[2]).queryByRole("button", { name: /^Napomena:/ })).not.toBeInTheDocument();
      expect(within(table).queryByRole("columnheader", { name: "Napomena" })).not.toBeInTheDocument();

      const button = buttons[0];
      expect(button).toHaveAccessibleDescription(note);
      const bubble = bubbleOf(button);
      expect(bubble).toHaveAttribute("role", "tooltip");
      expect(bubble).not.toBeVisible();
      await tabTo(button);
      expect(bubble).toBeVisible();
      expect(bubble).toHaveTextContent(note);
      await userEvent.keyboard("{Escape}");
      expect(bubble).not.toBeVisible();
      expect(button).toHaveFocus();
    });

    it("opens the note on mouse hover and closes it when the mouse leaves", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });

      await userEvent.hover(button);
      expect(bubbleOf(button)).toBeVisible();
      await userEvent.unhover(button);
      await waitFor(() => expect(bubbleOf(button)).not.toBeVisible());
    });

    it("opens the note on a tap and closes it on a second tap and on a press elsewhere", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });

      await tap(button);
      expect(screen.getByRole("tooltip")).toHaveTextContent(note);
      await tap(button);
      expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();

      await tap(button);
      expect(screen.getByRole("tooltip")).toHaveTextContent(note);
      await tap(screen.getByRole("heading", { name: "Vozači" }));
      expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();
    });

    it("closes the note when focus leaves the icon", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });

      await tabTo(button);
      expect(bubbleOf(button)).toBeVisible();
      await userEvent.tab();
      expect(button).not.toHaveFocus();
      expect(bubbleOf(button)).not.toBeVisible();
    });

    it("keeps only one note bubble open at a time", async () => {
      start("/vozaci", { drivers: withNotes });
      const first = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });
      const second = screen.getByRole("button", { name: "Napomena: Ilić Mila" });

      await tap(first);
      expect(bubbleOf(first)).toBeVisible();
      await tap(second);
      expect(bubbleOf(first)).not.toBeVisible();
      expect(bubbleOf(second)).toBeVisible();
      expect(screen.getAllByRole("tooltip")).toHaveLength(1);
    });

    it("keeps the note's line breaks in a scrolling box that Tab skips", async () => {
      const multiLine = "Prva linija\nDruga linija\n\nČetvrta linija";
      start("/vozaci", {
        drivers: () => ({ status: 200, data: list([driver({ id: 1, firstName: "Marko", lastName: "Petrović", note: multiLine })]) }),
      });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });

      const text = bubbleOf(button).querySelector(".reason-bubble__scroll")!;
      expect(text.textContent).toBe(multiLine);
      expect(text).toHaveAttribute("tabindex", "-1");
    });

    it("scrolls an open note that overflows with the keys, keeping focus on the icon", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });
      const text = layOut(button, { clientHeight: 100, scrollHeight: 500 });

      await tabTo(button);
      expect(bubbleOf(button)).toBeVisible();
      const press = (key: string) => fireEvent.keyDown(button, { key });
      // One line is 20 px, one page is the visible 100 px less one line.
      const steps: [string, number][] = [
        ["ArrowDown", 20],
        ["ArrowDown", 40],
        ["ArrowUp", 20],
        ["PageDown", 100],
        ["PageUp", 20],
        ["End", 400],
        ["ArrowDown", 400],
        ["PageUp", 320],
        ["Home", 0],
        ["ArrowUp", 0],
      ];
      for (const [key, top] of steps) {
        // `false`: the key's default action, such as scrolling the page, is prevented.
        expect(press(key)).toBe(false);
        expect(text.scrollTop).toBe(top);
        expect(button).toHaveFocus();
        expect(bubbleOf(button)).toBeVisible();
      }
    });

    it("opens a scrolled note at its start again, however it is reopened", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });
      const text = layOut(button, { clientHeight: 100, scrollHeight: 500 });

      // Opened by focus, scrolled to the end, closed by Escape, and reopened by a tap.
      await tabTo(button);
      fireEvent.keyDown(button, { key: "End" });
      expect(text.scrollTop).toBe(400);
      await userEvent.keyboard("{Escape}");
      expect(bubbleOf(button)).not.toBeVisible();
      await tap(button);
      expect(bubbleOf(button)).toBeVisible();
      expect(text.scrollTop).toBe(0);

      // Scrolled partway (as by the wheel or a finger), closed by a tap elsewhere, and reopened by hover.
      text.scrollTop = 200;
      await tap(screen.getByRole("heading", { name: "Vozači" }));
      expect(bubbleOf(button)).not.toBeVisible();
      await userEvent.hover(button);
      expect(bubbleOf(button)).toBeVisible();
      expect(text.scrollTop).toBe(0);

      // Scrolled again, closed by focus leaving, and reopened by keyboard focus.
      await userEvent.unhover(button);
      await waitFor(() => expect(bubbleOf(button)).not.toBeVisible());
      await tabTo(button);
      text.scrollTop = 300;
      await userEvent.tab();
      expect(bubbleOf(button)).not.toBeVisible();
      await userEvent.tab({ shift: true });
      expect(button).toHaveFocus();
      expect(bubbleOf(button)).toBeVisible();
      expect(text.scrollTop).toBe(0);
    });

    it("does not take the keys while the note is closed, also when its text would overflow", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });
      const text = layOut(button, { clientHeight: 100, scrollHeight: 500 });

      await tabTo(button);
      await userEvent.keyboard("{Escape}");
      expect(bubbleOf(button)).not.toBeVisible();
      for (const key of scrollKeys) {
        expect(fireEvent.keyDown(button, { key })).toBe(true);
      }
      expect(text.scrollTop).toBe(0);
    });

    it("does not take the keys while the open note's text fits", async () => {
      start("/vozaci", { drivers: withNotes });
      const button = await screen.findByRole("button", { name: "Napomena: Petrović Marko" });
      const text = layOut(button, { clientHeight: 100, scrollHeight: 100 });

      await tabTo(button);
      expect(bubbleOf(button)).toBeVisible();
      for (const key of scrollKeys) {
        expect(fireEvent.keyDown(button, { key })).toBe(true);
      }
      expect(text.scrollTop).toBe(0);
    });

    describe("on a narrow screen", () => {
      beforeEach(() => {
        setScreen("narrow");
      });

      it.each(roles)("shows a %s the note icon right after the card heading, outside it, opening the note on a tap", async (role) => {
        start("/vozaci", { role, drivers: withNotes });

        const heading = await screen.findByRole("heading", { name: "Petrović Marko" });
        const cards = Array.from(document.querySelectorAll<HTMLElement>(".card-list > .record-card"));
        const button = within(cards[0]).getByRole("button", { name: "Napomena: Petrović Marko" });
        expect(heading).not.toContainElement(button);
        expect(heading.nextElementSibling).toContainElement(button);
        expect(within(cards[1]).queryByRole("button", { name: /^Napomena:/ })).not.toBeInTheDocument();
        expect(within(cards[2]).queryByRole("button", { name: /^Napomena:/ })).not.toBeInTheDocument();
        expect(button).toHaveAccessibleDescription(note);

        await tap(button);
        expect(screen.getByRole("tooltip")).toHaveTextContent(note);
        // The open note does not become part of the heading's text.
        expect(heading).toHaveAccessibleName("Petrović Marko");
        expect(heading.textContent).toBe("Petrović Marko");
        await tap(button);
        expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();
      });
    });
  });

  describe("the status action and an inactive driver", () => {
    const deactivationTooltip = "Deaktivirao: Petar Jović, 15.11.2026. Razlog: Otišao iz firme.";
    const inactiveExplanation = "Neaktivan vozač se ne može menjati.";
    // Midday UTC, so the date is 15.11.2026. in every time zone a test machine may use.
    const inactiveDriver = driver({
      id: 2,
      firstName: "Jovan",
      lastName: "Bojić",
      isActive: false,
      deactivation: { reason: "Otišao iz firme.", deactivatedAt: "2026-11-15T12:00:00Z", deactivatedByName: "Petar Jović" },
      version: 3,
    });
    const onlyInactive = () => ({ status: 200, data: list([inactiveDriver]) });

    /** A tap with a finger, as on a phone: pointer type `touch`, not the default mouse click. */
    async function tap(target: Element) {
      await userEvent.pointer({ keys: "[TouchA]", target });
    }

    it("gives an administrator's active row the Još menu with only Deaktiviraj, which opens the reason dialog", async () => {
      start("/vozaci", { role: "Administrator" });

      await userEvent.click(await screen.findByRole("button", { name: "Još" }));
      const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
      expect(items.map((item) => item.textContent)).toEqual(["Deaktiviraj"]);
      expect(items[0]).not.toHaveAttribute("aria-disabled");
      expect(items[0].querySelector("svg.lucide-user-minus")).toHaveAttribute("aria-hidden", "true");
      await userEvent.click(items[0]);
      expect(screen.getByRole("dialog", { name: "Deaktivacija vozača" })).toBeInTheDocument();
    });

    it.each(["Operator", "Viewer"])("gives a %s no Još button and no Deaktiviraj", async (role) => {
      start("/vozaci", { role });

      await screen.findByRole("cell", { name: "Petrović Marko" });
      expect(screen.queryByRole("button", { name: "Još" })).not.toBeInTheDocument();
      expect(screen.queryByText("Deaktiviraj")).not.toBeInTheDocument();
    });

    it.each(roles)("shows Neaktivan with the deactivation tooltip on keyboard focus to a %s", async (role) => {
      start("/vozaci", { role, drivers: onlyInactive });

      const state = await screen.findByRole("button", { name: "Neaktivan" });
      expect(state).toHaveClass("status-pill", "status-pill--inactive");
      expect(state).toHaveAccessibleDescription(deactivationTooltip);
      const tooltip = document.getElementById(state.getAttribute("aria-describedby")!);
      expect(tooltip).toHaveAttribute("role", "tooltip");
      expect(tooltip).not.toBeVisible();

      await userEvent.tab();
      while (document.activeElement !== state) {
        await userEvent.tab();
      }
      expect(tooltip).toBeVisible();
      expect(tooltip).toHaveTextContent(deactivationTooltip);
      await userEvent.keyboard("{Escape}");
      expect(tooltip).not.toBeVisible();
    });

    it("opens the Neaktivan tooltip on a tap and closes it on a second tap", async () => {
      start("/vozaci", { drivers: onlyInactive });
      const state = await screen.findByRole("button", { name: "Neaktivan" });

      await tap(state);
      expect(screen.getByRole("tooltip")).toHaveTextContent(deactivationTooltip);
      await tap(state);
      expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();
    });

    it.each(["Operator", "Administrator"])(
      "mutes the row and shows a %s Izmeni blocked with its reason in a tap-opened bubble, without Još",
      async (role) => {
        start("/vozaci", { role, drivers: onlyInactive });

        const edit = await screen.findByRole("button", { name: "Izmeni podatke vozača Bojić Jovan" });
        expect(edit.closest("tr")).toHaveClass("users-table__row--inactive");
        expect(edit).toHaveAttribute("aria-disabled", "true");
        expect(edit).not.toBeDisabled();
        expect(edit).toHaveAccessibleDescription(inactiveExplanation);
        // Deaktiviraj is not shown on an inactive driver, and nothing else is in the menu yet.
        expect(screen.queryByRole("button", { name: "Još" })).not.toBeInTheDocument();

        await tap(edit);
        expect(screen.getByRole("tooltip")).toHaveTextContent(inactiveExplanation);
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
        await userEvent.click(edit);
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      },
    );

    it("shows a Viewer the tooltip label but no action buttons", async () => {
      start("/vozaci", { role: "Viewer", drivers: onlyInactive });

      await screen.findByRole("button", { name: "Neaktivan" });
      expect(screen.queryAllByRole("button", { name: /Izmeni|Još/ })).toHaveLength(0);
    });

    describe("on a narrow screen", () => {
      beforeEach(() => {
        setScreen("narrow");
      });

      it("gives an administrator's active card Izmeni and the Još menu with Deaktiviraj", async () => {
        start("/vozaci", { role: "Administrator" });

        await screen.findByRole("heading", { name: "Petrović Marko" });
        const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
        expect(within(card.querySelector<HTMLElement>(".record-card__trailing")!).getByText("Aktivan")).toHaveClass(
          "status-pill--active",
        );
        expect(within(card).getAllByRole("button", { name: /Izmeni|Još/ }).map((button) => button.textContent)).toEqual([
          "Izmeni",
          "Još",
        ]);
        await userEvent.click(within(card).getByRole("button", { name: "Još" }));
        await userEvent.click(screen.getByRole("menuitem", { name: "Deaktiviraj" }));
        expect(screen.getByRole("dialog", { name: "Deaktivacija vozača" })).toBeInTheDocument();
      });

      it("gives an operator's card only Izmeni", async () => {
        start("/vozaci", { role: "Operator" });

        await screen.findByRole("heading", { name: "Petrović Marko" });
        const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
        expect(within(card).getAllByRole("button", { name: /Izmeni|Još/ }).map((button) => button.textContent)).toEqual([
          "Izmeni",
        ]);
      });

      it("shows an inactive driver's card muted, with Neaktivan and its tooltip at the top and the blocked Izmeni", async () => {
        start("/vozaci", { role: "Administrator", drivers: onlyInactive });

        await screen.findByRole("heading", { name: "Bojić Jovan" });
        const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
        expect(card).toHaveClass("driver-card--inactive");
        const state = within(card.querySelector<HTMLElement>(".record-card__trailing")!).getByRole("button", { name: "Neaktivan" });
        expect(state).toHaveAccessibleDescription(deactivationTooltip);
        await tap(state);
        expect(screen.getByRole("tooltip")).toHaveTextContent(deactivationTooltip);

        const edit = within(card).getByRole("button", { name: "Izmeni podatke vozača Bojić Jovan" });
        expect(edit).toHaveAttribute("aria-disabled", "true");
        await tap(edit);
        expect(screen.getByRole("tooltip")).toHaveTextContent(inactiveExplanation);
        expect(within(card).queryByRole("button", { name: "Još" })).not.toBeInTheDocument();
      });
    });
  });
});
