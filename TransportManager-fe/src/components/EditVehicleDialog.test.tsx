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

const makeMessage = "Marka je obavezna i može imati najviše 50 karaktera.";
const startingMileageMessage = "Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const conflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";
const plateTakenMessage = "Vozilo sa registarskom oznakom NS 100-AA već postoji.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.";
const loadFailureMessage = "Podaci vozila trenutno nisu dostupni.";
const genericFailureMessage = "Podaci vozila nisu sačuvani. Pokušajte ponovo.";

const panelTitle = "Izmena podataka vozila BG 253-KL";

const row: Vehicle = {
  id: 1,
  plate: "BG 253-KL",
  make: "Iveco",
  model: "Daily",
  startingMileage: 125000,
  estimatedMileage: 125000,
  registrationExpiresOn: "2099-12-20",
  registrationExpiryWarning: "none",
  nextInspectionOn: "2099-06-01",
  nextInspectionWarning: "none",
  consumptionNorm: 32.5,
  status: "AVAILABLE",
  currentDriver: null,
  isActive: true,
  deactivation: null,
  version: 4,
};

/** The request for the row's values, as the prefilled form sends them unchanged. */
const unchangedBody = {
  plate: "BG 253-KL",
  make: "Iveco",
  model: "Daily",
  startingMileage: 125000,
  registrationExpiresOn: "2099-12-20",
  nextInspectionOn: "2099-06-01",
  consumptionNorm: 32.5,
  version: 4,
};

function list(items: Vehicle[]): VehicleList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

/**
 * Answers each save with the next reply in order (the last one repeats) and each read of the
 * vehicle with `reloadReply`.
 */
