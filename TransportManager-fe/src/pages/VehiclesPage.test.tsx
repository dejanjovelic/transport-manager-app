import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { Vehicle, VehicleList } from "../api/vehicles";
import { filterBoxLine, filterBoxTitle, openFilterBox } from "../test/filterBox";
import { renderApp } from "../test/renderApp";
import { setScreen, type ScreenLayout } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const roles = ["Administrator", "Operator", "Viewer"];

function vehicle(overrides: Partial<Vehicle> & Pick<Vehicle, "id" | "plate">): Vehicle {
  return {
    make: "Marka",
    model: "Model",
    startingMileage: 1000,
    estimatedMileage: 1000,
    registrationExpiresOn: null,
    registrationExpiryWarning: "none",
    nextInspectionOn: null,
    nextInspectionWarning: "none",
    consumptionNorm: null,
    status: "AVAILABLE",
    currentDriver: null,
    isActive: true,
    deactivation: null,
    version: 1,
    ...overrides,
  };
}

function list(items: Vehicle[], overrides: Partial<VehicleList> = {}): VehicleList {
  return {
    items,
    page: 1,
    pageSize: 25,
    totalCount: items.length,
    totalPages: items.length === 0 ? 0 : 1,
    ...overrides,
  };
}

// One vehicle per status, with every display case: both badges, a date without a badge, absent
// dates, a decimal and a whole norm, and no norm; only the first has a driver.
const sample = [
  vehicle({
    id: 1,
    plate: "BG 253-KL",
    make: "Volvo",
    model: "FH16",
    startingMileage: 125000,
    estimatedMileage: 125000,
    registrationExpiresOn: "2026-12-20",
    registrationExpiryWarning: "expiringSoon",
    nextInspectionOn: "2026-11-02",
    nextInspectionWarning: "expired",
    consumptionNorm: 32.5,
    status: "AVAILABLE",
    currentDriver: { id: 7, firstName: "Marko", lastName: "Petrović" },
  }),
  vehicle({
    id: 2,
    plate: "NS 101-AB",
    make: "Iveco",
    model: "Daily",
    estimatedMileage: 0,
    registrationExpiresOn: "2027-05-01",
    consumptionNorm: 30,
    status: "IN_SERVICE",
  }),
  vehicle({ id: 3, plate: "ČA 123-AB", make: "MAN", model: "TGX", estimatedMileage: 9999999, status: "ON_TRIP" }),
];

function start(route: string, options: { role?: string; vehicles?: (config: InternalAxiosRequestConfig) => Reply } = {}) {
  const server = createSessionServer();
  const role = options.role ?? "Viewer";
  server.on("get /auth/session", (config) =>
    reply(config, {
      status: 200,
      data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime },
    }),
  );
  const vehicles = options.vehicles ?? (() => ({ status: 200, data: list([vehicle({ id: 1, plate: "BG 253-KL" })]) }));
  server.on("get /vehicles", (config) => reply(config, vehicles(config)));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

const inactiveExplanation = "Neaktivno vozilo se ne može menjati.";
const deactivationTooltip = "Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato 15.11.2026.";

// Deactivated at midday UTC, so the tooltip shows 15.11.2026. in every time zone a test machine may use.
const inactiveVehicle = vehicle({
  id: 1,
  plate: "BG 253-KL",
  isActive: false,
  deactivation: { reason: "Prodato 15.11.2026.", deactivatedAt: "2026-11-15T12:00:00Z", deactivatedByName: "Petar Jović" },
  version: 5,
});

/** A tap with a finger, as on a phone: pointer type `touch`, not the default mouse click. */
async function tap(target: Element) {
  await userEvent.pointer({ keys: "[TouchA]", target });
}

function rowTexts(): string[][] {
  return screen
    .getAllByRole("row")
    .slice(1)
    .map((row) => within(row).getAllByRole("cell").map((cell) => cell.textContent ?? ""));
}

