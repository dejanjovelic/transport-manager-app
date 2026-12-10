import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { CreateUserResponse, UserList, UserListItem } from "../api/users";
import { renderApp } from "../test/renderApp";
import { createSessionServer, reply, type Reply } from "../test/sessionTestServer";
import {
  rememberedOutcomeHint,
  rememberedOutcomePasswordNote,
  unknownOutcomeMessage,
  unknownOutcomePasswordNote,
} from "../utils/userWriteFailure";
import { findActiveAccountCount } from "../test/activeAccounts";
import { expectNoPopUp } from "../test/popUps";

const usernameMessage =
  "Korisničko ime mora imati od 3 do 50 karaktera i može sadržati samo slova a-z i A-Z, cifre i znakove - . _ @ +.";
const emailMessage = "E-pošta nije u ispravnom formatu ili je duža od 256 karaktera.";
const usernameTaken = "Korisničko ime je već zauzeto.";
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";
const limitMessage = "Dostignut je najveći dozvoljeni broj aktivnih naloga.";
const temporaryPassword = "Ab3#kmnpQrst";

function row(username: string): UserListItem {
  return {
    id: `id-${username}`,
    username,
    firstName: "Ime",
    lastName: "Prezime",
    role: "Operator",
    isActive: true,
    email: null,
    phoneNumber: null,
    isLockedOut: false,
    mustChangePassword: false,
  };
}

function list(activeAccountCount = 1): UserList {
  return { items: [row("administrator")], page: 1, pageSize: 25, totalCount: 1, totalPages: 1, activeAccountCount };
}

const created: CreateUserResponse = {
  user: {
    ...row("novi.korisnik"),
    firstName: "Marko",
    lastName: "Marković",
    mustChangePassword: true,
    concurrencyStamp: "stamp-1",
  },
  temporaryPassword,
};

