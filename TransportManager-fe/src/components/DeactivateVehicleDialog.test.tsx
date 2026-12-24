import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Vehicle, VehicleList } from "../api/vehicles";
import { renderApp } from "../test/renderApp";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const reasonMessage = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
const alreadyInactiveMessage = "Vozilo je već neaktivno.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.";
const genericFailureMessage = "Vozilo nije deaktivirano. Pokušajte ponovo.";
const inactiveExplanation = "Neaktivno vozilo se ne može menjati.";

const dialogTitle = "Deaktivacija vozila";

const row: Vehicle = {
  id: 1,
  plate: "BG 253-KL",
  make: "Volvo",
  model: "FH16",
  startingMileage: 125000,
  estimatedMileage: 125000,
  registrationExpiresOn: null,
  registrationExpiryWarning: "none",
  nextInspectionOn: null,
  nextInspectionWarning: "none",
  consumptionNorm: null,
  status: "IN_SERVICE",
  currentDriver: { id: 7, firstName: "Marko", lastName: "Petrović" },
  isActive: true,
  deactivation: null,
  version: 4,
};

// The reply of a successful deactivation: inactive, without a driver, with a new version. The
// instant is midday UTC, so it is 15.11.2026. in every time zone a test machine may use.
const deactivated: Vehicle = {
  ...row,
  currentDriver: null,
  isActive: false,
  deactivation: { reason: "Prodato 15.11.2026.", deactivatedAt: "2026-11-15T12:00:00Z", deactivatedByName: "Petar Jović" },
  version: 5,
};

function list(items: Vehicle[]): VehicleList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

