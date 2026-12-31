import { focusManager } from "@tanstack/react-query";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { City } from "../api/cities";
import type { Country } from "../api/countries";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const nameMessage = "Naziv je obavezan i može imati najviše 100 karaktera.";
const postalCodeMessage =
  "Poštanski broj je obavezan, može imati najviše 12 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znak - i mora imati bar jednu cifru.";
const countryMessage = "Izaberite državu.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje grada u listi pre ponovnog pokušaja.";
const rememberedHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje grada u listi.";
const genericFailureMessage = "Grad nije sačuvan. Pokušajte ponovo.";
const takenMessage = "Grad Bor (19210, Srbija) već postoji.";
const countriesFailureMessage = "Lista država trenutno nije dostupna.";

const czechia: Country = { id: 9, name: "Češka", code: "CZ" };
const serbia: Country = { id: 40, name: "Srbija", code: "RS" };
const spain: Country = { id: 41, name: "Španija", code: "ES" };
const loaded: Reply = { status: 200, data: [czechia, serbia, spain] };

const existing: City = { id: 1, name: "Prag", postalCode: "110 00", country: czechia, isActive: true, version: 1 };
const created: City = { id: 2, name: "Bor", postalCode: "19210", country: serbia, isActive: true, version: 1 };

type CountriesReply = Reply | Promise<Reply>;

/** Answers each create, and each read of the countries, with the next reply in order; the last one repeats. */
async function start(createReplies: Reply[] = [{ status: 201, data: created }], countriesReplies: CountriesReply[] = [loaded]) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Operator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /cities", (config) =>
    reply(config, { status: 200, data: { items: [existing], page: 1, pageSize: 25, totalCount: 1, totalPages: 1 } }),
  );
  const countries = [...countriesReplies];
  server.on("get /countries", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> =>
    reply(config, await (countries.length > 1 ? countries.shift()! : countries[0])),
  );
  const replies = [...createReplies];
  const bodies: unknown[] = [];
  server.on("post /cities", (config: InternalAxiosRequestConfig) => {
    bodies.push(JSON.parse(config.data as string));
    return reply(config, replies.length > 1 ? replies.shift()! : replies[0]);
  });
  api.defaults.adapter = server.adapter;
  const { queryClient } = renderApp("/gradovi");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("cell", { name: "Prag" }, { timeout: 10_000 });
  return { server, bodies, queryClient };
}

async function openPanel() {
  await userEvent.click(screen.getByRole("button", { name: "Novi grad" }));
  return screen.getByRole("dialog", { name: "Novi grad" });
}

const field = (panel: HTMLElement, label: string) => within(panel).getByLabelText(label);
const countryLoaded = (panel: HTMLElement) => waitFor(() => expect(field(panel, "Država")).toHaveDisplayValue("Srbija"));

/** Replaces a field's value by pasting, which is much faster than typing long texts. */
async function paste(panel: HTMLElement, label: string, text: string) {
  await userEvent.clear(field(panel, label));
  await userEvent.click(field(panel, label));
  await userEvent.paste(text);
}

async function fill(panel: HTMLElement) {
  await countryLoaded(panel);
  await paste(panel, "Naziv", "Bor");
  await paste(panel, "Poštanski broj", "19210");
}

const pressSave = (panel: HTMLElement) => userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