/** Answers each create with the next reply in order; the last one repeats. */
async function start(createReplies: Reply[]) {
  const server = createSessionServer();
  server.on("get /users", (config) => reply(config, { status: 200, data: list() }));
  const replies = [...createReplies];
  const bodies: unknown[] = [];
  server.on("post /users", (config: InternalAxiosRequestConfig) => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/korisnici");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await findActiveAccountCount(1, { timeout: 10_000 });
  return { server, bodies, ...rendered };
}

async function openDialog() {
  await userEvent.click(screen.getByRole("button", { name: "Novi korisnik" }));
  return screen.getByRole("dialog", { name: "Novi korisnik" });
}

async function fill(dialog: HTMLElement) {
  await userEvent.type(within(dialog).getByLabelText("Korisničko ime"), "novi.korisnik", { delay: null });
  await userEvent.type(within(dialog).getByLabelText("Ime"), "Marko", { delay: null });
  await userEvent.type(within(dialog).getByLabelText("Prezime"), "Marković", { delay: null });
  await userEvent.selectOptions(within(dialog).getByLabelText("Uloga"), "Operator");
}

async function save(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Sačuvaj" })).toBeEnabled());
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("create user dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as the side panel without an icon, with focus in Korisničko ime, not on the ✕", async () => {
    await start([]);

    const dialog = await openDialog();

    expect(dialog).toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon")).toBeNull();
    expect(within(dialog).getByLabelText("Korisničko ime")).toHaveFocus();
    expect(within(dialog).getByRole("button", { name: "Zatvori" })).not.toHaveFocus();
  });

  it("closes on ✕ (Zatvori) and discards the typed input", async () => {
    await start([]);
    let dialog = await openDialog();
    await fill(dialog);

    await userEvent.click(within(dialog).getByRole("button", { name: "Zatvori" }));

    expect(screen.queryByRole("dialog", { name: "Novi korisnik" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Novi korisnik" })).toHaveFocus();
    dialog = await openDialog();
    expect(within(dialog).getByLabelText("Korisničko ime")).toHaveValue("");
    expect(within(dialog).getByLabelText("Ime")).toHaveValue("");
  });

  it("shows the allowed username characters up front and sends the form with the anti-forgery header", async () => {
    const { server, bodies } = await start([{ status: 201, data: created }]);
    const dialog = await openDialog();

    expect(
      within(dialog).getByText("Dozvoljeni znakovi: slova a-z i A-Z, cifre i znakovi - . _ @ +. Od 3 do 50 karaktera."),
    ).toBeInTheDocument();
    await fill(dialog);
    await userEvent.type(within(dialog).getByLabelText("E-pošta"), "marko@firma.rs", { delay: null });
    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    await screen.findByRole("dialog", { name: "Privremena lozinka" });
    expect(bodies).toEqual([
      {
        username: "novi.korisnik",
        firstName: "Marko",
        lastName: "Marković",
        email: "marko@firma.rs",
        phoneNumber: "",
        role: "Operator",
      },
    ]);
    const post = server.adapter.mock.calls.find(([config]) => config.method === "post" && config.url === "/users");
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
  });

  it("caches only the user, refreshes the list, and opens the one-time dialog", async () => {
    const { server, queryClient } = await start([{ status: 201, data: created }]);
    const listReadsBefore = server.calls("get", "/users");
    const dialog = await openDialog();
    await fill(dialog);

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    const passwordDialog = await screen.findByRole("dialog", { name: "Privremena lozinka" });
    expect(within(passwordDialog).getByText("novi.korisnik")).toBeInTheDocument();
    expect(within(passwordDialog).getByText(temporaryPassword)).toBeInTheDocument();
    expect(screen.queryByRole("dialog", { name: "Novi korisnik" })).not.toBeInTheDocument();
    expect(queryClient.getQueryData(["users", "detail", "id-novi.korisnik"])).toEqual(created.user);
    await waitFor(() => expect(server.calls("get", "/users")).toBe(listReadsBefore + 1));
    expect(JSON.stringify(queryClient.getQueryCache().getAll().map((query) => query.state.data))).not.toContain(
      temporaryPassword,
    );
    // The one-time dialog is the confirmation; no pop-up follows, also after it closes.
    expectNoPopUp();
    await userEvent.click(within(passwordDialog).getByRole("button", { name: "Lozinka je kopirana, zatvori" }));
    expectNoPopUp();
  });

  it("shows every field error from errors beside its field", async () => {
    await start([
      {
        status: 400,
        data: { title: "One or more validation errors occurred.", errors: { username: [usernameMessage], email: [emailMessage] } },
      },
    ]);
    const dialog = await openDialog();
    await fill(dialog);

    await save(dialog);

    const username = within(dialog).getByLabelText("Korisničko ime");
    expect(username).toHaveAttribute("aria-invalid", "true");
    expect(username.parentElement).toHaveTextContent(usernameMessage);
    expect(within(dialog).getByLabelText("E-pošta")).toHaveAttribute("aria-invalid", "true");
    expect(within(dialog).getByText(emailMessage)).toBeInTheDocument();
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows USERNAME_TAKEN beside the username field and other rejections as a form error", async () => {
    await start([rejection(400, "USERNAME_TAKEN", usernameTaken), rejection(400, "ACTIVE_ACCOUNT_LIMIT_REACHED", limitMessage)]);
    const dialog = await openDialog();
    await fill(dialog);

    await save(dialog);
    expect(within(dialog).getByLabelText("Korisničko ime")).toHaveAttribute("aria-invalid", "true");
    expect(within(dialog).getByText(usernameTaken)).toHaveClass("field-error");
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();

    await save(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(limitMessage);
  });

  it("keeps the input and the dialog open on DATABASE_BUSY and saves again only by hand", async () => {
    const { server } = await start([rejection(503, "DATABASE_BUSY", busyMessage), { status: 201, data: created }]);
    const dialog = await openDialog();
    await fill(dialog);

    await save(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(busyMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(unknownOutcomeMessage);
    expect(within(dialog).getByLabelText("Korisničko ime")).toHaveValue("novi.korisnik");
    expect(server.calls("post", "/users")).toBe(1);

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));
    await screen.findByRole("dialog", { name: "Privremena lozinka" });
    expect(server.calls("post", "/users")).toBe(2);
  });

  it.each<[string, Reply]>([
    ["no response", "network-error"],
    ["the timeout", "timeout"],
    ["502", { status: 502 }],
    ["504", { status: 504 }],
    ["503 without DATABASE_BUSY", { status: 503 }],
  ])("treats %s as an unknown outcome, marks the list stale, and resends nothing", async (_name, outcome) => {
    const { server, queryClient } = await start([outcome]);
    const listReadsBefore = server.calls("get", "/users");
    const dialog = await openDialog();
    await fill(dialog);

    await save(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(unknownOutcomeMessage);
    expect(alert).toHaveTextContent(unknownOutcomePasswordNote);
    expect(within(dialog).getByLabelText("Prezime")).toHaveValue("Marković");
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["users", "list"] });
    expect(lists.length).toBeGreaterThan(0);
    expect(lists.every((query) => query.state.isInvalidated)).toBe(true);
    expect(server.calls("post", "/users")).toBe(1);
    expect(server.calls("get", "/users")).toBe(listReadsBefore);
  });

  it("adds the remembered-outcome hint to USERNAME_TAKEN after an unknown outcome, also after other replies", async () => {
    await start([
      "network-error",
      { status: 400, data: { errors: { email: [emailMessage] } } },
      rejection(503, "DATABASE_BUSY", busyMessage),
      rejection(400, "USERNAME_TAKEN", usernameTaken),
    ]);
    const dialog = await openDialog();
    await fill(dialog);

    await save(dialog);
    await save(dialog);
    await save(dialog);
    await save(dialog);

    expect(within(dialog).getByText(usernameTaken)).toHaveClass("field-error");
    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(alert).toHaveTextContent(rememberedOutcomePasswordNote);
  });

  it("forgets the unknown outcome when the dialog closes", async () => {
    await start(["network-error", rejection(400, "USERNAME_TAKEN", usernameTaken)]);
    let dialog = await openDialog();
    await fill(dialog);
    await save(dialog);
    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));
    expect(screen.queryByRole("dialog", { name: "Novi korisnik" })).not.toBeInTheDocument();

    dialog = await openDialog();
    await fill(dialog);
    await save(dialog);

    expect(within(dialog).getByText(usernameTaken)).toBeInTheDocument();
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows USERNAME_TAKEN without the hint when no earlier attempt had an unknown outcome", async () => {
    await start([rejection(400, "USERNAME_TAKEN", usernameTaken)]);
    const dialog = await openDialog();
    await fill(dialog);

    await save(dialog);

    expect(within(dialog).getByText(usernameTaken)).toBeInTheDocument();
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("cannot be closed while a save is in flight", async () => {
    const { server } = await start([{ status: 201, data: created }]);
    server.state.latencyMs = 200;
    const dialog = await openDialog();
    await fill(dialog);

    await userEvent.click(within(dialog).getByRole("button", { name: "Sačuvaj" }));

    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Zatvori" })).toBeDisabled();
    await userEvent.click(within(dialog).getByRole("button", { name: "Zatvori" }));
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: "Novi korisnik" })).toBeInTheDocument();
    await screen.findByRole("dialog", { name: "Privremena lozinka" });
  });
});
