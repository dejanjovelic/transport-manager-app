import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Vehicle, VehicleList } from "../api/vehicles";
import { renderApp } from "../test/renderApp";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const plateMessage =
  "Registarska oznaka je obavezna, mora imati od 2 do 15 karaktera i može sadržati samo latinična slova (uključujući Č, Ć, Đ, Š, Ž), cifre, razmake i crtice.";
const makeMessage = "Marka je obavezna i može imati najviše 50 karaktera.";
const modelMessage = "Model je obavezan i može imati najviše 50 karaktera.";
const startingMileageMessage = "Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.";
const consumptionNormMessage =
  "Normativ potrošnje mora biti veći od 0 i najviše 100 l/100 km, sa najviše jednom decimalom.";
const plateTakenMessage = "Vozilo sa registarskom oznakom BG 253-KL već postoji.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.";
const genericFailureMessage = "Vozilo nije sačuvano. Pokušajte ponovo.";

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

const existing = vehicle({ id: 1, plate: "NS 101-AB" });

const created = vehicle({
  id: 2,
  plate: "BG 253-KL",
  make: "Iveco",
  model: "Daily",
  startingMileage: 125000,
  estimatedMileage: 125000,
  consumptionNorm: 32.5,
});

function list(items: Vehicle[]): VehicleList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

/** Answers each create with the next reply in order; the last one repeats. */
async function start(createReplies: Reply[], role = "Operator") {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([existing]) }));
  const replies = [...createReplies];
  const bodies: unknown[] = [];
  server.on("post /vehicles", (config: InternalAxiosRequestConfig) => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozila");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("cell", { name: "NS 101-AB" }, { timeout: 10_000 });
  return { server, bodies, ...rendered };
}

async function openPanel() {
  await userEvent.click(screen.getByRole("button", { name: "Novo vozilo" }));
  return screen.getByRole("dialog", { name: "Novo vozilo" });
}

const field = (panel: HTMLElement, label: string) => within(panel).getByLabelText(label);

async function fill(panel: HTMLElement) {
  await userEvent.type(field(panel, "Registarska oznaka"), "bg 253-kl", { delay: null });
  await userEvent.type(field(panel, "Marka"), "Iveco", { delay: null });
  await userEvent.type(field(panel, "Model"), "Daily", { delay: null });
  await userEvent.type(field(panel, "Početna kilometraža (km)"), "125.000", { delay: null });
}

/** Replaces a field's value by pasting, which is much faster than typing long texts. */
async function paste(input: HTMLElement, text: string) {
  await userEvent.clear(input);
  await userEvent.click(input);
  await userEvent.paste(text);
}