async function save(panel: HTMLElement) {
  await pressSave(panel);
  await waitFor(() => expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const errorUnder = (panel: HTMLElement, label: string) => field(panel, label).nextElementSibling;
const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("create city panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    focusManager.setFocused(undefined);
  });

  it("opens as the side panel with the fields in column order, focus in Naziv, and Serbia selected", async () => {
    await start();
    const panel = await openPanel();

    expect(panel).toHaveClass("dialog--panel");
    expect([...panel.querySelectorAll("label")].map((label) => label.textContent)).toEqual(["Naziv", "Poštanski broj", "Država"]);
    expect(field(panel, "Naziv")).toHaveFocus();
    await countryLoaded(panel);
    expect(field(panel, "Država")).toBeEnabled();
    // Every country can be chosen, in the order of the server; the empty choice cannot.
    expect(within(field(panel, "Država")).getAllByRole("option").map((option) => option.textContent)).toEqual([
      "Češka",
      "Srbija",
      "Španija",
    ]);
  });

  it("sends the chosen country with the anti-forgery header, closes, names the stored city, and reads the list again", async () => {
    const stored: City = { ...created, name: "Novi Bor", postalCode: "473 01", country: czechia };
    const { server, bodies } = await start([{ status: 201, data: stored }]);
    const panel = await openPanel();
    await fill(panel);
    await paste(panel, "Naziv", " Novi   Bor ");
    await paste(panel, "Poštanski broj", " 473 01 ");
    await userEvent.selectOptions(field(panel, "Država"), "Češka");

    await pressSave(panel);

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ name: " Novi   Bor ", postalCode: " 473 01 ", countryId: 9 }]);
    const post = server.adapter.mock.calls.find(([config]) => config.method === "post" && config.url === "/cities");
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Grad Novi Bor (473 01, Češka) je dodat."]);
    await waitFor(() => expect(server.calls("get", "/cities")).toBe(2));
  });

  it("sends Serbia when the country is left as it is", async () => {
    const { bodies } = await start();
    const panel = await openPanel();
    await fill(panel);

    await pressSave(panel);

    await waitFor(() => expect(bodies).toEqual([{ name: "Bor", postalCode: "19210", countryId: 40 }]));
  });

  it("starts empty with Serbia again after Otkaži", async () => {
    const { server } = await start();
    const panel = await openPanel();
    await fill(panel);
    await userEvent.selectOptions(field(panel, "Država"), "Španija");
    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Novi grad" })).toHaveFocus();
    const reopened = await openPanel();
    await countryLoaded(reopened);
    expect(field(reopened, "Naziv")).toHaveValue("");
    expect(field(reopened, "Poštanski broj")).toHaveValue("");
    expect(server.calls("post", "/cities")).toBe(0);
  });

  it("keeps a chosen country when the reopened panel's list arrives again", async () => {
    let answerSecondRead!: (value: Reply) => void;
    const secondRead = new Promise<Reply>((resolve) => { answerSecondRead = resolve; });
    const { server, queryClient } = await start(undefined, [loaded, secondRead]);
    const first = await openPanel();
    await countryLoaded(first);
    await userEvent.click(within(first).getByRole("button", { name: "Otkaži" }));
    await act(() => queryClient.invalidateQueries({ queryKey: ["countries"], refetchType: "none" }));

    // The countries are already known, so the panel is usable while it reads them again.
    const panel = await openPanel();
    await countryLoaded(panel);
    await userEvent.selectOptions(field(panel, "Država"), "Španija");
    expect(server.calls("get", "/countries")).toBe(2);
    await act(async () => { answerSecondRead(loaded); await secondRead; });
    await waitFor(() => expect(queryClient.isFetching({ queryKey: ["countries"] })).toBe(0));

    expect(field(panel, "Država")).toHaveDisplayValue("Španija");
  });

  it("disables the country while the list loads, and then selects Serbia without touching the other fields", async () => {
    let answer!: (value: Reply) => void;
    await start(undefined, [new Promise<Reply>((resolve) => { answer = resolve; })]);
    const panel = await openPanel();

    expect(field(panel, "Država")).toBeDisabled();
    expect(within(panel).getByText("Učitavanje država...")).toBeInTheDocument();
    await paste(panel, "Naziv", "Bor");
    act(() => answer(loaded));

    await countryLoaded(panel);
    expect(field(panel, "Država")).toBeEnabled();
    expect(field(panel, "Naziv")).toHaveValue("Bor");
    expect(within(panel).queryByText("Učitavanje država...")).not.toBeInTheDocument();
  });

  it("says when the countries are unavailable, sends nothing, and reads them again in a reopened panel", async () => {
    const { server } = await start(undefined, [{ status: 500 }, loaded]);
    const panel = await openPanel();

    expect(await within(panel).findByText(countriesFailureMessage)).toHaveClass("alert");
    expect(field(panel, "Država")).toBeDisabled();
    await paste(panel, "Naziv", "Bor");
    await paste(panel, "Poštanski broj", "19210");
    await save(panel);
    expect(errorUnder(panel, "Država")).toHaveTextContent(countryMessage);
    expect(server.calls("post", "/cities")).toBe(0);

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));
    const reopened = await openPanel();
    await countryLoaded(reopened);
    expect(within(reopened).queryByText(countriesFailureMessage)).not.toBeInTheDocument();
  });

  it("shows the message of every empty or invalid field before sending", async () => {
    const { server } = await start();
    const panel = await openPanel();
    await countryLoaded(panel);

    await save(panel);
    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(errorUnder(panel, "Poštanski broj")).toHaveTextContent(postalCodeMessage);

    await paste(panel, "Naziv", "N".repeat(101));
    await paste(panel, "Poštanski broj", "1".repeat(13));
    await save(panel);
    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(errorUnder(panel, "Poštanski broj")).toHaveTextContent(postalCodeMessage);
    expect(server.calls("post", "/cities")).toBe(0);
    expectNoPopUp();
  });

  it("accepts values exactly at their limits, counted after normalization", async () => {
    const { bodies } = await start();
    const panel = await openPanel();
    await countryLoaded(panel);
    const name = "N".repeat(50) + "  " + "M".repeat(49);
    const postalCode = ` ${"1".repeat(12)} `;
    await paste(panel, "Naziv", name);
    await paste(panel, "Poštanski broj", postalCode);

    await pressSave(panel);

    await waitFor(() => expect(bodies).toEqual([{ name, postalCode, countryId: 40 }]));
  });

  it("shows the server's field errors beside their fields", async () => {
    await start([
      { status: 400, data: { errors: { name: [nameMessage], postalCode: [postalCodeMessage], countryId: [countryMessage] } } },
    ]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    expect(errorUnder(panel, "Naziv")).toHaveTextContent(nameMessage);
    expect(errorUnder(panel, "Poštanski broj")).toHaveTextContent(postalCodeMessage);
    expect(errorUnder(panel, "Država")).toHaveTextContent(countryMessage);
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
  });

  it.each([
    [400, "CITY_TAKEN", takenMessage],
    [404, "COUNTRY_NOT_FOUND", "Država nije pronađena."],
  ])("shows %s %s above the buttons, marks no field, and keeps the input", async (status, code, message) => {
    await start([rejection(status, code, message)]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    expect(within(panel).getByRole("alert").textContent).toBe(message);
    for (const label of ["Naziv", "Poštanski broj", "Država"]) {
      expect(field(panel, label)).toHaveAttribute("aria-invalid", "false");
    }
    expect(field(panel, "Naziv")).toHaveValue("Bor");
    expect(field(panel, "Poštanski broj")).toHaveValue("19210");
    expect(field(panel, "Država")).toHaveDisplayValue("Srbija");
    expectNoPopUp();
  });

  it("treats a lost connection as an unknown outcome and adds the hint when the next save finds the city taken", async () => {
    const { server, queryClient } = await start(["network-error", rejection(400, "CITY_TAKEN", takenMessage)]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(server.calls("post", "/cities")).toBe(1);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["cities", "list"] });
    expect(lists.map((query) => query.state.isInvalidated)).toEqual([true]);

    await save(panel);
    const messages = [...within(panel).getByRole("alert").querySelectorAll("p")].map((line) => line.textContent);
    expect(messages).toEqual([takenMessage, rememberedHint]);
  });

  it("keeps the panel open on DATABASE_BUSY and on a reply without a message, then saves by hand", async () => {
    const { server } = await start([rejection(503, "DATABASE_BUSY", busyMessage), { status: 403 }, { status: 201, data: created }]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(busyMessage);
    await save(panel);
    expect(within(panel).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expect(field(panel, "Poštanski broj")).toHaveValue("19210");
    expectNoPopUp();

    await pressSave(panel);
    await waitFor(() => expect(popUpTexts()).toEqual(["Grad Bor (19210, Srbija) je dodat."]));
    expect(server.calls("post", "/cities")).toBe(3);
  });

  it("does not read the countries again when the window regains focus", async () => {
    const { server, queryClient } = await start();
    const panel = await openPanel();
    await countryLoaded(panel);

    await act(async () => {
      focusManager.setFocused(false);
      focusManager.setFocused(true);
    });

    expect(queryClient.isFetching({ queryKey: ["countries"] })).toBe(0);
    expect(server.calls("get", "/countries")).toBe(1);
  });

  it("cannot be closed while a save is in flight", async () => {
    const { server } = await start();
    const panel = await openPanel();
    await fill(panel);
    server.state.latencyMs = 200;

    await pressSave(panel);

    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: "Novi grad" })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });
});
