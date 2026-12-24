import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
import { renderApp } from "../test/renderApp";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const firstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
const lastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
const phoneMessage = "Broj telefona može imati najviše 32 karaktera.";
const noteMessage = "Napomena može imati najviše 1000 karaktera.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.";
const genericFailureMessage = "Vozač nije sačuvan. Pokušajte ponovo.";

const existing: Driver = {
  id: 1,
  firstName: "Jovan",
  lastName: "Antić",
  phoneNumber: null,
  note: null,
  currentVehicle: null,
  isActive: true,
  deactivation: null,
  version: 1,
};

const created: Driver = {
  id: 2,
  firstName: "Marko",
  lastName: "Petrović",
  phoneNumber: "064 123 4567",
  note: null,
  currentVehicle: null,
  isActive: true,
  deactivation: null,
  version: 1,
};

function list(items: Driver[]): DriverList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

/** Answers each create with the next reply in order; the last one repeats. */
async function start(createReplies: Reply[], role = "Operator") {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role, requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /drivers", (config) => reply(config, { status: 200, data: list([existing]) }));
  const replies = [...createReplies];
  const bodies: unknown[] = [];
  server.on("post /drivers", (config: InternalAxiosRequestConfig) => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozaci");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("cell", { name: "Antić Jovan" }, { timeout: 10_000 });
  return { server, bodies, ...rendered };
}

async function openPanel() {
  await userEvent.click(screen.getByRole("button", { name: "Novi vozač" }));
  return screen.getByRole("dialog", { name: "Novi vozač" });
}

async function fill(panel: HTMLElement) {
  await userEvent.type(within(panel).getByLabelText("Ime"), "Marko", { delay: null });
  await userEvent.type(within(panel).getByLabelText("Prezime"), "Petrović", { delay: null });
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

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("create driver panel", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(["Operator", "Administrator"])("shows Novi vozač to an %s", async (role) => {
    await start([], role);

    expect(screen.getByRole("button", { name: "Novi vozač" })).toBeInTheDocument();
  });

  it("hides Novi vozač from a Viewer", async () => {
    await start([], "Viewer");

    expect(screen.queryByRole("button", { name: "Novi vozač" })).not.toBeInTheDocument();
  });

  it("opens as the side panel with the four fields, focus in Ime, and the close and save buttons", async () => {
    await start([]);

    const panel = await openPanel();

    expect(panel).toHaveClass("dialog--panel");
    expect(within(panel).getByRole("heading", { name: "Novi vozač" })).toBeInTheDocument();
    expect(within(panel).getByLabelText("Ime")).toHaveFocus();
    expect(within(panel).getByLabelText("Prezime")).toBeInTheDocument();
    expect(within(panel).getByLabelText("Broj telefona")).toBeInTheDocument();
    expect(within(panel).getByLabelText("Napomena").tagName).toBe("TEXTAREA");
    expect(within(panel).getByRole("button", { name: "Zatvori" })).toBeInTheDocument();
    expect(within(panel).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(panel).getByRole("button", { name: "Sačuvaj" })).toBeInTheDocument();
  });

  it("closes on Otkaži and discards the typed input", async () => {
    const { server } = await start([]);
    let panel = await openPanel();
    await fill(panel);

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog", { name: "Novi vozač" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Novi vozač" })).toHaveFocus();
    panel = await openPanel();
    expect(within(panel).getByLabelText("Ime")).toHaveValue("");
    expect(server.calls("post", "/drivers")).toBe(0);
  });

  it("returns focus to Novi vozač also when the press itself did not focus it, as in Safari", async () => {
    await start([]);
    const button = screen.getByRole("button", { name: "Novi vozač" });
    // A bare click event, without the focus a press gives in other browsers.
    fireEvent.click(button);
    const panel = screen.getByRole("dialog", { name: "Novi vozač" });

    await userEvent.click(within(panel).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(button).toHaveFocus();
  });

  it("sends the form with the anti-forgery header, closes, shows the pop-up once, and reads the list again", async () => {
    const { server, bodies } = await start([{ status: 201, data: created }]);
    const listReadsBefore = server.calls("get", "/drivers");
    const panel = await openPanel();
    await fill(panel);
    await userEvent.type(within(panel).getByLabelText("Broj telefona"), "064 123 4567", { delay: null });
    await userEvent.type(within(panel).getByLabelText("Napomena"), "Prvi red{Enter}Drugi red", { delay: null });

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novi vozač" })).not.toBeInTheDocument());
    expect(bodies).toEqual([
      { firstName: "Marko", lastName: "Petrović", phoneNumber: "064 123 4567", note: "Prvi red\nDrugi red" },
    ]);
    const post = server.adapter.mock.calls.find(([config]) => config.method === "post" && config.url === "/drivers");
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Vozač Petrović Marko je dodat."]);
    await waitFor(() => expect(server.calls("get", "/drivers")).toBe(listReadsBefore + 1));
    expect(popUpTexts()).toEqual(["Vozač Petrović Marko je dodat."]);
  });

  it("names the driver in the pop-up as the server stored it", async () => {
    await start([{ status: 201, data: { ...created, firstName: "Marko Ivan", lastName: "Petrović Jović" } }]);
    const panel = await openPanel();
    await userEvent.type(within(panel).getByLabelText("Ime"), "  Marko   Ivan ", { delay: null });
    await userEvent.type(within(panel).getByLabelText("Prezime"), "Petrović  Jović", { delay: null });

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(popUpTexts()).toEqual(["Vozač Petrović Jović Marko Ivan je dodat."]));
  });

  it("shows every field error from the server beside its field, without a pop-up", async () => {
    await start([
      {
        status: 400,
        data: {
          title: "One or more validation errors occurred.",
          errors: { firstName: [firstNameMessage], phoneNumber: [phoneMessage], note: [noteMessage] },
        },
      },
    ]);
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    const firstName = within(panel).getByLabelText("Ime");
    expect(firstName).toHaveAttribute("aria-invalid", "true");
    expect(firstName.nextElementSibling).toHaveTextContent(firstNameMessage);
    expect(within(panel).getByLabelText("Broj telefona").nextElementSibling).toHaveTextContent(phoneMessage);
    expect(within(panel).getByLabelText("Napomena").nextElementSibling).toHaveTextContent(noteMessage);
    expect(within(panel).getByLabelText("Prezime")).toHaveAttribute("aria-invalid", "false");
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
    expectNoPopUp();
  });

  it("checks the required names and every length limit beside the fields before sending", async () => {
    const { server } = await start([{ status: 201, data: created }]);
    const panel = await openPanel();
    await userEvent.type(within(panel).getByLabelText("Ime"), "   ", { delay: null });
    await paste(within(panel).getByLabelText("Prezime"), "P".repeat(101));
    await paste(within(panel).getByLabelText("Broj telefona"), "1".repeat(33));
    await paste(within(panel).getByLabelText("Napomena"), "n".repeat(1001));

    await save(panel);

    expect(within(panel).getByLabelText("Ime").nextElementSibling).toHaveTextContent(firstNameMessage);
    expect(within(panel).getByLabelText("Prezime").nextElementSibling).toHaveTextContent(lastNameMessage);
    expect(within(panel).getByLabelText("Broj telefona").nextElementSibling).toHaveTextContent(phoneMessage);
    expect(within(panel).getByLabelText("Napomena").nextElementSibling).toHaveTextContent(noteMessage);
    expect(server.calls("post", "/drivers")).toBe(0);
    expectNoPopUp();
  });

  it("accepts values exactly at their limits, counted after normalization", async () => {
    const { server, bodies } = await start([{ status: 201, data: created }]);
    const panel = await openPanel();
    // 101 characters with one inner double space: 100 after whitespace normalization.
    const longName = "A".repeat(50) + "  " + "B".repeat(49);
    await paste(within(panel).getByLabelText("Ime"), longName);
    await paste(within(panel).getByLabelText("Prezime"), "P".repeat(100));
    // 33 characters with one inner double space: 32 after whitespace normalization.
    await paste(within(panel).getByLabelText("Broj telefona"), "1".repeat(16) + "  " + "1".repeat(15));
    await paste(within(panel).getByLabelText("Napomena"), " " + "n".repeat(1000) + " ");

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(server.calls("post", "/drivers")).toBe(1));
    expect(bodies).toEqual([
      expect.objectContaining({ firstName: longName, lastName: "P".repeat(100) }),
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
    expect(within(panel).getByLabelText("Ime")).toHaveValue("Marko");
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Petrović");
    expect(server.calls("post", "/drivers")).toBe(1);
    expectNoPopUp();

    await userEvent.click(within(panel).getByRole("button", { name: "Sačuvaj" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novi vozač" })).not.toBeInTheDocument());
    expect(server.calls("post", "/drivers")).toBe(2);
    expect(popUpTexts()).toEqual(["Vozač Petrović Marko je dodat."]);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])("treats %s as an unknown outcome, keeps the input, marks the driver list stale, and resends nothing", async (_name, outcome) => {
    const { server, queryClient } = await start([outcome]);
    const listReadsBefore = server.calls("get", "/drivers");
    const panel = await openPanel();
    await fill(panel);

    await save(panel);

    expect(within(panel).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(screen.getByRole("dialog", { name: "Novi vozač" })).toBeInTheDocument();
    expect(within(panel).getByLabelText("Prezime")).toHaveValue("Petrović");
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["drivers", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("post", "/drivers")).toBe(1);
    expect(server.calls("get", "/drivers")).toBe(listReadsBefore);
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
    expect(screen.getByRole("dialog", { name: "Novi vozač" })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Novi vozač" })).not.toBeInTheDocument());
  });
});
