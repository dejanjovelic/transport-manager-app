import { act, screen, waitFor, within } from "@testing-library/react";
import { focusManager } from "@tanstack/react-query";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
import type { Vehicle, VehicleList } from "../api/vehicles";
import { renderApp } from "../test/renderApp";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const conflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";
const alreadyAssignedMessage = "Vozač je već dodeljen vozilu NS 101-AB.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.";
const pickerHint = "Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.";
const pickerFailureMessage = "Lista vozača trenutno nije dostupna.";
const genericFailureMessage = "Vozač vozila nije sačuvan. Pokušajte ponovo.";

const dialogTitle = "Dodela vozača";
const noDriver = "— Bez vozača —";

const marko = { id: 7, firstName: "Marko", lastName: "Petrović" };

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
  currentDriver: marko,
  isActive: true,
  deactivation: null,
  version: 4,
};

function driver(id: number, firstName: string, lastName: string, currentVehicle: Driver["currentVehicle"] = null): Driver {
  return { id, firstName, lastName, phoneNumber: null, note: null, currentVehicle, isActive: true, deactivation: null, version: 1 };
}

const ana = driver(9, "Ana", "Ilić");
const jovan = driver(11, "Jovan", "Jović");
const ownDriver = driver(7, "Marko", "Petrović", { id: 1, plate: "BG 253-KL" });

function list(items: Vehicle[]): VehicleList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

function driverList(items: Driver[]): DriverList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

const saved = (overrides: Partial<Vehicle>): Reply => ({ status: 200, data: { ...row, ...overrides } });

interface StartOptions {
  vehicle?: Vehicle;
  /** Each read of the picker gets the next reply in order (the last one repeats). */
  pickerReplies?: (Reply | Promise<Reply>)[];
  reloadReply?: Reply;
}

