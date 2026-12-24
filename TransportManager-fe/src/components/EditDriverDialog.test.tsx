import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
import { renderApp } from "../test/renderApp";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const lastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
const noteMessage = "Napomena može imati najviše 1000 karaktera.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const conflictMessage = "Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozača u listi.";
const loadFailureMessage = "Podaci vozača trenutno nisu dostupni.";
const genericFailureMessage = "Podaci vozača nisu sačuvani. Pokušajte ponovo.";

const panelTitle = "Izmena podataka vozača Petrović Marko";

const row: Driver = {
  id: 1,
  firstName: "Marko",
  lastName: "Petrović",
  phoneNumber: "064 123 4567",
  note: "Vozi kamion.",
  currentVehicle: null,
  isActive: true,
  deactivation: null,
  version: 4,
};

function list(items: Driver[]): DriverList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

/**
 * Answers each save with the next reply in order (the last one repeats) and each read of the
 * driver with `reloadReply`.
 */
async function start(saveReplies: (Reply | Promise<Reply>)[], options: { role?: string; reloadReply?: Reply } = {}) {
  const server = createSessionServer();
  const role = options.role ?? "Operator";
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /drivers", (config) => reply(config, { status: 200, data: list([row]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("put /drivers/1", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  server.on("get /drivers/1", (config) => reply(config, options.reloadReply ?? { status: 200, data: row }));
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozaci");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByText("Petrović Marko", undefined, { timeout: 10_000 });
  return { server, bodies, ...rendered };
}

async function openPanel(title = panelTitle) {
  await userEvent.click(screen.getByRole("button", { name: /^Izmeni podatke vozača / }));
  return screen.getByRole("dialog", { name: title });
}

/** Replaces a field's value by pasting, which is much faster than typing long texts. */
async function paste(field: HTMLElement, text: string) {
  await userEvent.clear(field);
  await userEvent.click(field);
  await userEvent.paste(text);
}

