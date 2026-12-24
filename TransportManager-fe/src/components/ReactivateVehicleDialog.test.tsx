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

const alreadyActiveMessage = "Vozilo je već aktivno.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.";
const genericFailureMessage = "Vozilo nije ponovo aktivirano. Pokušajte ponovo.";
const inactiveExplanation = "Neaktivno vozilo se ne može menjati.";

const dialogTitle = "Ponovna aktivacija vozila";
const confirmationText = "Vozilo BG 253-KL biće ponovo aktivirano sa statusom Slobodno, bez vozača.";

// An inactive vehicle whose status is not AVAILABLE, so the reply's status change shows on the row.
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
  currentDriver: null,
  isActive: false,
  deactivation: { reason: "Prodato", deactivatedAt: "2026-11-15T12:00:00Z", deactivatedByName: "Petar Jović" },
  version: 5,
};

// The reply of a successful reactivation: active, AVAILABLE, without a driver or a deactivation.
const reactivated: Vehicle = { ...row, status: "AVAILABLE", isActive: true, deactivation: null, version: 6 };

function list(items: Vehicle[]): VehicleList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

/** Answers each reactivation with the next reply in order (the last one repeats). */
async function start(saveReplies: (Reply | Promise<Reply>)[]) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Administrator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([row]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("post /vehicles/1/reactivate", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(config.data);
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozila");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByText("BG 253-KL", undefined, { timeout: 10_000 });
  // A driver list page as the driver page would have cached it, to see that a reactivation leaves it alone.
  rendered.queryClient.setQueryData(["drivers", "list", { page: 1 }], {
    items: [],
    page: 1,
    pageSize: 25,
    totalCount: 0,
    totalPages: 0,
  });
  return { server, bodies, ...rendered };
}

function listsStale(queryClient: ReturnType<typeof renderApp>["queryClient"], key: "vehicles" | "drivers") {
  const lists = queryClient.getQueryCache().findAll({ queryKey: [key, "list"] });
  expect(lists.length).toBeGreaterThan(0);
  return lists.every((query) => query.state.isInvalidated);
}

async function openDialog(container: HTMLElement = document.body) {
  await userEvent.click(within(container).getByRole("button", { name: "Još" }));
  await userEvent.click(screen.getByRole("menuitem", { name: "Ponovo aktiviraj" }));
  return screen.getByRole("dialog", { name: dialogTitle });
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Aktiviraj" })).toBeEnabled());
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("reactivate vehicle dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as a centred dialog from the last Još item of an inactive row, with the confirmation text", async () => {
    const { bodies } = await start([{ status: 200, data: reactivated }]);

    await userEvent.click(screen.getByRole("button", { name: "Još" }));
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items).toHaveLength(3);
    expect(items[2]).toHaveTextContent(/^Ponovo aktiviraj$/);
    expect(items[2]).not.toHaveAttribute("aria-disabled");
    expect(items[2].querySelector("svg.lucide-circle-check")).toHaveAttribute("aria-hidden", "true");
    expect(screen.queryByRole("menuitem", { name: /Deaktiviraj/ })).not.toBeInTheDocument();
    await userEvent.click(items[2]);
    const dialog = screen.getByRole("dialog", { name: dialogTitle });

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon svg.lucide-circle-check")).not.toBeNull();
    expect(within(dialog).getByText(/biće ponovo aktivirano/)).toHaveTextContent(confirmationText);
    expect(within(dialog).getAllByRole("button")).toHaveLength(2);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Aktiviraj" })).not.toHaveClass("danger");
    // Nothing is sent before the confirmation.
    expect(bodies).toEqual([]);
  });

  it("closes on Otkaži with focus back on Još, and sends nothing", async () => {
    const { bodies } = await start([{ status: 200, data: reactivated }]);
    const dialog = await openDialog();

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

    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    const waiting = within(dialog).getByRole("button", { name: "Aktivacija…" });
    expect(waiting).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expect(bodies).toHaveLength(1);
    expectNoPopUp();

    release({ status: 200, data: reactivated });

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je ponovo aktivirano."]);
  });

  it("sends no body with the anti-forgery header, closes, shows the row active with enabled actions in place, and shows the pop-up once", async () => {
    const { server, bodies, queryClient } = await start([{ status: 200, data: reactivated }]);
    const listReadsBefore = server.calls("get", "/vehicles");
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([undefined]);
    const post = server.adapter.mock.calls.find(
      ([config]) => config.method === "post" && config.url === "/vehicles/1/reactivate",
    );
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je ponovo aktivirano."]);
    expect(server.calls("get", "/vehicles")).toBe(listReadsBefore);
    // No driver changes, so the driver list is not marked stale.
    expect(listsStale(queryClient, "drivers")).toBe(false);

    // The row shows the reply at once: Slobodno, without a driver, Aktivno, not muted.
    const cells = within(screen.getByRole("table")).getAllByRole("cell");
    expect(cells[2]).toHaveTextContent(/^Slobodno$/);
    expect(cells[3]).toHaveTextContent(/^Bez vozača$/);
    expect(within(cells[7]).getByText("Aktivno")).toHaveClass("status-pill--active");
    expect(within(cells[7]).queryByRole("button")).not.toBeInTheDocument();
    expect(cells[0].closest("tr")).not.toHaveClass("vehicle-row--inactive");

    // Izmeni and the two menu items are enabled again; Deaktiviraj is back as the last item.
    const edit = within(cells[8]).getByRole("button", { name: "Izmeni podatke vozila BG 253-KL" });
    expect(edit).not.toHaveAttribute("aria-disabled");
    expect(screen.getByRole("button", { name: "Još" })).toHaveFocus();
    await userEvent.click(screen.getByRole("button", { name: "Još" }));
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items.map((item) => item.textContent)).toEqual(["Promeni status", "Dodeli vozača", "Deaktiviraj"]);
    expect(items.map((item) => item.getAttribute("aria-disabled"))).toEqual([null, null, null]);
    expect(screen.queryByText(inactiveExplanation)).not.toBeInTheDocument();

    // The pop-up appeared only once.
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je ponovo aktivirano."]);
  });

  it("shows VEHICLE_ALREADY_ACTIVE in the dialog and keeps it open", async () => {
    await start([rejection(400, "VEHICLE_ALREADY_ACTIVE", alreadyActiveMessage)]);
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(alreadyActiveMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expectNoPopUp();
  });

  it("treats a connectivity failure as an unknown outcome that marks the vehicle list stale, then adds the remembered-outcome hint to VEHICLE_ALREADY_ACTIVE", async () => {
    const { server, queryClient } = await start([
      "network-error",
      rejection(400, "VEHICLE_ALREADY_ACTIVE", alreadyActiveMessage),
    ]);
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(listsStale(queryClient, "vehicles")).toBe(true);
    expect(listsStale(queryClient, "drivers")).toBe(false);
    expect(server.calls("post", "/vehicles/1/reactivate")).toBe(1);

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(alreadyActiveMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("post", "/vehicles/1/reactivate")).toBe(2);
    expectNoPopUp();
  });

  it("shows VEHICLE_NOT_FOUND in the dialog, and an unexpected failure as the general message", async () => {
    await start([rejection(404, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno."), { status: 500, data: "" }]);
    const dialog = await openDialog();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vozilo nije pronađeno.");

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expectNoPopUp();
  });

  describe("on a narrow screen", () => {
    it("opens from the Još menu at the bottom of the card and updates the card in place", async () => {
      setScreen("narrow");
      await start([{ status: 200, data: reactivated }]);
      const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(card).toHaveClass("vehicle-card--inactive");

      const dialog = await openDialog(card);
      await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

      await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
      const updated = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(updated).not.toHaveClass("vehicle-card--inactive");
      expect(within(updated.querySelector<HTMLElement>(".record-card__trailing")!).getByText("Aktivno")).toHaveClass(
        "status-pill--active",
      );
      expect(within(updated).getByText("Slobodno")).toBeInTheDocument();
      expect(within(updated).getByRole("button", { name: "Izmeni podatke vozila BG 253-KL" })).not.toHaveAttribute(
        "aria-disabled",
      );
      await userEvent.click(within(updated).getByRole("button", { name: "Još" }));
      const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
      expect(items.map((item) => item.textContent)).toEqual(["Promeni status", "Dodeli vozača", "Deaktiviraj"]);
      expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je ponovo aktivirano."]);
    });
  });
});