/** Answers each deactivation with the next reply in order (the last one repeats). */
async function start(saveReplies: (Reply | Promise<Reply>)[], options: { vehicle?: Vehicle } = {}) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Administrator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([options.vehicle ?? row]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("post /vehicles/1/deactivate", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozila");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByText("BG 253-KL", undefined, { timeout: 10_000 });
  // A driver list page as the driver page would have cached it, to see whether a write marks it stale.
  rendered.queryClient.setQueryData(["drivers", "list", { page: 1 }], {
    items: [],
    page: 1,
    pageSize: 25,
    totalCount: 0,
    totalPages: 0,
  });
  return { server, bodies, ...rendered };
}

function driverListsStale(queryClient: ReturnType<typeof renderApp>["queryClient"]) {
  const lists = queryClient.getQueryCache().findAll({ queryKey: ["drivers", "list"] });
  expect(lists.length).toBeGreaterThan(0);
  return lists.every((query) => query.state.isInvalidated);
}

async function openDialog(container: HTMLElement = document.body) {
  await userEvent.click(within(container).getByRole("button", { name: "Još" }));
  await userEvent.click(screen.getByRole("menuitem", { name: "Deaktiviraj" }));
  return screen.getByRole("dialog", { name: dialogTitle });
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Deaktiviraj" })).toBeEnabled());
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("deactivate vehicle dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as a centred dialog from the last Još item, with the question, the driver hint, and focus on the reason", async () => {
    await start([{ status: 200, data: deactivated }]);

    await userEvent.click(screen.getByRole("button", { name: "Još" }));
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items.map((item) => item.textContent)).toEqual(["Promeni status", "Dodeli vozača", "Deaktiviraj"]);
    expect(items[2]).not.toHaveAttribute("aria-disabled");
    expect(items[2].querySelector("svg.lucide-circle-minus")).toHaveAttribute("aria-hidden", "true");
    await userEvent.click(items[2]);
    const dialog = screen.getByRole("dialog", { name: dialogTitle });

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon svg.lucide-circle-minus")).not.toBeNull();
    expect(within(dialog).getByText(/^Da li želite/)).toHaveTextContent(
      "Da li želite da deaktivirate vozilo BG 253-KL (Volvo FH16)?",
    );
    expect(within(dialog).getByText(/Vozilo ostaje sačuvano/)).toHaveTextContent(
      "Vozač Petrović Marko biće uklonjen sa vozila. Vozilo ostaje sačuvano i prikazuje se među neaktivnim vozilima.",
    );
    const reason = within(dialog).getByLabelText("Razlog deaktivacije");
    expect(reason.tagName).toBe("INPUT");
    expect(reason).toHaveValue("");
    expect(reason).toHaveFocus();
    expect(within(dialog).getAllByRole("button").map((button) => button.textContent)).toHaveLength(2);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Deaktiviraj" })).toHaveClass("danger");
  });

  it("leaves out the driver sentence for a vehicle without a driver", async () => {
    await start([{ status: 200, data: deactivated }], { vehicle: { ...row, currentDriver: null } });

    const dialog = await openDialog();

    expect(within(dialog).getByText(/Vozilo ostaje sačuvano/)).toHaveTextContent(
      /^Vozilo ostaje sačuvano i prikazuje se među neaktivnim vozilima\.$/,
    );
  });

  it("closes on Otkaži with focus back on Još, and sends nothing", async () => {
    const { bodies } = await start([{ status: 200, data: deactivated }]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato");

    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Još" })).toHaveFocus();
    expect(bodies).toEqual([]);
  });

  it("cannot be closed or confirmed again while the request is in flight", async () => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    const { bodies } = await start([pending]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato");

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    const waiting = within(dialog).getByRole("button", { name: "Deaktivacija…" });
    expect(waiting).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expect(bodies).toHaveLength(1);
    expectNoPopUp();

    release({ status: 200, data: deactivated });

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je deaktivirano."]);
  });

  it("refuses a blank reason and one longer than 500 characters after normalizing, without sending", async () => {
    const { bodies } = await start([{ status: 200, data: deactivated }]);
    const dialog = await openDialog();
    const reason = within(dialog).getByLabelText("Razlog deaktivacije");

    await userEvent.type(reason, "   ");
    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
    expect(await within(dialog).findByText(reasonMessage)).toHaveClass("field-error");
    expect(reason).toHaveAttribute("aria-invalid", "true");

    await userEvent.clear(reason);
    await userEvent.click(reason);
    await userEvent.paste(`${"a".repeat(250)} ${"b".repeat(250)}`);
    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
    expect(within(dialog).getByText(reasonMessage)).toBeInTheDocument();
    expect(bodies).toEqual([]);
  });

  it("accepts exactly 500 characters after normalizing and sends the reason as typed", async () => {
    const { bodies } = await start([{ status: 200, data: deactivated }]);
    const dialog = await openDialog();
    const typed = `  ${"a".repeat(249)}   ${"b".repeat(250)}  `;
    await userEvent.click(within(dialog).getByLabelText("Razlog deaktivacije"));
    await userEvent.paste(typed);

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(bodies).toEqual([{ reason: typed }]));
  });

  it("sends the reason with the anti-forgery header, closes, shows the row inactive in place, marks the driver list stale, and shows the pop-up once", async () => {
    const { server, bodies, queryClient } = await start([{ status: 200, data: deactivated }]);
    const listReadsBefore = server.calls("get", "/vehicles");
    expect(driverListsStale(queryClient)).toBe(false);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato 15.11.2026.");

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ reason: "Prodato 15.11.2026." }]);
    const post = server.adapter.mock.calls.find(
      ([config]) => config.method === "post" && config.url === "/vehicles/1/deactivate",
    );
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je deaktivirano."]);
    expect(driverListsStale(queryClient)).toBe(true);
    expect(server.calls("get", "/vehicles")).toBe(listReadsBefore);

    // The row shows the reply at once: inactive, without a driver, with its tooltip.
    const cells = within(screen.getByRole("table")).getAllByRole("cell");
    expect(cells[3]).toHaveTextContent(/^Bez vozača$/);
    const state = within(cells[7]).getByRole("button", { name: "Neaktivno" });
    expect(state).toHaveAccessibleDescription("Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato 15.11.2026.");
    expect(cells[0].closest("tr")).toHaveClass("vehicle-row--inactive");

    // Izmeni stays, blocked; the two menu items are greyed out; Ponovo aktiviraj (vehicles-and-drivers
    // Slice 12) replaces Deaktiviraj as the last item.
    const edit = within(cells[8]).getByRole("button", { name: "Izmeni podatke vozila BG 253-KL" });
    expect(edit).toHaveAttribute("aria-disabled", "true");
    expect(edit).toHaveAccessibleDescription(inactiveExplanation);
    expect(screen.getByRole("button", { name: "Još" })).toHaveFocus();
    await userEvent.click(screen.getByRole("button", { name: "Još" }));
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items.map((item) => item.getAttribute("aria-disabled"))).toEqual(["true", "true", null]);
    expect(items[0]).toHaveTextContent(`Promeni status${inactiveExplanation}`);
    expect(items[1]).toHaveTextContent(`Dodeli vozača${inactiveExplanation}`);
    expect(items[2]).toHaveTextContent(/^Ponovo aktiviraj$/);
    expect(screen.queryByRole("menuitem", { name: /Deaktiviraj/ })).not.toBeInTheDocument();

    // The pop-up appeared only once.
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je deaktivirano."]);
  });

  it("shows VEHICLE_ALREADY_INACTIVE in the dialog and keeps it open with the reason", async () => {
    await start([rejection(400, "VEHICLE_ALREADY_INACTIVE", alreadyInactiveMessage)]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato");

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(alreadyInactiveMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(within(dialog).getByLabelText("Razlog deaktivacije")).toHaveValue("Prodato");
    expectNoPopUp();
  });

  it("treats a connectivity failure as an unknown outcome that marks both lists stale, then adds the remembered-outcome hint to VEHICLE_ALREADY_INACTIVE", async () => {
    const { server, queryClient } = await start([
      "network-error",
      rejection(400, "VEHICLE_ALREADY_INACTIVE", alreadyInactiveMessage),
    ]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato");

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    const vehicleLists = queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
    expect(vehicleLists.length).toBeGreaterThan(0);
    expect(vehicleLists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(driverListsStale(queryClient)).toBe(true);
    expect(server.calls("post", "/vehicles/1/deactivate")).toBe(1);

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(alreadyInactiveMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("post", "/vehicles/1/deactivate")).toBe(2);
    expectNoPopUp();
  });

  it("shows a reason field error from the server beside the field, and other failures as the general message", async () => {
    await start([
      { status: 400, data: { title: "Validation", status: 400, errors: { reason: [reasonMessage] } } },
      { status: 500, data: "" },
    ]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato");

    await confirm(dialog);
    expect(within(dialog).getByText(reasonMessage)).toHaveClass("field-error");
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailureMessage);
  });

  it("shows VEHICLE_NOT_FOUND in the dialog and keeps it open", async () => {
    await start([rejection(404, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.")]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato");

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vozilo nije pronađeno.");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
  });

  describe("on a narrow screen", () => {
    it("opens from the Još menu at the bottom of the card and updates the card in place", async () => {
      setScreen("narrow");
      await start([{ status: 200, data: deactivated }]);
      const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(within(card).getByText("Aktivno")).toHaveClass("status-pill--active");

      const dialog = await openDialog(card);
      await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Prodato 15.11.2026.");
      await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

      await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
      const updated = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(updated).toHaveClass("vehicle-card--inactive");
      const state = within(updated.querySelector<HTMLElement>(".record-card__trailing")!).getByRole("button", { name: "Neaktivno" });
      expect(state).toHaveAccessibleDescription("Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato 15.11.2026.");
      expect(within(updated).getByRole("button", { name: "Izmeni podatke vozila BG 253-KL" })).toHaveAttribute("aria-disabled", "true");
      expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je deaktivirano."]);
    });
  });
});