async function save(panel: HTMLElement) {
  await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const saved = (overrides: Partial<Driver>): Reply => ({ status: 200, data: { ...row, ...overrides } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("edit driver panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  // Since vehicles-and-drivers Slice 13 the administrator also has Još, holding Deaktiviraj; an
  // operator has no item in it, so no Još button.
  it.each(["Operator", "Administrator"])("shows Izmeni on the row to an %s", async (role) => {
    await start([], { role });

    const cells = within(screen.getByRole("row", { name: /Petrović Marko/ })).getAllByRole("cell");
    expect(within(cells[cells.length - 1]).getByRole("button", { name: "Izmeni podatke vozača Petrović Marko" })).toHaveTextContent(/^Izmeni$/);
    if (role === "Administrator") {
      expect(within(cells[cells.length - 1]).getByRole("button", { name: "Još" })).toBeInTheDocument();
    } else {
      expect(screen.queryByRole("button", { name: /Još/ })).not.toBeInTheDocument();
    }
  });

  it("opens as the side panel titled with the driver, prefilled from the row, with focus in Ime", async () => {
    const { server } = await start([]);

    const panel = await openPanel();

    expect(panel).toHaveClass("dialog--panel");
    expect(within(panel).getByRole("heading", { name: panelTitle })).toBeInTheDocument();
    expect(within(panel).getByLabelText("Ime")).toHaveFocus();
    expect(within(panel).getByLabelText("Ime")).toHaveValue("Marko");
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Petrović");
    expect(within(panel).getByLabelText("Broj telefona")).toHaveValue("064 123 4567");
    expect(within(panel).getByLabelText("Napomena")).toHaveValue("Vozi kamion.");
    expect(within(panel).getByRole("button", { name: "Zatvori" })).toBeInTheDocument();
    // Prefilled from the row: opening reads nothing.
    expect(server.calls("get", "/drivers/1")).toBe(0);
  });

  it("closes on Otkaži, discards the typed input, and opens again with the row's values", async () => {
    const { server } = await start([]);
    let panel = await openPanel();
    await paste(within(panel).getByLabelText("Prezime"), "Jović");

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    panel = await openPanel();
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Petrović");
    expect(server.calls("put", "/drivers/1")).toBe(0);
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
    expect(popUpTexts()).toEqual(["Podaci vozača Petrović Marko su sačuvani."]);
  });

  it("sends the values with the row's version and the anti-forgery header, closes, updates the row in place, and shows the pop-up", async () => {
    const { server, bodies } = await start([
      saved({ firstName: "Jovan", lastName: "Jović", phoneNumber: null, note: null, version: 5 }),
    ]);
    const listReadsBefore = server.calls("get", "/drivers");
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Ime"), "Jovan");
    await paste(within(panel).getByLabelText("Prezime"), "Jović");
    await userEvent.clear(within(panel).getByLabelText("Broj telefona"));
    await userEvent.clear(within(panel).getByLabelText("Napomena"));

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ firstName: "Jovan", lastName: "Jović", phoneNumber: "", note: "", version: 4 }]);
    const put = server.adapter.mock.calls.find(([config]) => config.method === "put" && config.url === "/drivers/1");
    expect(put?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Podaci vozača Jović Jovan su sačuvani."]);
    // The row shows the reply at once and stays in the view: the list is not read again.
    expect(screen.getByRole("cell", { name: "Jović Jovan" })).toBeInTheDocument();
    expect(screen.queryByText("Petrović Marko")).not.toBeInTheDocument();
    expect(screen.queryByText("064 123 4567")).not.toBeInTheDocument();
    expect(server.calls("get", "/drivers")).toBe(listReadsBefore);

    // The next open starts from the updated row, with its new version.
    const reopened = await openPanel("Izmena podataka vozača Jović Jovan");
    await userEvent.click(within(reopened).getByRole("button", { name: "Sačuvaj" }));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toMatchObject({ version: 5 });
  });

  // The vehicle list shows each vehicle's driver by name (vehicles-and-drivers Slice 08).
  it("marks the vehicle list stale after a successful save, and not after a failed one", async () => {
    const { queryClient } = await start([
      { status: 400, data: { code: "DRIVER_NOT_FOUND", message: "Vozač nije pronađen." } },
      saved({ lastName: "Marković", version: 5 }),
    ]);
    queryClient.setQueryData(["vehicles", "list", { page: 1 }], { items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0 });
    const vehicleLists = () => queryClient.getQueryCache().findAll({ queryKey: ["vehicles", "list"] });
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Prezime"), "Marković");

    await save(panel);
    expect(vehicleLists().every((query) => query.state.isInvalidated)).toBe(false);

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(vehicleLists()).toHaveLength(1);
    expect(vehicleLists().every((query) => query.state.isInvalidated)).toBe(true);
  });

  it("shows the pop-up also after a save that changed nothing, named from the reply", async () => {
    // The server's no-op: the same driver with the same version.
    const { bodies } = await start([saved({})]);
    const panel = await openPanel();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([
      { firstName: "Marko", lastName: "Petrović", phoneNumber: "064 123 4567", note: "Vozi kamion.", version: 4 },
    ]);
    expect(popUpTexts()).toEqual(["Podaci vozača Petrović Marko su sačuvani."]);
  });

  it("after a 409 shows the conflict message and replaces the typed values and version with the reloaded driver", async () => {
    const reloaded: Driver = { ...row, firstName: "Petar", note: "Novi kombi.", phoneNumber: null, version: 6 };
    const { server, bodies } = await start(
      [rejection(409, "DRIVER_VERSION_CONFLICT", conflictMessage), saved({ ...reloaded, version: 7 })],
      { reloadReply: { status: 200, data: reloaded } },
    );
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Prezime"), "Jović");

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(within(panel).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("get", "/drivers/1")).toBe(1);
    expect(within(panel).getByLabelText("Ime")).toHaveValue("Petar");
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Petrović");
    expect(within(panel).getByLabelText("Broj telefona")).toHaveValue("");
    expect(within(panel).getByLabelText("Napomena")).toHaveValue("Novi kombi.");
    expect(within(panel).getByRole("heading", { name: "Izmena podataka vozača Petrović Petar" })).toBeInTheDocument();
    // The page behind the open panel is hidden from assistive technology, hence `hidden`.
    expect(screen.getByRole("cell", { name: "Petrović Petar", hidden: true })).toBeInTheDocument();
    expectNoPopUp();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies[1]).toEqual({ firstName: "Petar", lastName: "Petrović", phoneNumber: "", note: "Novi kombi.", version: 6 });
  });

  it("keeps the typed values and reports it when the reload after a 409 fails", async () => {
    await start([rejection(409, "DRIVER_VERSION_CONFLICT", conflictMessage)], { reloadReply: { status: 500 } });
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Prezime"), "Jović");

    await save(panel);

    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(loadFailureMessage);
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Jović");
  });

  it("after a connectivity failure, adds the remembered-outcome hint to a 409 from the saved-again attempt", async () => {
    const { server } = await start(["network-error", rejection(409, "DRIVER_VERSION_CONFLICT", conflictMessage)]);
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Prezime"), "Jović");

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Jović");
    expect(server.calls("put", "/drivers/1")).toBe(1);

    await save(panel);

    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
    expect(server.calls("put", "/drivers/1")).toBe(2);
    expectNoPopUp();
  });

  it("treats a connectivity failure as an unknown outcome, marks the driver list stale, and resends nothing", async () => {
    const { server, queryClient } = await start(["network-error"]);
    const panel = await openPanel();

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["drivers", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("put", "/drivers/1")).toBe(1);
    expectNoPopUp();
  });

  it("shows field errors from the server beside their fields and keeps the panel open", async () => {
    await start([
      {
        status: 400,
        data: { title: "Validation", status: 400, errors: { lastName: [lastNameMessage], note: [noteMessage] } },
      },
    ]);
    const panel = await openPanel();

    await save(panel);

    expect(within(panel).getByText(lastNameMessage)).toBeInTheDocument();
    expect(within(panel).getByText(noteMessage)).toBeInTheDocument();
    expect(within(panel).getByLabelText("Prezime")).toHaveAttribute("aria-invalid", "true");
    expectNoPopUp();
  });

  it("keeps the input on DATABASE_BUSY and shows a reply without a message as the general failure", async () => {
    await start([rejection(503, "DATABASE_BUSY", busyMessage), { status: 403 }]);
    const panel = await openPanel();
    await paste(within(panel).getByLabelText("Prezime"), "Jović");

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Jović");

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expectNoPopUp();
  });

  it("shows DRIVER_NOT_FOUND in the panel and keeps it open", async () => {
    await start([rejection(404, "DRIVER_NOT_FOUND", "Vozač nije pronađen.")]);
    const panel = await openPanel();

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent("Vozač nije pronađen.");
    expect(screen.getByRole("dialog", { name: panelTitle })).toBeInTheDocument();
  });

  describe("on a narrow screen", () => {
    it("opens the prefilled panel from Izmeni at the bottom of the card", async () => {
      setScreen("narrow");
      await start([saved({ lastName: "Jović", version: 5 })]);
      const card = screen.getByRole("heading", { name: "Petrović Marko" }).closest("li")!;
      const actions = card.querySelector<HTMLElement>(".record-card__actions")!;

      await userEvent.click(within(actions).getByRole("button", { name: "Izmeni podatke vozača Petrović Marko" }));

      const panel = screen.getByRole("dialog", { name: panelTitle });
      expect(within(panel).getByLabelText("Prezime")).toHaveValue("Petrović");
      expect(within(panel).getByLabelText("Napomena")).toHaveValue("Vozi kamion.");
      expect(within(card).queryByRole("button", { name: /Još/ })).not.toBeInTheDocument();

      await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

      await waitFor(() => expect(popUpTexts()).toEqual(["Podaci vozača Jović Marko su sačuvani."]));
      expect(screen.getByRole("heading", { name: "Jović Marko" })).toBeInTheDocument();
    });
  });
});
