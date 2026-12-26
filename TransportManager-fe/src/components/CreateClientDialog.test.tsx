import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Client } from "../api/clients";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const nameMessage = "Naziv je obavezan i može imati najviše 200 karaktera.";
const cityMessage = "Grad je obavezan i može imati najviše 100 karaktera.";
const taxNumberMessage =
  "PIB je obavezan, mora imati od 2 do 30 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znakove - . / i mora imati bar jednu cifru.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje klijenta u listi pre ponovnog pokušaja.";
const rememberedHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje klijenta u listi.";
const genericFailureMessage = "Klijent nije sačuvan. Pokušajte ponovo.";

const existing: Client = { id: 1, name: "Bor Trans", city: "Bor", taxNumber: "111", isActive: true, version: 1 };
const created: Client = { id: 2, name: "Metalac", city: "Beograd", taxNumber: "100123456", isActive: true, version: 1 };

/** Answers each create with the next reply in order; the last one repeats. */
async function openPanel(...createReplies: Reply[]) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Operator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /clients", (config) =>
    reply(config, { status: 200, data: { items: [existing], page: 1, pageSize: 25, totalCount: 1, totalPages: 1 } }),
  );
  const replies = [...createReplies];
  const bodies: unknown[] = [];
  server.on("post /clients", (config: InternalAxiosRequestConfig) => {
    bodies.push(JSON.parse(config.data as string));
    return reply(config, replies.length > 1 ? replies.shift()! : replies[0]);
  });
  api.defaults.adapter = server.adapter;
  const { queryClient } = renderApp("/klijenti");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("cell", { name: "Bor Trans" }, { timeout: 10_000 });
  await userEvent.click(screen.getByRole("button", { name: "Novi klijent" }));
  return { server, bodies, queryClient, panel: screen.getByRole("dialog", { name: "Novi klijent" }) };
}

/** Replaces a field's value by pasting, which is much faster than typing long texts. */
async function paste(panel: HTMLElement, label: string, text: string) {
  const field = within(panel).getByLabelText(label);
  await userEvent.clear(field);
  await userEvent.click(field);
  await userEvent.paste(text);
}

async function fill(panel: HTMLElement) {
  await paste(panel, "Naziv", "Metalac");
  await paste(panel, "Grad", "Beograd");
  await paste(panel, "PIB", "100123456");
}

const pressSave = (panel: HTMLElement) => userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

