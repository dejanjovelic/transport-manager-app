import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Client } from "../api/clients";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { renderApp } from "../test/renderApp";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const nameMessage = "Naziv je obavezan i može imati najviše 200 karaktera.";
const cityMessage = "Grad je obavezan i može imati najviše 100 karaktera.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const conflictMessage = "Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje klijenta u listi pre ponovnog pokušaja.";
const rememberedHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje klijenta u listi.";
const loadFailureMessage = "Podaci klijenta trenutno nisu dostupni.";
const genericFailureMessage = "Podaci klijenta nisu sačuvani. Pokušajte ponovo.";

const panelTitle = "Izmena podataka klijenta Bor Trans";
const row: Client = { id: 1, name: "Bor Trans", city: "Bor", taxNumber: "111", isActive: true, version: 4 };
const other: Client = { id: 2, name: "Metalac", city: "Beograd", taxNumber: "100123456", isActive: true, version: 9 };

const saved = (overrides: Partial<Client>): Reply => ({ status: 200, data: { ...row, ...overrides } });
const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });
const conflict = rejection(409, "CLIENT_VERSION_CONFLICT", conflictMessage);

/**
 * Answers each save with the next reply in order (the last one repeats) and each read of the
 * client with `reloadReply`.
 */
async function start(saveReplies: (Reply | Promise<Reply>)[], reloadReply: Reply = { status: 200, data: row }) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Operator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /clients", (config) =>
    reply(config, { status: 200, data: { items: [row, other], page: 1, pageSize: 25, totalCount: 2, totalPages: 1 } }),
  );
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("put /clients/1", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  server.on("get /clients/1", (config) => reply(config, reloadReply));
  api.defaults.adapter = server.adapter;
  const { queryClient } = renderApp("/klijenti");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByText("Bor Trans", undefined, { timeout: 10_000 });
  return { server, bodies, queryClient };
}

async function openPanel(name = "Bor Trans") {
  await userEvent.click(screen.getByRole("button", { name: `Izmeni podatke klijenta ${name}` }));
  return screen.getByRole("dialog", { name: `Izmena podataka klijenta ${name}` });
}

/** Replaces a field's value by pasting, which is much faster than typing long texts. */
async function paste(panel: HTMLElement, label: string, text: string) {
  const field = within(panel).getByLabelText(label);
  await userEvent.clear(field);
  await userEvent.click(field);
  await userEvent.paste(text);
}

const pressSave = (panel: HTMLElement) => userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