describe("vehicle list page", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(roles)("shows the list to a normal %s session", async (role) => {
    const { server } = start("/vozila", { role });

    const heading = await screen.findByRole("heading", { name: "Vozila", level: 1 });
    expect(heading.parentElement).toHaveClass("page-head");
    expect(await screen.findByRole("cell", { name: "BG 253-KL" })).toBeInTheDocument();
    expect(server.calls("get", "/vehicles")).toBe(1);
  });

  it.each(roles)("opens the vehicle list from the side menu for a %s, with the entry highlighted", async (role) => {
    start("/", { role });

    const link = await screen.findByRole("link", { name: "Vozila" });
    expect(link).toHaveAttribute("href", "/vozila");
    await userEvent.click(link);
    expect(await screen.findByRole("heading", { name: "Vozila", level: 1 })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Vozila" })).toHaveAttribute("aria-current", "page");
  });

  it("hides the row-actions column from a Viewer, so the list has no empty column", async () => {
    start("/vozila", { role: "Viewer" });

    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("columnheader")).toHaveLength(8);
    expect(within(table).queryByRole("columnheader", { name: "Radnje" })).not.toBeInTheDocument();
    expect(within(within(table).getAllByRole("row")[1]).getAllByRole("cell")).toHaveLength(8);
    expect(within(table).queryByRole("button")).not.toBeInTheDocument();
  });

  it.each(["Operator", "Administrator"])("shows the row-actions column with Izmeni and Još to an %s", async (role) => {
    start("/vozila", { role });

    const table = await screen.findByRole("table");
    const headers = within(table).getAllByRole("columnheader").map((header) => header.textContent);
    expect(headers).toHaveLength(9);
    expect(headers[8]).toBe("Radnje");
    const cells = within(within(table).getAllByRole("row")[1]).getAllByRole("cell");
    expect(cells).toHaveLength(9);
    expect(within(cells[8]).getAllByRole("button").map((button) => button.textContent)).toEqual(["Izmeni", "Još"]);
    // The visible label is short; the accessible name is the full action with the plate.
    const edit = within(cells[8]).getAllByRole("button")[0];
    expect(edit).toHaveAccessibleName(`Izmeni podatke vozila ${cells[0].textContent}`);
    expect(edit.querySelector("svg.lucide-pencil")).toHaveAttribute("aria-hidden", "true");

    // The Još menu holds Promeni status, then Dodeli vozača, both allowed, and for an
    // administrator Deaktiviraj as the last item; an operator never sees it.
    await userEvent.click(within(cells[8]).getByRole("button", { name: "Još" }));
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items.map((item) => item.textContent)).toEqual(
      role === "Administrator" ? ["Promeni status", "Dodeli vozača", "Deaktiviraj"] : ["Promeni status", "Dodeli vozača"],
    );
    expect(items[0]).not.toHaveAttribute("aria-disabled");
    expect(items[0].querySelector("svg.lucide-arrow-right-left")).toHaveAttribute("aria-hidden", "true");
    expect(items[1]).not.toHaveAttribute("aria-disabled");
    expect(items[1].querySelector("svg.lucide-user-round-cog")).toHaveAttribute("aria-hidden", "true");
  });

  it("shows the columns with the status pills, the estimate label, the norm, the deadlines with their badges, and the state", async () => {
    start("/vozila", { vehicles: () => ({ status: 200, data: list(sample) }) });

    await screen.findByRole("cell", { name: "BG 253-KL" });
    expect(screen.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Registarska oznaka",
      "Marka i model",
      "Status",
      "Vozač",
      "Kilometraža",
      "Normativ potrošnje",
      "Rokovi",
      "Stanje",
    ]);
    expect(rowTexts()).toEqual([
      [
        "BG 253-KL",
        "Volvo FH16",
        "Slobodno",
        "Petrović Marko",
        "125.000 km procena",
        "32,5 l/100 km",
        "Reg. 20.12.2026. Uskoro ističe Teh. 02.11.2026. Isteklo",
        "Aktivno",
      ],
      ["NS 101-AB", "Iveco Daily", "Na servisu", "Bez vozača", "0 km procena", "30 l/100 km", "Reg. 01.05.2027. Teh. nije uneto", "Aktivno"],
      ["ČA 123-AB", "MAN TGX", "Na turi", "Bez vozača", "9.999.999 km procena", "nije uneto", "Reg. nije uneto Teh. nije uneto", "Aktivno"],
    ]);
    expect(screen.getByText("Uskoro ističe")).toHaveClass("expiry-badge", "expiry-badge--soon");
    expect(screen.getByText("Isteklo")).toHaveClass("expiry-badge", "expiry-badge--expired");
    expect(screen.queryByRole("columnheader", { name: "Radnje" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Novo vozilo" })).not.toBeInTheDocument();
  });

  it("styles the values: coloured status pills, make over model, right-aligned numbers with muted units, and muted empty values", async () => {
    start("/vozila", { vehicles: () => ({ status: 200, data: list([...sample, vehicle({ id: 4, plate: "SU 1-AA", status: "LEGACY" })]) }) });

    await screen.findByRole("cell", { name: "BG 253-KL" });
    expect(within(screen.getByRole("table")).getByText("Slobodno")).toHaveClass("status-pill", "status-pill--green");
    expect(within(screen.getByRole("table")).getByText("Na servisu")).toHaveClass("status-pill", "status-pill--grey");
    expect(within(screen.getByRole("table")).getByText("Na turi")).toHaveClass("status-pill", "status-pill--blue");
    for (const pill of document.querySelectorAll("td .status-pill")) {
      if (pill.textContent !== "Aktivno") {
        expect(pill).not.toHaveClass("status-pill--active", "status-pill--inactive");
      }
    }

    for (const plate of ["BG 253-KL", "NS 101-AB", "ČA 123-AB", "SU 1-AA"]) {
      expect(screen.getByRole("cell", { name: plate })).toHaveClass("vehicle-plate");
    }
    expect(screen.getByText("Volvo")).toHaveClass("vehicle-name__make");
    expect(screen.getByText("FH16")).toHaveClass("vehicle-name__model");

    for (const name of ["Kilometraža", "Normativ potrošnje"]) {
      expect(screen.getByRole("columnheader", { name })).toHaveClass("data-table__number");
    }
    // Only these two headings may wrap onto two lines (docs/DESIGN.md, "Vehicle table headings and values").
    expect(
      screen.getAllByRole("columnheader").filter((header) => header.classList.contains("data-table__wrapping-heading")).map((header) => header.textContent),
    ).toEqual(["Registarska oznaka", "Normativ potrošnje"]);
    const firstRow = screen.getAllByRole("row")[1];
    const cells = within(firstRow).getAllByRole("cell");
    expect(cells[3].textContent).toBe("Petrović Marko");
    expect(cells[4]).toHaveClass("data-table__number");
    expect(cells[5]).toHaveClass("data-table__number");
    expect(within(cells[4]).getByText("125.000")).toHaveClass("quantity__number");
    expect(within(cells[4]).getByText("km")).toHaveClass("quantity__unit");
    expect(within(cells[4]).getByText("procena")).toHaveClass("quantity__note");
    expect(within(cells[5]).getByText("32,5")).toHaveClass("quantity__number");
    expect(within(cells[5]).getByText("l/100 km")).toHaveClass("quantity__unit");
    expect(within(cells[6]).getByText("Reg.")).toHaveClass("expiry-date__prefix");
    expect(within(cells[6]).getByText("Teh.")).toHaveClass("expiry-date__prefix");

    // The second vehicle's driver and inspection, the third's driver, norm, and dates, and the
    // fourth's driver, norm, dates, and unknown status, each as its muted italic text.
    const empties = Array.from(document.querySelectorAll(".empty-value")).map((empty) => empty.textContent);
    expect(empties).toEqual([
      "Bez vozača", "nije uneto",
      "Bez vozača", "nije uneto", "nije uneto", "nije uneto",
      "Nepoznat status", "Bez vozača", "nije uneto", "nije uneto", "nije uneto",
    ]);
    const fourth = within(screen.getAllByRole("row")[4]).getAllByRole("cell");
    expect(fourth[2]).toHaveAccessibleName("Nepoznat status");
    // The status cell keeps `Nepoznat status` on one line, like the pill it replaces.
    expect(fourth[2]).toHaveClass("vehicle-status");
    expect(fourth[3]).toHaveAccessibleName("Bez vozača");
    expect(fourth[5]).toHaveAccessibleName("nije uneto");
    expect(fourth[6]).toHaveAccessibleName("Reg. nije uneto Teh. nije uneto");
    expect(screen.queryByText("—")).not.toBeInTheDocument();
  });

  it("shows the pager line with the shown and total counts", async () => {
    start("/vozila", { vehicles: () => ({ status: 200, data: list(sample.slice(0, 2), { totalCount: 27, totalPages: 2 }) }) });

    await screen.findByRole("table");
    expect(document.querySelector(".pager__summary")).toHaveTextContent("Prikazano 2 od 27");
    expect(screen.getByText("Strana 1 od 2")).toBeInTheDocument();
  });

  it("asks for the next page with the page navigation", async () => {
    const pages: number[] = [];
    start("/vozila", {
      vehicles: (config) => {
        const page = Number(config.params.page);
        pages.push(page);
        return { status: 200, data: list([vehicle({ id: page, plate: `BG ${page}-AA` })], { page, totalCount: 26, totalPages: 2 }) };
      },
    });

    await screen.findByRole("cell", { name: "BG 1-AA" });
    await userEvent.click(screen.getByRole("button", { name: "Sledeća" }));
    expect(await screen.findByRole("cell", { name: "BG 2-AA" })).toBeInTheDocument();
    expect(pages).toEqual([1, 2]);
  });

  it("shows the empty-list text in place of the table", async () => {
    start("/vozila", { vehicles: () => ({ status: 200, data: list([]) }) });

    expect(await screen.findByText("Nema vozila za prikaz.")).toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(document.querySelector(".pager__summary")).toHaveTextContent("Prikazano 0 od 0");
  });

  it("says the list is unavailable when the server fails", async () => {
    start("/vozila", { vehicles: () => ({ status: 500, data: {} }) });

    expect(await screen.findByRole("alert")).toHaveTextContent("Lista vozila trenutno nije dostupna.");
  });

  describe("on a narrow screen", () => {
    beforeEach(() => {
      setScreen("narrow");
    });

    it("shows one card per vehicle with the plate as heading, the Aktivno pill, and the styled values, without a table or actions", async () => {
      start("/vozila", { vehicles: () => ({ status: 200, data: list(sample) }) });

      await screen.findByRole("heading", { name: "BG 253-KL" });
      expect(screen.queryByRole("table")).not.toBeInTheDocument();
      const cards = Array.from(document.querySelectorAll<HTMLElement>(".card-list > .record-card"));
      expect(cards.map((card) => within(card).getByRole("heading").textContent)).toEqual(["BG 253-KL", "NS 101-AB", "ČA 123-AB"]);

      const middle = cards[0].querySelector<HTMLElement>(".record-card__middle");
      expect(middle).not.toBeNull();
      expect(middle!.firstElementChild).toHaveTextContent("Volvo FH16");
      expect(within(middle!).getByText("Volvo")).toHaveClass("vehicle-name__make");
      expect(within(middle!).getByText("FH16")).toHaveClass("vehicle-name__model");
      const facts = Array.from(middle!.querySelectorAll("dl > div")).map((fact) => [
        fact.querySelector("dt")?.textContent,
        fact.querySelector("dd")?.textContent,
      ]);
      expect(facts).toEqual([
        ["Status", "Slobodno"],
        ["Vozač", "Petrović Marko"],
        ["Kilometraža", "125.000 km (procena)"],
        ["Normativ potrošnje", "32,5 l/100 km"],
        ["Registracija ističe", "20.12.2026. Uskoro ističe"],
        ["Tehnički pregled", "02.11.2026. Isteklo"],
      ]);
      expect(within(cards[0]).getByText("Slobodno")).toHaveClass("status-pill--green");
      expect(within(cards[0]).getByText("km")).toHaveClass("quantity__unit");
      expect(within(cards[0]).getByText("(procena)")).toHaveClass("quantity__unit");
      expect(cards[0].querySelector(".quantity__note")).toBeNull();
      expect(within(cards[1]).getByText("Na servisu")).toHaveClass("status-pill--grey");
      expect(within(cards[2]).getByText("Na turi")).toHaveClass("status-pill--blue");
      expect(Array.from(cards[2].querySelectorAll("dl > div")).map((fact) => [
        fact.querySelector("dt")?.textContent,
        fact.querySelector("dd")?.textContent,
      ])).toEqual([
        ["Status", "Na turi"],
        ["Vozač", "Bez vozača"],
        ["Kilometraža", "9.999.999 km (procena)"],
        ["Normativ potrošnje", "nije uneto"],
        ["Registracija ističe", "nije uneto"],
        ["Tehnički pregled", "nije uneto"],
      ]);
      const thirdCardEmpties = cards[2].querySelectorAll(".empty-value");
      expect(Array.from(thirdCardEmpties).map((empty) => empty.textContent)).toEqual(["Bez vozača", "nije uneto", "nije uneto", "nije uneto"]);
      expect(within(cards[1]).getByText("Bez vozača")).toHaveClass("empty-value");
      expect(screen.queryByText("—")).not.toBeInTheDocument();
      for (const card of cards) {
        // The state pill sits in the card's top area, at the right of the heading.
        const trailing = card.querySelector<HTMLElement>(".record-card__top > .record-card__trailing");
        expect(trailing).not.toBeNull();
        expect(within(trailing!).getByText("Aktivno")).toHaveClass("status-pill", "status-pill--active");
        expect(card).not.toHaveClass("vehicle-card--inactive");
        expect(within(card).queryByRole("button")).not.toBeInTheDocument();
        expect(card.querySelector(".record-card__actions")).toBeNull();
      }
    });

    it("shows Nepoznat status as muted italic text on the card of a vehicle whose status the frontend does not know", async () => {
      start("/vozila", { vehicles: () => ({ status: 200, data: list([vehicle({ id: 4, plate: "SU 1-AA", status: "LEGACY" })]) }) });

      await screen.findByRole("heading", { name: "SU 1-AA" });
      const status = within(document.querySelector<HTMLElement>(".record-card")!).getByText("Status").closest("div")!.querySelector("dd")!;
      expect(status).toHaveTextContent(/^Nepoznat status$/);
      expect(within(status).getByText("Nepoznat status")).toHaveClass("empty-value");
    });

    it.each(["Operator", "Administrator"])("shows Izmeni and Još at the bottom of each card to an %s", async (role) => {
      start("/vozila", { role, vehicles: () => ({ status: 200, data: list(sample) }) });

      await screen.findByRole("heading", { name: "BG 253-KL" });
      const cards = Array.from(document.querySelectorAll<HTMLElement>(".card-list > .record-card"));
      expect(cards).toHaveLength(3);
      for (const card of cards) {
        const actions = card.querySelector<HTMLElement>(".record-card__actions");
        expect(actions).not.toBeNull();
        expect(within(actions!).getAllByRole("button").map((button) => button.textContent)).toEqual(["Izmeni", "Još"]);
        const plate = within(card).getByRole("heading").textContent;
        expect(within(actions!).getAllByRole("button")[0]).toHaveAccessibleName(`Izmeni podatke vozila ${plate}`);
      }

      await userEvent.click(within(cards[1]).getByRole("button", { name: "Još" }));
      expect(within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem").map((item) => item.textContent)).toEqual(
        role === "Administrator" ? ["Promeni status", "Dodeli vozača", "Deaktiviraj"] : ["Promeni status", "Dodeli vozača"],
      );
    });

    it("shows an inactive vehicle's card muted, with Neaktivno and its tooltip at the top and the blocked actions", async () => {
      start("/vozila", { role: "Administrator", vehicles: () => ({ status: 200, data: list([inactiveVehicle]) }) });

      await screen.findByRole("heading", { name: "BG 253-KL" });
      const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(card).toHaveClass("vehicle-card--inactive");
      const state = within(card.querySelector<HTMLElement>(".record-card__trailing")!).getByRole("button", { name: "Neaktivno" });
      expect(state).toHaveAccessibleDescription(deactivationTooltip);
      await tap(state);
      expect(screen.getByRole("tooltip")).toHaveTextContent(deactivationTooltip);

      const edit = within(card).getByRole("button", { name: "Izmeni podatke vozila BG 253-KL" });
      expect(edit).toHaveAttribute("aria-disabled", "true");
      await userEvent.click(within(card).getByRole("button", { name: "Još" }));
      const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
      // The administrator's status action on an inactive card is Ponovo aktiviraj, enabled.
      expect(items.map((item) => item.textContent?.split(inactiveExplanation)[0])).toEqual([
        "Promeni status",
        "Dodeli vozača",
        "Ponovo aktiviraj",
      ]);
      expect(items.map((item) => item.getAttribute("aria-disabled"))).toEqual(["true", "true", null]);
    });
  });

  describe("an inactive vehicle", () => {
    it.each(roles)("shows Neaktivno with the deactivation tooltip on keyboard focus to a %s", async (role) => {
      start("/vozila", { role, vehicles: () => ({ status: 200, data: list([inactiveVehicle]) }) });

      const state = await screen.findByRole("button", { name: "Neaktivno" });
      expect(state).toHaveClass("status-pill", "status-pill--inactive");
      expect(state).toHaveAccessibleDescription(deactivationTooltip);
      // The label's own bubble: an operator's and an administrator's row also has the blocked Izmeni bubble.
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

    it("opens the tooltip on a tap and closes it on a second tap", async () => {
      start("/vozila", { vehicles: () => ({ status: 200, data: list([inactiveVehicle]) }) });
      const state = await screen.findByRole("button", { name: "Neaktivno" });

      await tap(state);
      expect(screen.getByRole("tooltip")).toHaveTextContent(deactivationTooltip);
      await tap(state);
      expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();
    });

    it("mutes the row and shows Izmeni blocked with its reason in a tap-opened bubble, opening nothing", async () => {
      start("/vozila", { role: "Operator", vehicles: () => ({ status: 200, data: list([inactiveVehicle]) }) });

      const edit = await screen.findByRole("button", { name: "Izmeni podatke vozila BG 253-KL" });
      expect(edit.closest("tr")).toHaveClass("vehicle-row--inactive");
      expect(edit).toHaveAttribute("aria-disabled", "true");
      expect(edit).not.toBeDisabled();
      expect(edit).toHaveAccessibleDescription(inactiveExplanation);

      await tap(edit);
      expect(screen.getByRole("tooltip")).toHaveTextContent(inactiveExplanation);
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      await userEvent.click(edit);
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    // The administrator's status action is Ponovo aktiviraj instead of Deaktiviraj; an operator has none.
    it.each(["Operator", "Administrator"])(
      "shows Promeni status and Dodeli vozača greyed out with the visible reason, and no Deaktiviraj, to an %s",
      async (role) => {
        start("/vozila", { role, vehicles: () => ({ status: 200, data: list([inactiveVehicle]) }) });

        await userEvent.click(await screen.findByRole("button", { name: "Još" }));
        const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
        expect(screen.queryByRole("menuitem", { name: /Deaktiviraj/ })).not.toBeInTheDocument();
        if (role === "Administrator") {
          expect(items).toHaveLength(3);
          expect(items[2]).toHaveTextContent(/^Ponovo aktiviraj$/);
          expect(items[2]).not.toHaveAttribute("aria-disabled");
        } else {
          expect(items).toHaveLength(2);
          expect(screen.queryByRole("menuitem", { name: /Ponovo aktiviraj/ })).not.toBeInTheDocument();
        }
        for (const [index, label] of ["Promeni status", "Dodeli vozača"].entries()) {
          expect(items[index]).toHaveAttribute("aria-disabled", "true");
          expect(items[index]).toHaveTextContent(`${label}${inactiveExplanation}`);
          expect(items[index]).toHaveAccessibleDescription(inactiveExplanation);
        }
        await userEvent.click(items[0]);
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      },
    );

    it("shows a Viewer the tooltip label but no action buttons", async () => {
      start("/vozila", { role: "Viewer", vehicles: () => ({ status: 200, data: list([inactiveVehicle]) }) });

      await screen.findByRole("button", { name: "Neaktivno" });
      expect(screen.queryAllByRole("button", { name: /Izmeni|Još/ })).toHaveLength(0);
    });
  });
});

function statusButton(label: "Aktivna" | "Neaktivna" | "Sva") {
  return within(screen.getByRole("group", { name: "Status" })).getByRole("button", { name: label });
}

/** Exactly the layout of `layout` is in the DOM: the table on a wide screen, the cards on a narrow one. */
function expectOnlyLayout(layout: ScreenLayout) {
  const tables = document.querySelectorAll("table");
  const cardLists = document.querySelectorAll(".card-list");
  expect([tables.length, cardLists.length]).toEqual(layout === "wide" ? [1, 0] : [0, 1]);
}

describe("vehicle list filters", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  /** Every read is recorded, and each answer names its request: `BG 1-AA` for the first, and so on. */
  function startRecording(options: { role?: string } = {}) {
    const requests: Record<string, unknown>[] = [];
    const started = start("/vozila", {
      ...options,
      vehicles: (config) => {
        const params = { ...(config.params as Record<string, unknown>) };
        requests.push(params);
        return {
          status: 200,
          data: list([vehicle({ id: requests.length, plate: `BG ${requests.length}-AA` })], {
            page: Number(params.page),
            totalCount: 26,
            totalPages: 2,
          }),
        };
      },
    });
    return { ...started, requests };
  }

  it("offers every control with its visible label and plain option texts, and first requests the default view", async () => {
    const { requests } = startRecording();

    expect(await screen.findByRole("cell", { name: "BG 1-AA" })).toBeInTheDocument();
    const labels = Array.from(document.querySelectorAll(".filter-bar .filter-bar__label")).map((label) => label.textContent);
    expect(labels).toEqual(["Status", "Operativni status", "Sortiranje", "Pretraga"]);
    const status = screen.getByRole("group", { name: "Status" });
    expect(within(status).getAllByRole("button").map((button) => button.textContent)).toEqual(["Aktivna", "Neaktivna", "Sva"]);
    expect(statusButton("Aktivna")).toHaveAttribute("aria-pressed", "true");
    expect(statusButton("Neaktivna")).toHaveAttribute("aria-pressed", "false");
    expect(statusButton("Sva")).toHaveAttribute("aria-pressed", "false");
    const optionLabels = (label: string) =>
      within(screen.getByLabelText(label)).getAllByRole("option").map((option) => option.textContent);
    expect(optionLabels("Operativni status")).toEqual(["Svi statusi", "Slobodno", "Na servisu", "Na turi"]);
    expect(screen.getByLabelText("Operativni status")).toHaveValue("");
    expect(optionLabels("Sortiranje")).toEqual(["Registarska oznaka", "Marka i model", "Kilometraža", "Najbliži rok"]);
    expect(screen.getByLabelText("Sortiranje")).toHaveValue("plate");
    // The checkbox's own label is its visible text, to the right of the box.
    const warningsOnly = screen.getByRole("checkbox", { name: "Samo sa upozorenjem" });
    expect(warningsOnly).not.toBeChecked();
    const checkboxLabel = warningsOnly.closest("label")!;
    expect(checkboxLabel).toHaveClass("filter-bar__checkbox-label");
    expect(checkboxLabel.firstChild).toBe(warningsOnly);
    expect(checkboxLabel).toHaveTextContent(/^Samo sa upozorenjem$/);
    const search = screen.getByLabelText("Pretraga");
    expect(search).toHaveValue("");
    expect(search).toHaveAttribute("placeholder", "Oznaka, marka, model ili vozač");
    expect(search).toHaveAttribute("enterkeyhint", "search");
    const searchArea = screen.getByRole("search");
    expect(within(searchArea).getByRole("button", { name: "Pretraži" })).toHaveAttribute("type", "submit");
    expect(searchArea.querySelector(".search-field__icon")).toHaveAttribute("aria-hidden", "true");
    expect(requests).toEqual([{ page: 1, status: "active", sort: "plate" }]);
  });

  it.each(["wide", "narrow"] as const)(
    "requests the list with each changed control and returns to the first page (%s screen)",
    async (layout) => {
      setScreen(layout);
      const { requests } = startRecording({ role: "Operator" });
      const user = userEvent.setup();
      const last = () => requests.at(-1);
      const nextPage = async () => {
        await user.click(await screen.findByRole("button", { name: "Sledeća" }));
        await waitFor(() => expect(last()).toMatchObject({ page: 2 }));
      };

      expect(await screen.findByText("BG 1-AA")).toBeInTheDocument();
      if (layout === "narrow") {
        await openFilterBox(user);
      }
      await nextPage();

      await user.click(statusButton("Sva"));
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "plate" }));

      await nextPage();
      await user.selectOptions(screen.getByLabelText("Operativni status"), "Na servisu");
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", operationalStatus: "IN_SERVICE", sort: "plate" }));

      await nextPage();
      await user.click(screen.getByRole("checkbox", { name: "Samo sa upozorenjem" }));
      await waitFor(() =>
        expect(last()).toEqual({ page: 1, status: "all", operationalStatus: "IN_SERVICE", warningsOnly: true, sort: "plate" }),
      );
      expect(screen.getByRole("checkbox", { name: "Samo sa upozorenjem" })).toBeChecked();

      await nextPage();
      await user.selectOptions(screen.getByLabelText("Sortiranje"), "Najbliži rok");
      await waitFor(() =>
        expect(last()).toEqual({
          page: 1,
          status: "all",
          operationalStatus: "IN_SERVICE",
          warningsOnly: true,
          sort: "nearestExpiration",
        }),
      );

      // Typing alone sends nothing; the search applies on Pretraži, trimmed, from page 1.
      await nextPage();
      const countBeforeTyping = requests.length;
      await user.type(screen.getByLabelText("Pretraga"), "  petrović  ");
      expect(requests).toHaveLength(countBeforeTyping);
      await user.click(screen.getByRole("button", { name: "Pretraži" }));
      await waitFor(() =>
        expect(last()).toEqual({
          page: 1,
          status: "all",
          operationalStatus: "IN_SERVICE",
          warningsOnly: true,
          sort: "nearestExpiration",
          search: "petrović",
        }),
      );

      // Back to every status, without the warning filter, and an emptied search applied with
      // Enter: none of these parameters is sent.
      await user.selectOptions(screen.getByLabelText("Operativni status"), "Svi statusi");
      await user.click(screen.getByRole("checkbox", { name: "Samo sa upozorenjem" }));
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "nearestExpiration", search: "petrović" }));
      await nextPage();
      await user.clear(screen.getByLabelText("Pretraga"));
      await user.type(screen.getByLabelText("Pretraga"), "{Enter}");
      await waitFor(() => expect(last()).toEqual({ page: 1, status: "all", sort: "nearestExpiration" }));
      expect(await screen.findByText(`BG ${requests.length}-AA`)).toBeInTheDocument();
      expectOnlyLayout(layout);
    },
  );

  it.each([
    ["Operativni status", "Na turi", { operationalStatus: "ON_TRIP" }],
    ["Sortiranje", "Marka i model", { sort: "makeModel" }],
    ["Sortiranje", "Kilometraža", { sort: "estimatedMileage" }],
  ] as const)("applies typed but unsubmitted search text, trimmed, when %s changes to %s", async (label, option, change) => {
    const { requests } = startRecording();
    const user = userEvent.setup();

    expect(await screen.findByText("BG 1-AA")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Pretraga"), " šar ");
    expect(requests).toHaveLength(1);

    await user.selectOptions(screen.getByLabelText(label), option);

    await waitFor(() => expect(requests.at(-1)).toEqual({ page: 1, status: "active", sort: "plate", ...change, search: "šar" }));
    expect(screen.getByLabelText("Pretraga")).toHaveValue(" šar ");
  });

  it("applies typed but unsubmitted search text when the warning checkbox changes", async () => {
    const { requests } = startRecording();
    const user = userEvent.setup();

    expect(await screen.findByText("BG 1-AA")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Pretraga"), "253");
    await user.click(screen.getByText("Samo sa upozorenjem"));

    await waitFor(() =>
      expect(requests.at(-1)).toEqual({ page: 1, status: "active", warningsOnly: true, sort: "plate", search: "253" }),
    );
  });

  it("applies a newly selected status at once with the current search text and page 1", async () => {
    const { requests } = startRecording();
    const user = userEvent.setup();
    const last = () => requests.at(-1);

    expect(await screen.findByText("BG 1-AA")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Sledeća" }));
    await waitFor(() => expect(last()).toEqual({ page: 2, status: "active", sort: "plate" }));
    await user.type(screen.getByLabelText("Pretraga"), " bg ");

    await user.click(statusButton("Neaktivna"));

    await waitFor(() => expect(last()).toEqual({ page: 1, status: "inactive", sort: "plate", search: "bg" }));
    expect(statusButton("Neaktivna")).toHaveAttribute("aria-pressed", "true");
    expect(statusButton("Aktivna")).toHaveAttribute("aria-pressed", "false");
  });

  it("sends no request when the already selected status button is clicked", async () => {
    const { requests } = startRecording();
    const user = userEvent.setup();

    expect(await screen.findByText("BG 1-AA")).toBeInTheDocument();
    // On page 2 with typed text, applying the selected value again would read page 1 with the
    // text, so a wrong request could not hide behind the cache.
    await user.click(screen.getByRole("button", { name: "Sledeća" }));
    expect(await screen.findByText("BG 2-AA")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Pretraga"), "bg");

    await user.click(statusButton("Aktivna"));

    // The next real change is the next request, so a request from the click above would show
    // up between the two.
    await user.click(statusButton("Sva"));
    await waitFor(() => expect(requests).toHaveLength(3));
    expect(requests).toEqual([
      { page: 1, status: "active", sort: "plate" },
      { page: 2, status: "active", sort: "plate" },
      { page: 1, status: "all", sort: "plate", search: "bg" },
    ]);
  });

  it("never shows the previous list under a newly selected status whose read fails, and keeps the list area's height while it waits", async () => {
    // jsdom has no layout, so the list area reports a fixed measured height.
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockImplementation(function (this: HTMLElement) {
      return this.classList.contains("list-panel__body") ? 320 : 0;
    });
    const { server } = start("/vozila", { vehicles: () => ({ status: 200, data: list([vehicle({ id: 1, plate: "BG 253-KL" })]) }) });
    expect(await screen.findByText("BG 253-KL")).toBeInTheDocument();
    const listBody = document.querySelector<HTMLElement>(".list-panel .list-panel__body")!;
    let release!: () => void;
    const held = new Promise<void>((resolve) => {
      release = resolve;
    });
    server.on("get /vehicles", async (config) => {
      await held;
      return reply(config, { status: 500 });
    });

    await userEvent.click(statusButton("Neaktivna"));

    // The new value shows at once, and the previous list is gone while the read waits.
    expect(statusButton("Neaktivna")).toHaveAttribute("aria-pressed", "true");
    expect(listBody).toHaveTextContent(/^Učitavanje vozila\.\.\.$/);
    expect(listBody.style.minHeight).toBe("320px");
    expect(screen.queryByText("BG 253-KL")).not.toBeInTheDocument();

    release();

    expect(await screen.findByRole("alert")).toHaveTextContent("Lista vozila trenutno nije dostupna.");
    expect(statusButton("Neaktivna")).toHaveAttribute("aria-pressed", "true");
    expect(screen.queryByText("BG 253-KL")).not.toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(listBody.style.minHeight).toBe("");
  });

  it("shows an inactive vehicle found through Neaktivna with its Neaktivno tooltip", async () => {
    const requests: Record<string, unknown>[] = [];
    start("/vozila", {
      vehicles: (config) => {
        const params = { ...(config.params as Record<string, unknown>) };
        requests.push(params);
        return { status: 200, data: list(params.status === "inactive" ? [inactiveVehicle] : []) };
      },
    });
    expect(await screen.findByText("Nema vozila za prikaz.")).toBeInTheDocument();

    await userEvent.click(statusButton("Neaktivna"));

    const state = await screen.findByRole("button", { name: "Neaktivno" });
    expect(state).toHaveAccessibleDescription(deactivationTooltip);
    await tap(state);
    expect(screen.getByRole("tooltip")).toHaveTextContent(deactivationTooltip);
    expect(requests.at(-1)).toEqual({ page: 1, status: "inactive", sort: "plate" });
  });
});

describe("vehicle list filter box on a narrow screen", () => {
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
    start("/vozila", {
      vehicles: (config) => {
        requests.push({ ...(config.params as Record<string, unknown>) });
        return { status: 200, data: list([vehicle({ id: 1, plate: "BG 1-AA" })]) };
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

    expectBox("Filteri", "Aktivna");
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    expect(filterBoxLine()).toBeVisible();
    expect(screen.queryByRole("search")).not.toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "Status" })).not.toBeInTheDocument();
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Pretraga")).not.toBeVisible();
    expect(screen.queryByRole("checkbox")).not.toBeInTheDocument();
  });

  it("shows the changed filters in the title and the line, stays open, and ignores the sort", async () => {
    const { requests, user } = await startRecording();
    await openFilterBox(user);

    await user.click(statusButton("Sva"));
    expectBox("Filteri (1)", "Sva");
    await user.click(screen.getByRole("checkbox", { name: "Samo sa upozorenjem" }));
    expectBox("Filteri (2)", "Sva · Samo sa upozorenjem");
    await user.selectOptions(screen.getByLabelText("Operativni status"), "Na servisu");
    expectBox("Filteri (3)", "Sva · Na servisu · Samo sa upozorenjem");
    await user.selectOptions(screen.getByLabelText("Operativni status"), "Svi statusi");
    expectBox("Filteri (2)", "Sva · Samo sa upozorenjem");

    const before = [filterBoxTitle().textContent!, filterBoxLine().textContent!] as const;
    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Marka i model");
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ sort: "makeModel" }));
    expectBox(...before);
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("search")).toBeVisible();
  });

  it("shows only an applied search, trimmed, whichever way it is applied", async () => {
    const { requests, user } = await startRecording();
    await openFilterBox(user);
    const search = screen.getByLabelText("Pretraga");

    await user.type(search, " petr ");
    expectBox("Filteri", "Aktivna");
    await user.click(screen.getByRole("button", { name: "Pretraži" }));
    expectBox("Filteri (1)", "Aktivna · „petr“");
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "true");

    // Until the emptied search is applied, the list is still limited by the old one.
    await user.clear(search);
    expectBox("Filteri (1)", "Aktivna · „petr“");
    await user.type(search, "{Enter}");
    expectBox("Filteri", "Aktivna");

    await user.type(search, "ana{Enter}");
    expectBox("Filteri (1)", "Aktivna · „ana“");

    await user.clear(search);
    await user.type(search, "iva");
    await user.selectOptions(screen.getByLabelText("Sortiranje"), "Marka i model");
    expectBox("Filteri (1)", "Aktivna · „iva“");

    await user.clear(search);
    await user.type(search, "eva");
    await user.selectOptions(screen.getByLabelText("Operativni status"), "Na servisu");
    expectBox("Filteri (2)", "Aktivna · Na servisu · „eva“");
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ search: "eva" }));
  });

  it("sends no request and keeps the filters and the typed text when it closes or the width crosses the breakpoint", async () => {
    const { requests, user } = await startRecording();
    await openFilterBox(user);
    await user.selectOptions(screen.getByLabelText("Operativni status"), "Na servisu");
    await waitFor(() => expect(requests).toHaveLength(2));
    await user.type(screen.getByLabelText("Pretraga"), "petr");
    const expectKept = () => {
      expect(screen.getByLabelText("Operativni status")).toHaveDisplayValue("Na servisu");
      expect(screen.getByLabelText("Pretraga")).toHaveValue("petr");
      expect(requests).toHaveLength(2);
    };

    await user.click(filterBoxTitle());
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    expectBox("Filteri (1)", "Aktivna · Na servisu");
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
