import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { focusManager } from "@tanstack/react-query";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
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
const dateMessage = "Datum nije ispravan. Unesite ga na primer kao 20.12.2026.";
const pickerHint = "Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.";
const pickerFailureMessage = "Lista vozača trenutno nije dostupna.";
const alreadyAssignedMessage = "Vozač je već dodeljen vozilu NS 101-AB.";
const noDriver = "— Bez vozača —";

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

function driver(id: number, firstName: string, lastName: string): Driver {
  return { id, firstName, lastName, phoneNumber: null, note: null, currentVehicle: null, isActive: true, deactivation: null, version: 1 };
}

const ana = driver(9, "Ana", "Ilić");
const marko = driver(7, "Marko", "Petrović");

function driverList(items: Driver[]): DriverList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

/**
 * Answers each create with the next reply in order; the last one repeats. Each read of the driver
 * picker gets the next of `pickerReplies` in order, the last one repeating.
 */
async function start(
  createReplies: Reply[],
  role = "Operator",
  pickerReplies: (Reply | Promise<Reply>)[] = [{ status: 200, data: [ana, marko] }],
) {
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
  const pickers = [...pickerReplies];
  const pickerParams: unknown[] = [];
  server.on("get /drivers/assignable", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    pickerParams.push(config.params);
    const next = pickers.length > 1 ? pickers.shift()! : pickers[0];
    return reply(config, await next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozila");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("cell", { name: "NS 101-AB" }, { timeout: 10_000 });
  // A driver list page as the driver page would have cached it, to see whether a create marks it stale.
  rendered.queryClient.setQueryData(["drivers", "list", { page: 1 }], driverList([ana, marko]));
  return { server, bodies, pickerParams, ...rendered };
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

/** Waits until the driver picker has its list: it is enabled only then. */
async function pickerOf(panel: HTMLElement) {
  const picker = field(panel, "Vozač");
  await waitFor(() => expect(picker).toBeEnabled());
  return picker;
}

function optionTexts(picker: HTMLElement) {
  return within(picker).getAllByRole("option").map((option) => option.textContent);
}

function driverListsStale(queryClient: ReturnType<typeof renderApp>["queryClient"]) {
  const lists = queryClient.getQueryCache().findAll({ queryKey: ["drivers", "list"] });
  expect(lists.length).toBeGreaterThan(0);
  return lists.every((query) => query.state.isInvalidated);
}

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
    expect(field(panel, "Registracija ističe")).toHaveAttribute("inputmode", "decimal");
    expect(field(panel, "Tehnički pregled")).toHaveAttribute("inputmode", "decimal");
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

  it("returns focus to Novo vozilo also when the press itself did not focus it, as in Safari", async () => {
    await start([]);
    const button = screen.getByRole("button", { name: "Novo vozilo" });
    // A bare click event, without the focus a press gives in other browsers.
    fireEvent.click(button);
    const panel = screen.getByRole("dialog", { name: "Novo vozilo" });

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(button).toHaveFocus();
  });

  it("sends the converted values with the anti-forgery header, closes, shows the pop-up once with the stored plate, and reads the list again", async () => {
    const { server, bodies } = await start([{ status: 201, data: created }]);
    const listReadsBefore = server.calls("get", "/vehicles");
    const panel = await openPanel();
    await fill(panel);
    await userEvent.type(field(panel, "Normativ potrošnje (l/100 km)"), "32,5", { delay: null });
    await userEvent.type(field(panel, "Registracija ističe"), "20.12.2026", { delay: null });
    await userEvent.type(field(panel, "Tehnički pregled"), "31.01.2025", { delay: null });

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
        driverId: null,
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
      expect.objectContaining({ registrationExpiresOn: null, nextInspectionOn: null, consumptionNorm: null, driverId: null }),
    );
  });

  describe("driver field", () => {
    it("offers the drivers without a vehicle in the server's order after — Bez vozača —, with the hint, and no driver chosen", async () => {
      const { pickerParams } = await start([], "Operator", [{ status: 200, data: [ana, marko] }]);

      const panel = await openPanel();

      const picker = await pickerOf(panel);
      expect(optionTexts(picker)).toEqual([noDriver, "Ilić Ana", "Petrović Marko"]);
      expect(picker).toHaveValue("");
      expect(picker).toHaveAccessibleDescription(pickerHint);
      // Without vehicleId: only the drivers who have no vehicle.
      expect(pickerParams).toEqual([{}]);
      expect(field(panel, "Registarska oznaka")).toHaveFocus();
    });

    it("keeps the picker disabled while its list loads", async () => {
      let answer!: (reply: Reply) => void;
      const pending = new Promise<Reply>((resolve) => {
        answer = resolve;
      });
      await start([], "Operator", [pending]);

      const panel = await openPanel();

      const picker = field(panel, "Vozač");
      expect(picker).toBeDisabled();
      expect(within(panel).getByText("Učitavanje vozača...")).toBeInTheDocument();
      answer({ status: 200, data: [ana] });
      await waitFor(() => expect(picker).toBeEnabled());
      expect(optionTexts(picker)).toEqual([noDriver, "Ilić Ana"]);
      expect(within(panel).queryByText("Učitavanje vozača...")).not.toBeInTheDocument();
    });

    it("sends the chosen driver, closes with the same pop-up, and marks the driver list stale", async () => {
      const { bodies, queryClient } = await start([
        { status: 201, data: { ...created, currentDriver: { id: 9, firstName: "Ana", lastName: "Ilić" } } },
      ]);
      const panel = await openPanel();
      await fill(panel);
      expect(driverListsStale(queryClient)).toBe(false);
      await userEvent.selectOptions(await pickerOf(panel), "Ilić Ana");

      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
      expect(bodies).toEqual([expect.objectContaining({ plate: "bg 253-kl", driverId: 9 })]);
      expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je dodato."]);
      expect(driverListsStale(queryClient)).toBe(true);
    });

    it("does not mark the driver list stale after a create without a driver", async () => {
      const { queryClient } = await start([{ status: 201, data: created }]);
      const panel = await openPanel();
      await fill(panel);
      await pickerOf(panel);

      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
      expect(driverListsStale(queryClient)).toBe(false);
    });

    // DRIVER_INACTIVE: the driver was deactivated after the picker loaded (docs/DESIGN.md, "Driver picker").
    it.each([
      ["DRIVER_ALREADY_ASSIGNED", alreadyAssignedMessage],
      ["DRIVER_INACTIVE", "Neaktivan vozač se ne može dodeliti vozilu."],
    ])("on %s shows the message, stays open, keeps the input, reloads the picker, and goes back to no driver", async (code, message) => {
      const { bodies, pickerParams } = await start(
        [rejection(400, code, message), { status: 201, data: created }],
        "Operator",
        [{ status: 200, data: [ana, marko] }, { status: 200, data: [marko] }],
      );
      const panel = await openPanel();
      await fill(panel);
      await userEvent.selectOptions(await pickerOf(panel), "Ilić Ana");

      await save(panel);

      expect(within(panel).getByRole("alert")).toHaveTextContent(message);
      expect(screen.getByRole("dialog", { name: "Novo vozilo" })).toBeInTheDocument();
      expect(field(panel, "Registarska oznaka")).toHaveValue("bg 253-kl");
      expect(field(panel, "Početna kilometraža (km)")).toHaveValue("125.000");
      await waitFor(() => expect(pickerParams).toHaveLength(2));
      const picker = field(panel, "Vozač");
      await waitFor(() => expect(optionTexts(picker)).toEqual([noDriver, "Petrović Marko"]));
      expect(picker).toHaveValue("");
      expect(bodies).toEqual([expect.objectContaining({ driverId: 9 })]);
      expectNoPopUp();

      // What the picker shows is what the save sends.
      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));
      await waitFor(() => expect(bodies).toHaveLength(2));
      expect(bodies[1]).toEqual(expect.objectContaining({ driverId: null }));
    });

    it("on DRIVER_ALREADY_ASSIGNED goes back to no driver before the reload answers, and stays there when the reload fails", async () => {
      let answerReload!: (reply: Reply) => void;
      const reload = new Promise<Reply>((resolve) => {
        answerReload = resolve;
      });
      const { bodies, pickerParams } = await start(
        [rejection(400, "DRIVER_ALREADY_ASSIGNED", alreadyAssignedMessage), { status: 201, data: created }],
        "Operator",
        [{ status: 200, data: [ana, marko] }, reload],
      );
      const panel = await openPanel();
      await fill(panel);
      await userEvent.selectOptions(await pickerOf(panel), "Ilić Ana");

      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

      // The reload has been sent but not answered: the choice is already back to no driver.
      await waitFor(() => expect(pickerParams).toHaveLength(2));
      const picker = field(panel, "Vozač");
      expect(picker).toHaveValue("");
      answerReload({ status: 500 });
      await within(panel).findByText(pickerFailureMessage);
      expect(picker).toBeDisabled();
      expect(picker).toHaveValue("");

      // What the picker shows is what the save sends: the vehicle can be saved without a driver.
      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));
      await waitFor(() => expect(bodies).toHaveLength(2));
      expect(bodies[1]).toEqual(expect.objectContaining({ driverId: null }));
      await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
    });

    it("says the list is unavailable when the reload after DRIVER_ALREADY_ASSIGNED fails", async () => {
      await start(
        [rejection(400, "DRIVER_ALREADY_ASSIGNED", alreadyAssignedMessage)],
        "Operator",
        [{ status: 200, data: [ana, marko] }, { status: 500 }],
      );
      const panel = await openPanel();
      await fill(panel);
      await userEvent.selectOptions(await pickerOf(panel), "Ilić Ana");

      await save(panel);

      const alerts = await waitFor(() => {
        const texts = within(panel).getAllByRole("alert").map((alert) => alert.textContent);
        expect(texts.join(" ")).toContain(pickerFailureMessage);
        return texts;
      });
      expect(alerts.join(" ")).toContain(alreadyAssignedMessage);
      // Shown once, inside the form messages.
      expect(within(panel).getAllByText(pickerFailureMessage)).toHaveLength(1);
    });

    // A reload in the background could drop the chosen driver while the user looks at it.
    it("does not reload the picker when the window regains focus", async () => {
      const { pickerParams, queryClient } = await start([], "Operator", [
        { status: 200, data: [ana, marko] },
        { status: 200, data: [marko] },
      ]);
      const panel = await openPanel();
      await userEvent.selectOptions(await pickerOf(panel), "Ilić Ana");

      // The query client handles a focus change asynchronously; the async act waits for that work.
      await act(async () => {
        focusManager.setFocused(false);
        focusManager.setFocused(true);
      });

      expect(queryClient.isFetching({ queryKey: ["drivers", "assignable"] })).toBe(0);
      expect(pickerParams).toHaveLength(1);
      expect(field(panel, "Vozač")).toHaveValue("9");
      act(() => {
        focusManager.setFocused(undefined);
      });
    });

    it("treats a connectivity failure as an unknown outcome and marks the vehicle and driver lists stale", async () => {
      const { queryClient } = await start(["network-error"]);
      const panel = await openPanel();
      await fill(panel);
      await userEvent.selectOptions(await pickerOf(panel), "Ilić Ana");

      await save(panel);

      expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
      const vehicleLists = queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
      expect(vehicleLists.length).toBeGreaterThan(0);
      expect(vehicleLists.every((query) => query.state.isInvalidated)).toBe(true);
      expect(driverListsStale(queryClient)).toBe(true);
      expect(field(panel, "Vozač")).toHaveValue("9");
    });

    it("says the list is unavailable when it cannot be loaded, and still saves without a driver", async () => {
      const { bodies } = await start([{ status: 201, data: created }], "Operator", [{ status: 500 }]);
      const panel = await openPanel();

      expect(await within(panel).findByText(pickerFailureMessage)).toHaveClass("alert");
      expect(field(panel, "Vozač")).toBeDisabled();
      await fill(panel);
      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument());
      expect(bodies).toEqual([expect.objectContaining({ driverId: null })]);
      expect(popUpTexts()).toEqual(["Vozilo BG 253-KL je dodato."]);
    });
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

  it("shows the date message beside an invalid date, keeps the text, and sends nothing", async () => {
    const { server } = await start([{ status: 201, data: created }]);
    const panel = await openPanel();
    await fill(panel);
    await userEvent.type(field(panel, "Registracija ističe"), "5/3/2027", { delay: null });
    await userEvent.type(field(panel, "Tehnički pregled"), "31.02.2027", { delay: null });

    await save(panel);

    expect(field(panel, "Registracija ističe")).toHaveValue("5/3/2027");
    expect(field(panel, "Tehnički pregled")).toHaveValue("31.02.2027");
    expect(within(panel).getAllByText(dateMessage)).toHaveLength(2);
    expect(field(panel, "Registracija ističe")).toHaveAttribute("aria-invalid", "true");
    expect(server.calls("post", "/vehicles")).toBe(0);
    expectNoPopUp();
  });

  it("closes the calendar on Escape without closing the panel", async () => {
    await start([]);
    const panel = await openPanel();
    const button = within(panel).getByRole("button", { name: "Izaberi datum: Tehnički pregled" });
    expect(within(panel).getByRole("button", { name: "Izaberi datum: Registracija ističe" })).toBeInTheDocument();
    await userEvent.click(button);
    expect(screen.getByRole("dialog", { name: "Izaberi datum: Tehnički pregled" })).toBeInTheDocument();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("dialog", { name: "Izaberi datum: Tehnički pregled" })).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Novo vozilo" })).toBeInTheDocument();
    expect(button).toHaveFocus();
  });

  it("closes on Escape in a date's text box while its calendar is closed", async () => {
    await start([]);
    const panel = await openPanel();
    await userEvent.click(field(panel, "Registracija ističe"));
    expect(field(panel, "Registracija ističe")).toHaveFocus();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("dialog", { name: "Novo vozilo" })).not.toBeInTheDocument();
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
