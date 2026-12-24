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

const statusMessage = "Izabrani status nije ispravan.";
const conflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.";
const loadFailureMessage = "Podaci vozila trenutno nisu dostupni.";
const genericFailureMessage = "Status vozila nije sačuvan. Pokušajte ponovo.";

const dialogTitle = "Promena statusa vozila";

const row: Vehicle = {
  id: 1,
  plate: "BG 253-KL",
  make: "Iveco",
  model: "Daily",
  startingMileage: 125000,
  estimatedMileage: 125000,
  registrationExpiresOn: null,
  registrationExpiryWarning: "none",
  nextInspectionOn: null,
  nextInspectionWarning: "none",
  consumptionNorm: null,
  status: "AVAILABLE",
  currentDriver: null,
  isActive: true,
  deactivation: null,
  version: 4,
};

function list(items: Vehicle[]): VehicleList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

const saved = (overrides: Partial<Vehicle>): Reply => ({ status: 200, data: { ...row, ...overrides } });

/**
 * Answers each status change with the next reply in order (the last one repeats) and each read of
 * the vehicle with `reloadReply`.
 */
async function start(saveReplies: (Reply | Promise<Reply>)[], options: { reloadReply?: Reply; listRow?: Vehicle } = {}) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Operator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([options.listRow ?? row]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("put /vehicles/1/status", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  server.on("get /vehicles/1", (config) => reply(config, options.reloadReply ?? { status: 200, data: row }));
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozila");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByText("BG 253-KL", undefined, { timeout: 10_000 });
  return { server, bodies, ...rendered };
}

async function openDialog(container: HTMLElement = document.body) {
  await userEvent.click(within(container).getByRole("button", { name: "Još" }));
  await userEvent.click(screen.getByRole("menuitem", { name: "Promeni status" }));
  return screen.getByRole("dialog", { name: dialogTitle });
}

async function choose(dialog: HTMLElement, label: string) {
  await userEvent.selectOptions(within(dialog).getByLabelText("Status"), label);
}

async function save(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("change vehicle status dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("shows Trenutni status: nepoznat, muted and italic, for a status code the frontend does not know", async () => {
    await start([saved({})], { listRow: { ...row, status: "LEGACY" } });

    expect(within(screen.getByRole("table")).getAllByRole("cell")[2]).toHaveTextContent(/^Nepoznat status$/);
    const dialog = await openDialog();

    expect(within(dialog).getByText(/^Trenutni status:/)).toHaveTextContent(/^Trenutni status: nepoznat$/);
    expect(within(dialog).getByText("nepoznat")).toHaveClass("empty-value");
    expect(within(dialog).queryByText("—")).not.toBeInTheDocument();
  });

  it("opens as a centred dialog from the row's Još menu, with the Serbian labels, the current status chosen, and focus on the choice", async () => {
    await start([saved({})]);

    const dialog = await openDialog();

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon svg.lucide-arrow-right-left")).not.toBeNull();
    expect(within(dialog).getByText("BG 253-KL").closest("p")).toHaveTextContent("Registarska oznaka: BG 253-KL");
    expect(within(dialog).getByText(/^Trenutni status:/)).toHaveTextContent("Trenutni status: Slobodno");
    const choice = within(dialog).getByLabelText("Status");
    expect(within(choice).getAllByRole("option").map((option) => option.textContent)).toEqual([
      "Slobodno",
      "Na servisu",
      "Na turi",
    ]);
    expect(choice).toHaveValue("AVAILABLE");
    expect(choice).toHaveFocus();
    expect(within(dialog).getAllByRole("button")).toHaveLength(2);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Sačuvaj" })).toBeInTheDocument();
  });

  it("closes on Otkaži with focus back on Još, and sends nothing", async () => {
    const { bodies } = await start([saved({})]);
    const dialog = await openDialog();
    await choose(dialog, "Na turi");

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
    await choose(dialog, "Na turi");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    const waiting = within(dialog).getByRole("button", { name: "Čuvanje…" });
    expect(waiting).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expect(bodies).toHaveLength(1);
    expectNoPopUp();

    release(saved({ status: "ON_TRIP", version: 5 }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Status vozila BG 253-KL je promenjen."]);
  });

  it("sends the chosen code with the row's version and the anti-forgery header, closes, updates the row in place, and shows the pop-up once", async () => {
    const { server, bodies } = await start([saved({ status: "IN_SERVICE", version: 5 })]);
    const listReadsBefore = server.calls("get", "/vehicles");
    const dialog = await openDialog();
    await choose(dialog, "Na servisu");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ status: "IN_SERVICE", version: 4 }]);
    const put = server.adapter.mock.calls.find(([config]) => config.method === "put" && config.url === "/vehicles/1/status");
    expect(put?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Status vozila BG 253-KL je promenjen."]);
    // The row shows the reply at once: the list is not read again.
    expect(within(screen.getByRole("table")).getByText("Na servisu")).toBeInTheDocument();
    expect(within(screen.getByRole("table")).queryByText("Slobodno")).not.toBeInTheDocument();
    expect(server.calls("get", "/vehicles")).toBe(listReadsBefore);
    expect(screen.getByRole("button", { name: "Još" })).toHaveFocus();

    // The next open starts from the updated row, with its new status and version.
    const reopened = await openDialog();
    expect(within(reopened).getByLabelText("Status")).toHaveValue("IN_SERVICE");
    await choose(reopened, "Na turi");
    await userEvent.click(within(reopened).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toEqual({ status: "ON_TRIP", version: 5 });
  });

  it("closes without a pop-up when the reply keeps the version, because the current status was chosen", async () => {
    const { bodies } = await start([saved({})]);
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ status: "AVAILABLE", version: 4 }]);
    expectNoPopUp();
  });

  it("after a 409 shows the conflict message and resets the choice to the reloaded status and version", async () => {
    const reloaded: Vehicle = { ...row, status: "ON_TRIP", version: 6 };
    const { server, bodies } = await start(
      [rejection(409, "VEHICLE_VERSION_CONFLICT", conflictMessage), saved({ status: "IN_SERVICE", version: 7 })],
      { reloadReply: { status: 200, data: reloaded } },
    );
    const dialog = await openDialog();
    await choose(dialog, "Na servisu");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("get", "/vehicles/1")).toBe(1);
    expect(within(dialog).getByLabelText("Status")).toHaveValue("ON_TRIP");
    expect(within(dialog).getByText(/^Trenutni status:/)).toHaveTextContent("Trenutni status: Na turi");
    // The page behind the open dialog is hidden from assistive technology, hence `hidden`.
    expect(within(screen.getByRole("table", { hidden: true })).getByText("Na turi")).toBeInTheDocument();
    expectNoPopUp();

    await choose(dialog, "Na servisu");
    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies[1]).toEqual({ status: "IN_SERVICE", version: 6 });
    expect(popUpTexts()).toEqual(["Status vozila BG 253-KL je promenjen."]);
  });

  it("keeps the choice and reports it when the reload after a 409 fails", async () => {
    await start([rejection(409, "VEHICLE_VERSION_CONFLICT", conflictMessage)], { reloadReply: { status: 500 } });
    const dialog = await openDialog();
    await choose(dialog, "Na servisu");

    await save(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(loadFailureMessage);
    expect(within(dialog).getByLabelText("Status")).toHaveValue("IN_SERVICE");
  });

  it("treats a connectivity failure as an unknown outcome, then adds the remembered-outcome hint to a 409", async () => {
    const { server, queryClient } = await start(
      ["network-error", rejection(409, "VEHICLE_VERSION_CONFLICT", conflictMessage)],
      { reloadReply: { status: 200, data: { ...row, status: "IN_SERVICE", version: 5 } } },
    );
    const dialog = await openDialog();
    await choose(dialog, "Na servisu");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("put", "/vehicles/1/status")).toBe(1);
    expect(within(dialog).getByLabelText("Status")).toHaveValue("IN_SERVICE");

    await save(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("put", "/vehicles/1/status")).toBe(2);
    expectNoPopUp();
  });

  it("shows a status field error from the server beside the choice, and other failures as the general message", async () => {
    await start([
      { status: 400, data: { title: "Validation", status: 400, errors: { status: [statusMessage] } } },
      { status: 403 },
    ]);
    const dialog = await openDialog();
    await choose(dialog, "Na turi");

    await save(dialog);
    expect(within(dialog).getByText(statusMessage)).toHaveClass("field-error");
    expect(within(dialog).getByLabelText("Status")).toHaveAttribute("aria-invalid", "true");

    await save(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expectNoPopUp();
  });

  it("shows VEHICLE_NOT_FOUND in the dialog and keeps it open", async () => {
    await start([rejection(404, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.")]);
    const dialog = await openDialog();
    await choose(dialog, "Na turi");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vozilo nije pronađeno.");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
  });

  describe("on a narrow screen", () => {
    it("opens from the Još menu at the bottom of the card and updates the card in place", async () => {
      setScreen("narrow");
      await start([saved({ status: "ON_TRIP", version: 5 })]);
      const card = screen.getByRole("heading", { name: "BG 253-KL" }).closest("li")!;
      const actions = card.querySelector<HTMLElement>(".record-card__actions")!;

      const dialog = await openDialog(actions);
      expect(within(dialog).getByLabelText("Status")).toHaveValue("AVAILABLE");
      await choose(dialog, "Na turi");
      await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(popUpTexts()).toEqual(["Status vozila BG 253-KL je promenjen."]));
      const updatedCard = screen.getByRole("heading", { name: "BG 253-KL" }).closest("li")!;
      expect(within(updatedCard).getByText("Na turi")).toBeInTheDocument();
    });
  });
});