async function save(panel: HTMLElement) {
  await pressSave(panel);
  await waitFor(() => expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const errorUnder = (panel: HTMLElement, label: string) => within(panel).getByLabelText(label).nextElementSibling;
const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("create client panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as the side panel with the fields in column order and focus in Naziv, and Otkaži discards the input", async () => {
    const { server, panel } = await openPanel();

    expect(panel).toHaveClass("dialog--panel");
    expect(within(panel).getAllByRole("textbox").map((field) => (field as HTMLInputElement).labels![0].textContent)).toEqual([
      "Naziv",
      "Grad",
      "PIB",
    ]);
    expect(within(panel).getByLabelText("Naziv")).toHaveFocus();
    await fill(panel);
    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    const button = screen.getByRole("button", { name: "Novi klijent" });
    expect(button).toHaveFocus();
    await userEvent.click(button);
    expect(within(screen.getByRole("dialog")).getByLabelText("Naziv")).toHaveValue("");
    expect(server.calls("post", "/clients")).toBe(0);
  });

  it("sends the form with the anti-forgery header, closes, shows the stored name, and reads the list again", async () => {
    const { server, bodies, panel } = await openPanel({ status: 201, data: { ...created, name: "Metalac Trans" } });
    await fill(panel);
    await paste(panel, "Naziv", " Metalac   Trans ");

    await pressSave(panel);

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ name: " Metalac   Trans ", city: "Beograd", taxNumber: "100123456" }]);
    const post = server.adapter.mock.calls.find(([config]) => config.method === "post" && config.url === "/clients");
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Klijent Metalac Trans je dodat."]);
    await waitFor(() => expect(server.calls("get", "/clients")).toBe(2));
  });

  it("shows the message of every empty or too long field before sending", async () => {
    const { server, panel } = await openPanel();

    await save(panel);
    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(errorUnder(panel, "Grad")).toHaveTextContent(cityMessage);
    expect(errorUnder(panel, "PIB")).toHaveTextContent(taxNumberMessage);

    await paste(panel, "Naziv", "N".repeat(201));
    await paste(panel, "Grad", "G".repeat(101));
    await paste(panel, "PIB", "1".repeat(31));
    await save(panel);
    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(errorUnder(panel, "Grad")).toHaveTextContent(cityMessage);
    expect(errorUnder(panel, "PIB")).toHaveTextContent(taxNumberMessage);
    expect(server.calls("post", "/clients")).toBe(0);
    expectNoPopUp();
  });

  it("accepts values exactly at their limits, counted after normalization", async () => {
    const { bodies, panel } = await openPanel({ status: 201, data: created });
    const name = "N".repeat(100) + "  " + "M".repeat(99);
    const city = "G".repeat(50) + "  " + "H".repeat(49);
    const taxNumber = ` ${"1".repeat(30)} `;
    await paste(panel, "Naziv", name);
    await paste(panel, "Grad", city);
    await paste(panel, "PIB", taxNumber);

    await pressSave(panel);

    await waitFor(() => expect(bodies).toEqual([{ name, city, taxNumber }]));
  });

  it("shows the server's field errors beside their fields", async () => {
    const { panel } = await openPanel({
      status: 400,
      data: { errors: { name: [nameMessage], city: [cityMessage], taxNumber: [taxNumberMessage] } },
    });
    await fill(panel);

    await save(panel);

    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(errorUnder(panel, "Grad")).toHaveTextContent(cityMessage);
    expect(errorUnder(panel, "PIB")).toHaveTextContent(taxNumberMessage);
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
  });

  it.each([
    ["CLIENT_NAME_TAKEN", "Naziv", "PIB", "Klijent Metalac već postoji."],
    ["CLIENT_TAX_NUMBER_TAKEN", "PIB", "Naziv", "Klijent sa PIB-om 100123456 već postoji: Metalac."],
  ])("shows %s under %s and keeps the input", async (code, label, otherLabel, message) => {
    const { panel } = await openPanel(rejection(400, code, message));
    await fill(panel);

    await save(panel);

    expect(errorUnder(panel, label)).toHaveTextContent(message);
    expect(within(panel).getByLabelText(label)).toHaveAttribute("aria-invalid", "true");
    expect(within(panel).getByLabelText(otherLabel)).toHaveAttribute("aria-invalid", "false");
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expect(within(panel).getByLabelText("Naziv")).toHaveValue("Metalac");
    expectNoPopUp();
  });

  it("treats a lost connection as an unknown outcome and adds the hint when the next save finds the tax number taken", async () => {
    const takenMessage = "Klijent sa PIB-om 100123456 već postoji: Metalac.";
    const { server, queryClient, panel } = await openPanel("network-error", rejection(400, "CLIENT_TAX_NUMBER_TAKEN", takenMessage));
    await fill(panel);

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(server.calls("post", "/clients")).toBe(1);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["clients", "list"] });
    expect(lists.map((query) => query.state.isInvalidated)).toEqual([true]);

    await save(panel);
    expect(errorUnder(panel, "PIB")).toHaveTextContent(takenMessage);
    expect(within(panel).getByRole("alert")).toHaveTextContent(rememberedHint);
  });

  it("keeps the panel open on DATABASE_BUSY and on a reply without a message, then saves by hand", async () => {
    const { server, panel } = await openPanel(rejection(503, "DATABASE_BUSY", busyMessage), { status: 403 }, { status: 201, data: created });
    await fill(panel);

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(busyMessage);
    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expect(within(panel).getByLabelText("PIB")).toHaveValue("100123456");
    expectNoPopUp();

    await pressSave(panel);
    await waitFor(() => expect(popUpTexts()).toEqual(["Klijent Metalac je dodat."]));
    expect(server.calls("post", "/clients")).toBe(3);
  });

  it("cannot be closed while a save is in flight", async () => {
    const { server, panel } = await openPanel({ status: 201, data: created });
    await fill(panel);
    server.state.latencyMs = 200;

    await pressSave(panel);

    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: "Novi klijent" })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });
});