async function start(saveReplies: (Reply | Promise<Reply>)[], options: { role?: string; reloadReply?: Reply } = {}) {
  const server = createSessionServer();
  const role = options.role ?? "Operator";
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([row]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("put /vehicles/1", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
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

async function openPanel(title = panelTitle) {
  await userEvent.click(screen.getByRole("button", { name: /^Izmeni podatke vozila / }));
  return screen.getByRole("dialog", { name: title });
}

/** Replaces a field's value by pasting, which is much faster than typing. */
async function paste(field: HTMLElement, text: string) {
  await userEvent.clear(field);
  await userEvent.click(field);
  await userEvent.paste(text);
}

async function save(panel: HTMLElement) {
  await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const saved = (overrides: Partial<Vehicle>): Reply => ({ status: 200, data: { ...row, ...overrides } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("edit vehicle panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as the side panel titled with the plate, prefilled from the row, with focus in Registarska oznaka", async () => {
    const { server } = await start([]);

    const panel = await openPanel();

    expect(panel).toHaveClass("dialog--panel");
    expect(within(panel).getByRole("heading", { name: panelTitle })).toBeInTheDocument();
    expect(within(panel).getByLabelText("Registarska oznaka")).toHaveFocus();
    expect(within(panel).getByLabelText("Registarska oznaka")).toHaveValue("BG 253-KL");
    expect(within(panel).getByLabelText("Marka")).toHaveValue("Iveco");
    expect(within(panel).getByLabelText("Model")).toHaveValue("Daily");
    // The numbers as the list shows them.
    expect(within(panel).getByLabelText("Početna kilometraža (km)")).toHaveValue("125.000");
    expect(within(panel).getByLabelText("Normativ potrošnje (l/100 km)")).toHaveValue("32,5");
    expect(within(panel).getByLabelText("Registracija ističe")).toHaveValue("20.12.2099.");
    expect(within(panel).getByLabelText("Tehnički pregled")).toHaveValue("01.06.2099.");
    // Prefilled from the row: opening reads nothing.
    expect(server.calls("get", "/vehicles/1")).toBe(0);
  });

  it("prefills an absent norm and absent dates as empty fields and sends them as null", async () => {
    const server = createSessionServer();
    const bare: Vehicle = { ...row, consumptionNorm: null, registrationExpiresOn: null, nextInspectionOn: null };
    server.on("get /auth/session", (config) =>
      reply(config, { status: 200, data: { ...testUser, role: "Operator", requiresPasswordChange: false, ...defaultLifetime } }),
    );
    server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([bare]) }));
    const bodies: unknown[] = [];
    server.on("put /vehicles/1", (config: InternalAxiosRequestConfig) => {
      bodies.push(JSON.parse(config.data as string));
      return reply(config, { status: 200, data: bare });
    });
    api.defaults.adapter = server.adapter;
    renderApp("/vozila");
    await screen.findByText("BG 253-KL", undefined, { timeout: 10_000 });
    const panel = await openPanel();

    expect(within(panel).getByLabelText("Normativ potrošnje (l/100 km)")).toHaveValue("");
    expect(within(panel).getByLabelText("Registracija ističe")).toHaveValue("");
    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    expect(bodies[0]).toEqual({ ...unchangedBody, consumptionNorm: null, registrationExpiresOn: null, nextInspectionOn: null });
  });

  it("sends an emptied stored date as no date and a retyped one as yyyy-MM-dd", async () => {
    const { bodies } = await start([saved({})]);
    const panel = await openPanel();
    await userEvent.clear(within(panel).getByLabelText("Registracija ističe"));
    await paste(within(panel).getByLabelText("Tehnički pregled"), "1,7,2099");

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    expect(bodies[0]).toEqual({ ...unchangedBody, registrationExpiresOn: null, nextInspectionOn: "2099-07-01" });
  });

  it("closes on Otkaži, discards the typed input, and opens again with the row's values", async () => {
    const { server } = await start([]);
    let panel = await openPanel();
    await paste(within(panel).getByLabelText("Model"), "Sprinter");

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    panel = await openPanel();
    expect(within(panel).getByLabelText("Model")).toHaveValue("Daily");
    expect(server.calls("put", "/vehicles/1")).toBe(0);
  });

  it("cannot be closed or confirmed again while the request is in flight", async () => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    const { bodies } = await start([pending]);
    const panel = await openPanel();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    const waiting = within(panel).getByRole("button", { name: "Čuvanje…" });
    expect(waiting).toBeDisabled();
    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(panel).getByRole("button", { name: "Zatvori" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: panelTitle })).toBeInTheDocument();
    expect(bodies).toHaveLength(1);
    expectNoPopUp();

    release(saved({}));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Podaci vozila BG 253-KL su sačuvani."]);
  });

  it("sends the values with the row's version and the anti-forgery header, closes, updates the row in place, and shows the pop-up", async () => {
    const { server, bodies } = await start([
      saved({ plate: "NS 100-AA", make: "Mercedes", startingMileage: 130000, estimatedMileage: 130000, version: 5 }),
    ]);
    const listReadsBefore = server.calls("get", "/vehicles");
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Registarska oznaka"), "ns 100-aa");
    await paste(within(panel).getByLabelText("Marka"), "Mercedes");
    await paste(within(panel).getByLabelText("Početna kilometraža (km)"), "130.000");

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ ...unchangedBody, plate: "ns 100-aa", make: "Mercedes", startingMileage: 130000 }]);
    const put = server.adapter.mock.calls.find(([config]) => config.method === "put" && config.url === "/vehicles/1");
    expect(put?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    // The plate from the reply, normalized by the server, not as typed.
    expect(popUpTexts()).toEqual(["Podaci vozila NS 100-AA su sačuvani."]);
    // The row shows the reply at once and stays in the view: the list is not read again.
    expect(screen.getByRole("cell", { name: "NS 100-AA" })).toBeInTheDocument();
    expect(screen.queryByText("BG 253-KL")).not.toBeInTheDocument();
    expect(screen.getByText("Mercedes")).toBeInTheDocument();
    expect(screen.getByText("130.000")).toBeInTheDocument();
    expect(server.calls("get", "/vehicles")).toBe(listReadsBefore);

    // The next open starts from the updated row, with its new version.
    const reopened = await openPanel("Izmena podataka vozila NS 100-AA");
    await userEvent.click(within(reopened).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toMatchObject({ plate: "NS 100-AA", version: 5 });
  });

  it("shows the pop-up also after a save that changed nothing, named from the reply", async () => {
    // The server's no-op: the same vehicle with the same version.
    const { bodies } = await start([saved({})]);
    const panel = await openPanel();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([unchangedBody]);
    expect(popUpTexts()).toEqual(["Podaci vozila BG 253-KL su sačuvani."]);
  });

  it("after a 409 shows the conflict message and replaces the typed values and version with the reloaded vehicle", async () => {
    const reloaded: Vehicle = { ...row, plate: "BG 253-KM", model: "Daily 35", consumptionNorm: 30, version: 6 };
    const { server, bodies } = await start(
      [rejection(409, "VEHICLE_VERSION_CONFLICT", conflictMessage), saved({ ...reloaded, version: 7 })],
      { reloadReply: { status: 200, data: reloaded } },
    );
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Marka"), "Mercedes");

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(within(panel).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("get", "/vehicles/1")).toBe(1);
    expect(within(panel).getByLabelText("Registarska oznaka")).toHaveValue("BG 253-KM");
    expect(within(panel).getByLabelText("Marka")).toHaveValue("Iveco");
    expect(within(panel).getByLabelText("Model")).toHaveValue("Daily 35");
    expect(within(panel).getByLabelText("Normativ potrošnje (l/100 km)")).toHaveValue("30");
    expect(within(panel).getByRole("heading", { name: "Izmena podataka vozila BG 253-KM" })).toBeInTheDocument();
    // The page behind the open panel is hidden from assistive technology, hence `hidden`.
    expect(screen.getByRole("cell", { name: "BG 253-KM", hidden: true })).toBeInTheDocument();
    expectNoPopUp();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies[1]).toEqual({ ...unchangedBody, plate: "BG 253-KM", model: "Daily 35", consumptionNorm: 30, version: 6 });
  });

  it("keeps the typed values and reports it when the reload after a 409 fails", async () => {
    await start([rejection(409, "VEHICLE_VERSION_CONFLICT", conflictMessage)], { reloadReply: { status: 500 } });
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Marka"), "Mercedes");

    await save(panel);

    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(loadFailureMessage);
    expect(within(panel).getByLabelText("Marka")).toHaveValue("Mercedes");
  });

  it("shows VEHICLE_PLATE_TAKEN beside the plate and keeps the panel open", async () => {
    await start([rejection(400, "VEHICLE_PLATE_TAKEN", plateTakenMessage)]);
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Registarska oznaka"), "NS 100-AA");

    await save(panel);

    expect(within(panel).getByText(plateTakenMessage)).toHaveClass("field-error");
    expect(within(panel).getByLabelText("Registarska oznaka")).toHaveAttribute("aria-invalid", "true");
    expect(within(panel).getByLabelText("Registarska oznaka")).toHaveValue("NS 100-AA");
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expectNoPopUp();
  });

  it.each([
    ["VEHICLE_VERSION_CONFLICT", 409, conflictMessage],
    ["VEHICLE_PLATE_TAKEN", 400, plateTakenMessage],
  ])(
    "after a connectivity failure, adds the remembered-outcome hint to %s from the saved-again attempt",
    async (code, status, message) => {
      const { server } = await start(["network-error", rejection(status, code, message)]);
      const panel = await openPanel();
      await paste(within(panel).getByLabelText("Marka"), "Mercedes");

      await save(panel);
      expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
      expect(within(panel).getByLabelText("Marka")).toHaveValue("Mercedes");
      expect(server.calls("put", "/vehicles/1")).toBe(1);

      await save(panel);

      expect(within(panel).getByText(message)).toBeInTheDocument();
      const alert = within(panel).getByRole("alert");
      expect(alert).toHaveTextContent(rememberedOutcomeHint);
      expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
      expect(server.calls("put", "/vehicles/1")).toBe(2);
      expectNoPopUp();
    },
  );

  it("treats a connectivity failure as an unknown outcome, marks the vehicle list stale, and resends nothing", async () => {
    const { server, queryClient } = await start(["network-error"]);
    const panel = await openPanel();

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("put", "/vehicles/1")).toBe(1);
    expectNoPopUp();
  });

  it("shows field errors from the server beside their fields and keeps the panel open", async () => {
    await start([
      {
        status: 400,
        data: {
          title: "Validation",
          status: 400,
          errors: { make: [makeMessage], startingMileage: [startingMileageMessage] },
        },
      },
    ]);
    const panel = await openPanel();

    await save(panel);

    expect(within(panel).getByText(makeMessage)).toBeInTheDocument();
    expect(within(panel).getByText(startingMileageMessage)).toBeInTheDocument();
    expect(within(panel).getByLabelText("Marka")).toHaveAttribute("aria-invalid", "true");
    expectNoPopUp();
  });

  it("keeps the input on DATABASE_BUSY and shows a reply without a message as the general failure", async () => {
    await start([rejection(503, "DATABASE_BUSY", busyMessage), { status: 403 }]);
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Marka"), "Mercedes");

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(within(panel).getByLabelText("Marka")).toHaveValue("Mercedes");

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expectNoPopUp();
  });

  it("shows VEHICLE_NOT_FOUND in the panel and keeps it open", async () => {
    await start([rejection(404, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.")]);
    const panel = await openPanel();

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent("Vozilo nije pronađeno.");
    expect(screen.getByRole("dialog", { name: panelTitle })).toBeInTheDocument();
  });

  describe("on a narrow screen", () => {
    it("opens the prefilled panel from Izmeni at the bottom of the card", async () => {
      setScreen("narrow");
      await start([saved({ plate: "NS 100-AA", version: 5 })]);
      const card = screen.getByRole("heading", { name: "BG 253-KL" }).closest("li")!;
      const actions = card.querySelector<HTMLElement>(".record-card__actions")!;

      await userEvent.click(within(actions).getByRole("button", { name: "Izmeni podatke vozila BG 253-KL" }));

      const panel = screen.getByRole("dialog", { name: panelTitle });
      expect(within(panel).getByLabelText("Registarska oznaka")).toHaveValue("BG 253-KL");
      expect(within(panel).getByLabelText("Model")).toHaveValue("Daily");

      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(popUpTexts()).toEqual(["Podaci vozila NS 100-AA su sačuvani."]));
      expect(screen.getByRole("heading", { name: "NS 100-AA" })).toBeInTheDocument();
    });
  });
});