async function save(panel: HTMLElement) {
  await pressSave(panel);
  await waitFor(() => expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const closed = () => waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
const errorUnder = (panel: HTMLElement, label: string) => within(panel).getByLabelText(label).nextElementSibling;
const fieldValues = (panel: HTMLElement) =>
  ["Naziv", "Grad", "PIB"].map((label) => within(panel).getByLabelText<HTMLInputElement>(label).value);

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("edit client panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as the side panel filled from the row with focus in Naziv, and Otkaži discards the input", async () => {
    const { server } = await start([]);

    let panel = await openPanel();
    expect(panel).toHaveClass("dialog--panel");
    expect(within(panel).getByLabelText("Naziv")).toHaveFocus();
    expect(fieldValues(panel)).toEqual(["Bor Trans", "Bor", "111"]);
    await paste(panel, "Naziv", "Drugo ime");
    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Izmeni podatke klijenta Bor Trans" })).toHaveFocus();
    panel = await openPanel();
    expect(fieldValues(panel)).toEqual(["Bor Trans", "Bor", "111"]);
    // Filled from the row: opening reads nothing.
    expect(server.calls("get", "/clients/1")).toBe(0);
    expect(server.calls("put", "/clients/1")).toBe(0);
  });

  it("sends the values with the row's version and the anti-forgery header, closes, and updates only that row in place", async () => {
    const { server, bodies } = await start([saved({ name: "Šabac Trans", city: "Šabac", taxNumber: "222", version: 5 })]);
    const listReadsBefore = server.calls("get", "/clients");
    const panel = await openPanel();
    await paste(panel, "Naziv", " Šabac  Trans ");
    await paste(panel, "Grad", "Šabac");
    await paste(panel, "PIB", "222");

    await pressSave(panel);

    await closed();
    expect(bodies).toEqual([{ name: " Šabac  Trans ", city: "Šabac", taxNumber: "222", version: 4 }]);
    const put = server.adapter.mock.calls.find(([config]) => config.method === "put");
    expect(put?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Podaci klijenta Šabac Trans su sačuvani."]);
    const rows = screen.getAllByRole("row").slice(1);
    expect(rows.map((item) => within(item).getAllByRole("cell").slice(0, 3).map((cell) => cell.textContent))).toEqual([
      ["Šabac Trans", "Šabac", "222"],
      ["Metalac", "Beograd", "100123456"],
    ]);
    // The row stays in the view: the list is not read again.
    expect(server.calls("get", "/clients")).toBe(listReadsBefore);

    // The next open starts from the updated row, with its new version.
    await pressSave(await openPanel("Šabac Trans"));
    await waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies[1]).toMatchObject({ name: "Šabac Trans", version: 5 });
  });

  it("shows the pop-up also after a save that changed nothing", async () => {
    await start([saved({})]);

    await pressSave(await openPanel());

    await closed();
    expect(popUpTexts()).toEqual(["Podaci klijenta Bor Trans su sačuvani."]);
  });

  it("checks the fields before sending", async () => {
    const { server } = await start([]);
    const panel = await openPanel();
    await paste(panel, "Naziv", "N".repeat(201));

    await save(panel);

    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(server.calls("put", "/clients/1")).toBe(0);
  });

  it("shows the server's field errors beside their fields", async () => {
    await start([{ status: 400, data: { title: "Validation", status: 400, errors: { city: [cityMessage] } } }]);
    const panel = await openPanel();

    await save(panel);

    expect(errorUnder(panel, "Grad")).toHaveTextContent(cityMessage);
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expectNoPopUp();
  });

  it.each([
    ["CLIENT_NAME_TAKEN", "Klijent Metalac već postoji.", "Naziv", "PIB"],
    ["CLIENT_TAX_NUMBER_TAKEN", "Klijent sa PIB-om 100123456 već postoji: Metalac.", "PIB", "Naziv"],
  ])("shows %s only beside its field and keeps the input", async (code, message, label, otherLabel) => {
    await start([rejection(400, code, message)]);
    const panel = await openPanel();
    await paste(panel, "Naziv", "Metalac");

    await save(panel);

    expect(errorUnder(panel, label)).toHaveTextContent(message);
    expect(within(panel).getByLabelText(label)).toHaveAttribute("aria-invalid", "true");
    expect(within(panel).getByLabelText(otherLabel)).toHaveAttribute("aria-invalid", "false");
    expect(within(panel).getAllByText(message)).toHaveLength(1);
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expect(fieldValues(panel)).toEqual(["Metalac", "Bor", "111"]);
    expectNoPopUp();
  });

  it("after a 409 shows the message and replaces the typed values, the title, the row, and the version with the reloaded client", async () => {
    const reloaded: Client = { ...row, name: "Bor Prevoz", city: "Niš", taxNumber: "333", version: 6 };
    const { server, bodies } = await start([conflict, saved({ ...reloaded, version: 7 })], { status: 200, data: reloaded });
    const panel = await openPanel();
    await paste(panel, "Naziv", "Moj naziv");

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(conflictMessage);
    expect(within(panel).getByRole("alert")).not.toHaveTextContent(rememberedHint);
    expect(server.calls("get", "/clients/1")).toBe(1);
    expect(fieldValues(panel)).toEqual(["Bor Prevoz", "Niš", "333"]);
    expect(within(panel).getByRole("heading", { name: "Izmena podataka klijenta Bor Prevoz" })).toBeInTheDocument();
    // The page behind the open panel is hidden from assistive technology, hence `hidden`.
    expect(screen.getByRole("cell", { name: "Bor Prevoz", hidden: true })).toBeInTheDocument();
    expectNoPopUp();

    await pressSave(panel);

    await closed();
    expect(bodies[1]).toEqual({ name: "Bor Prevoz", city: "Niš", taxNumber: "333", version: 6 });
  });

  it("keeps the typed values and reports it when the reload after a 409 fails", async () => {
    await start([conflict], { status: 500 });
    const panel = await openPanel();
    await paste(panel, "Naziv", "Moj naziv");

    await save(panel);

    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(loadFailureMessage);
    expect(fieldValues(panel)).toEqual(["Moj naziv", "Bor", "111"]);
  });

  it("treats a lost connection as an unknown outcome, resends nothing, and adds the hint when the next save gets a 409", async () => {
    const { server, queryClient } = await start(["network-error", conflict]);
    const panel = await openPanel();
    await paste(panel, "Naziv", "Moj naziv");

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(fieldValues(panel)).toEqual(["Moj naziv", "Bor", "111"]);
    expect(server.calls("put", "/clients/1")).toBe(1);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["clients", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);

    await save(panel);

    const alert = within(panel).getByRole("alert");
    expect(alert).toHaveTextContent(conflictMessage);
    expect(alert).toHaveTextContent(rememberedHint);
    expect(alert).not.toHaveTextContent(unknownOutcomeMessage);
    expect(server.calls("put", "/clients/1")).toBe(2);
    expectNoPopUp();
  });

  it("keeps the input on DATABASE_BUSY, on CLIENT_NOT_FOUND, and on a reply without a message", async () => {
    await start([
      rejection(503, "DATABASE_BUSY", busyMessage),
      rejection(404, "CLIENT_NOT_FOUND", "Klijent nije pronađen."),
      { status: 403 },
    ]);
    const panel = await openPanel();
    await paste(panel, "Naziv", "Moj naziv");

    for (const message of [busyMessage, "Klijent nije pronađen.", genericFailureMessage]) {
      await save(panel);
      expect(within(panel).getByRole("alert")).toHaveTextContent(message);
      expect(fieldValues(panel)).toEqual(["Moj naziv", "Bor", "111"]);
    }
    expectNoPopUp();
  });

  it("cannot be closed or confirmed again while a save is in flight", async () => {
    let release: (value: Reply) => void = () => undefined;
    const { bodies } = await start([new Promise<Reply>((resolve) => { release = resolve; })]);
    const panel = await openPanel();

    await pressSave(panel);

    await waitFor(() => expect(bodies).toHaveLength(1));
    expect(within(panel).getByRole("button", { name: "Čuvanje…" })).toBeDisabled();
    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(panel).getByRole("button", { name: "Zatvori" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: panelTitle })).toBeInTheDocument();

    release(saved({}));
    await closed();
    expect(bodies).toHaveLength(1);
  });

  it("opens from the card on a narrow screen and shows the new data on the card", async () => {
    setScreen("narrow");
    await start([saved({ name: "Bor Prevoz", city: "Niš", version: 5 })]);

    await pressSave(await openPanel());

    await closed();
    const card = screen.getByRole("heading", { name: "Bor Prevoz", level: 2 }).closest<HTMLElement>(".record-card")!;
    expect(within(card).getAllByRole("definition").map((value) => value.textContent)).toEqual(["Niš", "111"]);
    expect(within(card).getByRole("button", { name: "Izmeni podatke klijenta Bor Prevoz" })).toBeInTheDocument();
  });
});