async function save(panel: HTMLElement) {
  await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("create vehicle panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(["Operator", "Administrator"])("shows Novo vozilo to an %s", async (role) => {
    await start([], role);

    expect(screen.getByRole("button", { name: "Novo vozilo" })).toBeInTheDocument();
  });

  it("hides Novo vozilo from a Viewer", async () => {
    await start([], "Viewer");

    expect(screen.queryByRole("button", { name: "Novo vozilo" })).not.toBeInTheDocument();
  });

  it("opens as the side panel with the seven fields, focus in the plate, and the close and save buttons", async () => {
    await start([]);

    const panel = await openPanel();

    expect(panel).toHaveClass("dialog--panel");
    expect(within(panel).getByRole("heading", { name: "Novo vozilo" })).toBeInTheDocument();
    expect(field(panel, "Registarska oznaka")).toHaveFocus();
    expect(field(panel, "Marka")).toBeInTheDocument();
    expect(field(panel, "Model")).toBeInTheDocument();
    expect(field(panel, "Početna kilometraža (km)")).toHaveAttribute("inputmode", "numeric");
    expect(field(panel, "Normativ potrošnje (l/100 km)")).toHaveAttribute("inputmode", "decimal");
    expect(field(panel, "Registracija ističe")).toHaveAttribute("type", "date");
    expect(field(panel, "Tehnički pregled")).toHaveAttribute("type", "date");
    expect(within(panel).getByRole("button", { name: "Zatvori" })).toBeInTheDocument();
    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeInTheDocument();
  });

  it("closes on Otkaži and discards the typed input", async () => {
    const { server } = await start([]);
    let panel = await openPanel();
    await fill(panel);

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Novo vozilo" })).toHaveFocus();
    panel = await openPanel();
    expect(field(panel, "Registarska oznaka")).toHaveValue("");
    expect(server.calls("post", "/vehicles")).toBe(0);
  });

  it("sends the converted values with the anti-forgery header, closes, shows the pop-up once with the stored plate, and reads the list again", async () => {
    const { server, bodies } = await start([{ status: 201, data: created }]);
    const listReadsBefore = server.calls("get", "/vehicles");
    const panel = await openPanel();
    await fill(panel);
    await userEvent.type(field(panel, "Normativ potrošnje (l/100 km)"), "32,5", { delay: null });
    await userEvent.type(field(panel, "Registracija ističe"), "2026-12-20", { delay: null });
    await userEvent.type(field(panel, "Tehnički pregled"), "2025-01-31", { delay: null });

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
    expect(bodies).toEqual([
      {
        plate: "bg 253-kl",
        make: "Iveco",
        model: "Daily",
        startingMileage: 125000,
        registrationExpiresOn: "2026-12-20",
        nextInspectionOn: "2025-01-31",
        consumptionNorm: 32.5,
      },
    ]);
    const post = server.adapter.mock.calls.find(([config]) => config.method === "post" && config.url === "/vehicles");
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    // The plate from the reply, not the one typed.
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je dodato."]);
    await waitFor(() => expect(server.calls("get", "/vehicles")).toBe(listReadsBefore + 1));
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je dodato."]);
  });

  it("sends absent optional values as null", async () => {
    const { bodies } = await start([{ status: 201, data: created }]);
    const panel = await openPanel();
    await fill(panel);

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    expect(bodies[0]).toEqual(
      expect.objectContaining({ registrationExpiresOn: null, nextInspectionOn: null, consumptionNorm: null }),
    );
  });

  it("shows VEHICLE_PLATE_TAKEN beside the plate, keeps the panel open, and shows no pop-up", async () => {
    await start([rejection(400, "VEHICLE_PLATE_TAKEN", plateTakenMessage)]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    const plate = field(panel, "Registarska oznaka");
    expect(plate).toHaveAttribute("aria-invalid", "true");
    expect(plate.nextElementSibling).toHaveTextContent(plateTakenMessage);
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Novo vozilo" })).toBeInTheDocument();
    expectNoPopUp();
  });

  it("adds the remembered-outcome hint when VEHICLE_PLATE_TAKEN follows an unknown outcome", async () => {
    await start(["network-error", rejection(400, "VEHICLE_PLATE_TAKEN", plateTakenMessage)]);
    const panel = await openPanel();
    await fill(panel);
    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);

    await save(panel);

    expect(field(panel, "Registarska oznaka").nextElementSibling).toHaveTextContent(plateTakenMessage);
    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
    expectNoPopUp();
  });

  it("shows every field error from the server beside its field, without a pop-up", async () => {
    await start([
      {
        status: 400,
        data: {
          title: "One or more validation errors occurred.",
          errors: {
            plate: [plateMessage],
            startingMileage: [startingMileageMessage],
            consumptionNorm: [consumptionNormMessage],
          },
        },
      },
    ]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    expect(field(panel, "Registarska oznaka").nextElementSibling).toHaveTextContent(plateMessage);
    expect(field(panel, "Početna kilometraža (km)").nextElementSibling).toHaveTextContent(startingMileageMessage);
    expect(field(panel, "Normativ potrošnje (l/100 km)").nextElementSibling).toHaveTextContent(consumptionNormMessage);
    expect(field(panel, "Marka")).toHaveAttribute("aria-invalid", "false");
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expectNoPopUp();
  });

  it("shows a malformed-date error from the server as the general form error", async () => {
    await start([
      {
        status: 400,
        data: { title: "One or more validation errors occurred.", errors: { "$.registrationExpiresOn": ["bad"] } },
      },
    ]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expectNoPopUp();
  });

  it("checks every field beside it before sending", async () => {
    const { server } = await start([{ status: 201, data: created }]);
    const panel = await openPanel();
    await userEvent.type(field(panel, "Registarska oznaka"), "- -", { delay: null });
    await userEvent.type(field(panel, "Marka"), "   ", { delay: null });
    await paste(field(panel, "Model"), "D".repeat(51));
    await userEvent.type(field(panel, "Početna kilometraža (km)"), "12.5", { delay: null });
    await userEvent.type(field(panel, "Normativ potrošnje (l/100 km)"), "32,55", { delay: null });

    await save(panel);

    expect(field(panel, "Registarska oznaka").nextElementSibling).toHaveTextContent(plateMessage);
    expect(field(panel, "Marka").nextElementSibling).toHaveTextContent(makeMessage);
    expect(field(panel, "Model").nextElementSibling).toHaveTextContent(modelMessage);
    expect(field(panel, "Početna kilometraža (km)").nextElementSibling).toHaveTextContent(startingMileageMessage);
    expect(field(panel, "Normativ potrošnje (l/100 km)").nextElementSibling).toHaveTextContent(consumptionNormMessage);
    expect(server.calls("post", "/vehicles")).toBe(0);
    expectNoPopUp();
  });

  it.each(["12.5", "1.25", "-5", "12.345.678", ""])(
    "rejects the starting mileage %j beside the field without sending",
    async (mileage) => {
      const { server } = await start([{ status: 201, data: created }]);
      const panel = await openPanel();
      await fill(panel);
      await userEvent.clear(field(panel, "Početna kilometraža (km)"));
      if (mileage !== "") {
        await userEvent.type(field(panel, "Početna kilometraža (km)"), mileage, { delay: null });
      }

      await save(panel);

      expect(field(panel, "Početna kilometraža (km)").nextElementSibling).toHaveTextContent(startingMileageMessage);
      expect(server.calls("post", "/vehicles")).toBe(0);
    },
  );

  it("accepts values at their limits: a 15-character plate, 50-character names, 9.999.999 km, and a norm of 100", async () => {
    const { server, bodies } = await start([{ status: 201, data: created }]);
    const panel = await openPanel();
    // 16 characters with one inner double space: 15 after whitespace normalization.
    await paste(field(panel, "Registarska oznaka"), "ABCDEFG  1234567");
    await paste(field(panel, "Marka"), "M".repeat(25) + "  " + "M".repeat(24));
    await paste(field(panel, "Model"), "D".repeat(50));
    await userEvent.type(field(panel, "Početna kilometraža (km)"), "9.999.999", { delay: null });
    await userEvent.type(field(panel, "Normativ potrošnje (l/100 km)"), "100", { delay: null });

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(server.calls("post", "/vehicles")).toBe(1));
    expect(bodies).toEqual([
      expect.objectContaining({ startingMileage: 9_999_999, consumptionNorm: 100, model: "D".repeat(50) }),
    ]);
  });

  it("keeps the input and the panel open on DATABASE_BUSY and saves again only by hand", async () => {
    const { server } = await start([rejection(503, "DATABASE_BUSY", busyMessage), { status: 201, data: created }]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(busyMessage);
    expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
    expect(field(panel, "Registarska oznaka")).toHaveValue("bg 253-kl");
    expect(server.calls("post", "/vehicles")).toBe(1);
    expectNoPopUp();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
    expect(server.calls("post", "/vehicles")).toBe(2);
    expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je dodato."]);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])("treats %s as an unknown outcome, keeps the input, marks the vehicle list stale, and resends nothing", async (_name, outcome) => {
    const { server, queryClient } = await start([outcome]);
    const listReadsBefore = server.calls("get", "/vehicles");
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(screen.getByRole("dialog", { name: "Novo vozilo" })).toBeInTheDocument();
    expect(field(panel, "Model")).toHaveValue("Daily");
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("post", "/vehicles")).toBe(1);
    expect(server.calls("get", "/vehicles")).toBe(listReadsBefore);
    expectNoPopUp();
  });

  it("shows a rejection's message and a reply without one as form errors, without a pop-up", async () => {
    await start([
      rejection(500, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru."),
      { status: 403 },
    ]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent("Došlo je do neočekivane greške na serveru.");

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expectNoPopUp();
  });

  it("cannot be closed while a save is in flight", async () => {
    const { server } = await start([{ status: 201, data: created }]);
    server.state.latencyMs = 200;
    const panel = await openPanel();
    await fill(panel);

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(panel).getByRole("button", { name: "Zatvori" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: "Novo vozilo" })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
  });
});