/** Answers each assignment with the next reply in order (the last one repeats). */
async function start(saveReplies: (Reply | Promise<Reply>)[], options: StartOptions = {}) {
  const vehicle = options.vehicle ?? row;
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Operator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: list([vehicle]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("put /vehicles/1/driver", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  const pickerReplies = [...(options.pickerReplies ?? [{ status: 200, data: [ana, ownDriver] }])];
  const pickerParams: unknown[] = [];
  server.on("get /drivers/assignable", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    pickerParams.push(config.params);
    const next = pickerReplies.length > 1 ? pickerReplies.shift()! : pickerReplies[0];
    return reply(config, await next);
  });
  server.on("get /vehicles/1", (config) => reply(config, options.reloadReply ?? { status: 200, data: vehicle }));
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozila");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByText("BG 253-KL", undefined, { timeout: 10_000 });
  // A driver list page as the driver page would have cached it, to see whether a write marks it stale.
  rendered.queryClient.setQueryData(["drivers", "list", { page: 1 }], driverList([ana, ownDriver]));
  return { server, bodies, pickerParams, ...rendered };
}

async function openDialog(container: HTMLElement = document.body) {
  await userEvent.click(within(container).getByRole("button", { name: "Još" }));
  await userEvent.click(screen.getByRole("menuitem", { name: "Dodeli vozača" }));
  return screen.getByRole("dialog", { name: dialogTitle });
}

/** Waits until the picker has its list: it is enabled only then. */
async function pickerOf(dialog: HTMLElement) {
  const picker = within(dialog).getByLabelText("Vozač");
  await waitFor(() => expect(picker).toBeEnabled());
  return picker;
}

async function choose(dialog: HTMLElement, label: string) {
  await userEvent.selectOptions(await pickerOf(dialog), label);
}

async function save(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

function optionTexts(picker: HTMLElement) {
  return within(picker).getAllByRole("option").map((option) => option.textContent);
}

function driverListsStale(queryClient: ReturnType<typeof renderApp>["queryClient"]) {
  const lists = queryClient.getQueryCache().findAll({ queryKey: ["drivers", "list"] });
  expect(lists.length).toBeGreaterThan(0);
  return lists.every((query) => query.state.isInvalidated);
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("assign vehicle driver dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as a centred dialog from the row's Još menu with the picker, the no-driver option, the hint, and the current driver chosen", async () => {
    const { pickerParams } = await start([saved({})]);

    const dialog = await openDialog();

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon svg.lucide-user-round-cog")).not.toBeNull();
    expect(within(dialog).getByText("BG 253-KL").closest("p")).toHaveTextContent("Registarska oznaka: BG 253-KL");
    expect(within(dialog).getByText(/^Trenutni vozač:/)).toHaveTextContent("Trenutni vozač: Petrović Marko");
    const picker = await pickerOf(dialog);
    expect(optionTexts(picker)).toEqual([noDriver, "Ilić Ana", "Petrović Marko"]);
    expect(picker).toHaveValue("7");
    expect(picker).toHaveAccessibleDescription(pickerHint);
    expect(pickerParams).toEqual([{ vehicleId: 1 }]);
    // Focus moves from Otkaži to the picker once its list is there.
    await waitFor(() => expect(picker).toHaveFocus());
    expect(within(dialog).getAllByRole("button")).toHaveLength(2);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Sačuvaj" })).toBeInTheDocument();
  });

  it("keeps the picker disabled with the current choice while its list loads", async () => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    await start([saved({})], { pickerReplies: [pending] });

    const dialog = await openDialog();

    const picker = within(dialog).getByLabelText("Vozač");
    expect(picker).toBeDisabled();
    expect(optionTexts(picker)).toEqual([noDriver, "Petrović Marko"]);
    expect(picker).toHaveValue("7");
    expect(within(dialog).getByText("Učitavanje vozača...")).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toHaveFocus();

    release({ status: 200, data: [ana, ownDriver] });

    await waitFor(() => expect(picker).toBeEnabled());
    expect(within(dialog).queryByText("Učitavanje vozača...")).not.toBeInTheDocument();
    await waitFor(() => expect(picker).toHaveFocus());
  });

  it("assigns the chosen driver with the row's version, updates the row in place, marks the driver list stale, and shows the pop-up", async () => {
    const vehicle: Vehicle = { ...row, currentDriver: null };
    const { server, bodies, queryClient } = await start(
      [{ status: 200, data: { ...vehicle, currentDriver: { id: 9, firstName: "Ana", lastName: "Ilić" }, version: 5 } }],
      { vehicle, pickerReplies: [{ status: 200, data: [ana, jovan] }] },
    );
    const listReadsBefore = server.calls("get", "/vehicles");
    expect(within(screen.getByRole("table")).getAllByRole("cell")[3]).toHaveTextContent(/^Bez vozača$/);
    const dialog = await openDialog();
    const picker = await pickerOf(dialog);
    expect(picker).toHaveValue("");
    expect(within(dialog).getByText(/^Trenutni vozač:/)).toHaveTextContent(/^Trenutni vozač: nema$/);
    expect(within(dialog).getByText("nema")).toHaveClass("empty-value");
    expect(within(dialog).queryByText("—")).not.toBeInTheDocument();
    // The "no driver" option is a choice, not an empty value: it keeps its dashes and is not italic.
    const noDriverOption = within(picker).getByRole("option", { name: noDriver });
    expect(noDriverOption).not.toHaveClass("empty-value");
    expect(noDriverOption.querySelector(".empty-value")).toBeNull();
    expect(driverListsStale(queryClient)).toBe(false);
    await choose(dialog, "Ilić Ana");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ driverId: 9, version: 4 }]);
    const put = server.adapter.mock.calls.find(([config]) => config.method === "put" && config.url === "/vehicles/1/driver");
    expect(put?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Vozač vozila BG 253-KL je promenjen."]);
    expect(within(screen.getByRole("table")).getAllByRole("cell")[3]).toHaveTextContent("Ilić Ana");
    expect(server.calls("get", "/vehicles")).toBe(listReadsBefore);
    expect(driverListsStale(queryClient)).toBe(true);
    expect(screen.getByRole("button", { name: "Još" })).toHaveFocus();
  });

  it("replaces the driver with the same pop-up", async () => {
    const { bodies } = await start([saved({ currentDriver: { id: 9, firstName: "Ana", lastName: "Ilić" }, version: 5 })]);
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ driverId: 9, version: 4 }]);
    expect(popUpTexts()).toEqual(["Vozač vozila BG 253-KL je promenjen."]);
  });

  it("removes the driver with — Bez vozača —, sends null, and shows the removal pop-up", async () => {
    const { bodies, queryClient } = await start([saved({ currentDriver: null, version: 5 })]);
    const dialog = await openDialog();
    await choose(dialog, noDriver);

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ driverId: null, version: 4 }]);
    expect(popUpTexts()).toEqual(["Vozač je uklonjen sa vozila BG 253-KL."]);
    expect(within(screen.getByRole("table")).getAllByRole("cell")[3]).toHaveTextContent(/^Bez vozača$/);
    expect(driverListsStale(queryClient)).toBe(true);
  });

  it("closes without a pop-up and without marking the driver list stale when the current driver is chosen again", async () => {
    const { bodies, queryClient } = await start([saved({})]);
    const dialog = await openDialog();
    await pickerOf(dialog);

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ driverId: 7, version: 4 }]);
    expectNoPopUp();
    expect(driverListsStale(queryClient)).toBe(false);
  });

  it("closes without a pop-up when — Bez vozača — is saved for a vehicle without a driver", async () => {
    const vehicle: Vehicle = { ...row, currentDriver: null };
    const { bodies } = await start([{ status: 200, data: vehicle }], { vehicle });
    const dialog = await openDialog();
    expect(await pickerOf(dialog)).toHaveValue("");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ driverId: null, version: 4 }]);
    expectNoPopUp();
  });

  // DRIVER_INACTIVE: the driver was deactivated after the picker loaded (docs/DESIGN.md, "Driver picker").
  it.each([
    ["DRIVER_ALREADY_ASSIGNED", alreadyAssignedMessage],
    ["DRIVER_INACTIVE", "Neaktivan vozač se ne može dodeliti vozilu."],
  ])("on %s shows the message, stays open, reloads the picker, and goes back to the current driver", async (code, message) => {
    const { bodies, pickerParams } = await start(
      [rejection(400, code, message), saved({})],
      { pickerReplies: [{ status: 200, data: [ana, ownDriver] }, { status: 200, data: [ownDriver] }] },
    );
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(message);
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    await waitFor(() => expect(pickerParams).toHaveLength(2));
    const picker = within(dialog).getByLabelText("Vozač");
    await waitFor(() => expect(optionTexts(picker)).toEqual([noDriver, "Petrović Marko"]));
    expect(picker).toHaveValue("7");
    expect(bodies).toEqual([{ driverId: 9, version: 4 }]);
    expectNoPopUp();

    // What the picker shows is what the save sends.
    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toEqual({ driverId: 7, version: 4 });
  });

  // A reload in the background could drop the chosen driver while the user looks at it.
  it("does not reload the picker when the window regains focus", async () => {
    const { pickerParams, queryClient } = await start([saved({})], {
      pickerReplies: [{ status: 200, data: [ana, ownDriver] }, { status: 200, data: [ownDriver] }],
    });
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    // The query client handles a focus change asynchronously; the async act waits for that work.
    await act(async () => {
      focusManager.setFocused(false);
      focusManager.setFocused(true);
    });

    expect(queryClient.isFetching({ queryKey: ["drivers", "assignable", 1] })).toBe(0);
    expect(pickerParams).toHaveLength(1);
    expect(optionTexts(within(dialog).getByLabelText("Vozač"))).toEqual([noDriver, "Ilić Ana", "Petrović Marko"]);
    expect(within(dialog).getByLabelText("Vozač")).toHaveValue("9");
    act(() => {
      focusManager.setFocused(undefined);
    });
  });

  // Not to `— Bez vozača —`: saving that would remove the vehicle's driver.
  it("on DRIVER_ALREADY_ASSIGNED goes back to the current driver before the reload answers, and stays there when the reload fails", async () => {
    let answerReload!: (reply: Reply) => void;
    const reload = new Promise<Reply>((resolve) => {
      answerReload = resolve;
    });
    const { bodies, pickerParams } = await start(
      [rejection(400, "DRIVER_ALREADY_ASSIGNED", alreadyAssignedMessage), saved({})],
      { pickerReplies: [{ status: 200, data: [ana, ownDriver] }, reload] },
    );
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    // The reload has been sent but not answered: the choice is already back to the current driver.
    await waitFor(() => expect(pickerParams).toHaveLength(2));
    const picker = within(dialog).getByLabelText("Vozač");
    expect(picker).toHaveValue("7");
    answerReload({ status: 500 });
    await within(dialog).findByText(pickerFailureMessage);
    expect(picker).toBeDisabled();
    expect(picker).toHaveValue("7");

    // What the picker shows is what the save sends: the current driver, not a removal.
    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toEqual({ driverId: 7, version: 4 });
  });

  it("after a 409 shows the conflict message, reloads the vehicle and the picker, and resets the choice to the reloaded driver and version", async () => {
    const reloaded: Vehicle = { ...row, currentDriver: { id: 11, firstName: "Jovan", lastName: "Jović" }, version: 6 };
    const ownJovan = driver(11, "Jovan", "Jović", { id: 1, plate: "BG 253-KL" });
    const { server, bodies, pickerParams } = await start(
      [rejection(409, "VEHICLE_VERSION_CONFLICT", conflictMessage), saved({ currentDriver: null, version: 7 })],
      {
        reloadReply: { status: 200, data: reloaded },
        pickerReplies: [{ status: 200, data: [ana, ownDriver] }, { status: 200, data: [ana, ownJovan] }],
      },
    );
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(server.calls("get", "/vehicles/1")).toBe(1);
    await waitFor(() => expect(pickerParams).toHaveLength(2));
    const picker = within(dialog).getByLabelText("Vozač");
    await waitFor(() => expect(optionTexts(picker)).toEqual([noDriver, "Ilić Ana", "Jović Jovan"]));
    expect(picker).toHaveValue("11");
    expect(within(dialog).getByText(/^Trenutni vozač:/)).toHaveTextContent("Trenutni vozač: Jović Jovan");
    // The page behind the open dialog is hidden from assistive technology, hence `hidden`.
    expect(within(screen.getByRole("table", { hidden: true })).getByText("Jović Jovan")).toBeInTheDocument();
    expectNoPopUp();

    await choose(dialog, noDriver);
    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies[1]).toEqual({ driverId: null, version: 6 });
    expect(popUpTexts()).toEqual(["Vozač je uklonjen sa vozila BG 253-KL."]);
  });

  it("treats a connectivity failure as an unknown outcome and marks both lists stale", async () => {
    const { server, queryClient } = await start(["network-error"]);
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    const vehicleLists = queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
    expect(vehicleLists.length).toBeGreaterThan(0);
    expect(vehicleLists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(driverListsStale(queryClient)).toBe(true);
    expect(server.calls("put", "/vehicles/1/driver")).toBe(1);
    expect(within(dialog).getByLabelText("Vozač")).toHaveValue("9");
  });

  it("shows other failures as the general message and DRIVER_NOT_FOUND as its own message", async () => {
    await start([{ status: 403 }, rejection(404, "DRIVER_NOT_FOUND", "Vozač nije pronađen.")]);
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

    await save(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailureMessage);

    await save(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vozač nije pronađen.");
    expectNoPopUp();
  });

  it("says the picker list is unavailable when it cannot be loaded", async () => {
    await start([saved({})], { pickerReplies: [{ status: 500 }] });

    const dialog = await openDialog();

    expect(await within(dialog).findByText(pickerFailureMessage)).toHaveClass("alert");
    expect(within(dialog).getByLabelText("Vozač")).toBeDisabled();
  });

  it("cannot be closed or confirmed again while the request is in flight", async () => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    const { bodies } = await start([pending]);
    const dialog = await openDialog();
    await choose(dialog, "Ilić Ana");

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

    release(saved({ currentDriver: { id: 9, firstName: "Ana", lastName: "Ilić" }, version: 5 }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Vozač vozila BG 253-KL je promenjen."]);
  });

  describe("on a narrow screen", () => {
    it("opens from the Još menu at the bottom of the card and updates the card in place", async () => {
      setScreen("narrow");
      await start([saved({ currentDriver: { id: 9, firstName: "Ana", lastName: "Ilić" }, version: 5 })]);
      const card = screen.getByRole("heading", { name: "BG 253-KL" }).closest("li")!;
      const actions = card.querySelector<HTMLElement>(".record-card__actions")!;

      const dialog = await openDialog(actions);
      await choose(dialog, "Ilić Ana");
      await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(popUpTexts()).toEqual(["Vozač vozila BG 253-KL je promenjen."]));
      const updatedCard = screen.getByRole("heading", { name: "BG 253-KL" }).closest("li")!;
      expect(within(updatedCard).getByText("Ilić Ana")).toBeInTheDocument();
    });
  });
});
