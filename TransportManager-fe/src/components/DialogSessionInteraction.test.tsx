import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { CreateUserResponse, User, UserList, UserListItem } from "../api/users";
import { renderApp } from "../test/renderApp";
import { chooseRowMenuItem, getUserRow } from "../test/userRows";
import {
  createSessionServer,
  installTestClock,
  reply,
  trackActivityRenewal,
  type SessionServerOptions,
} from "../test/sessionTestServer";
import { findActiveAccountCount } from "../test/activeAccounts";

// The session UI of SessionLifetimeMonitor must stay visible and operable above every
// user-management dialog, and the session check must hide an open dialog with the content
// (docs/DESIGN.md, "User-management page", dialog rules).

const idleWarningTitle = "Sesija uskoro ističe zbog neaktivnosti";
const absoluteWarningTitle = "Sesija uskoro ističe";
const shortProfile: SessionServerOptions = { idleSeconds: 180, absoluteSeconds: 480, warningLeadSeconds: 60 };
const absoluteFirstProfile: SessionServerOptions = {
  idleSeconds: 30 * 60,
  absoluteSeconds: 31 * 60,
  warningLeadSeconds: 5 * 60,
};

function row(username: string, overrides: Partial<UserListItem> = {}): UserListItem {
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
    ...overrides,
  };
}

const list: UserList = {
  items: [row("administrator", { role: "Administrator" }), row("marko")],
  page: 1,
  pageSize: 25,
  totalCount: 2,
  totalPages: 1,
  activeAccountCount: 2,
};

const created: CreateUserResponse = {
  user: { ...row("novi.korisnik"), mustChangePassword: true, concurrencyStamp: "stamp-1" },
  temporaryPassword: "Ab3#kmnpQrst",
};

const marko: User = { ...row("marko"), concurrencyStamp: "stamp-1" };

type DialogKind = "create" | "edit" | "role" | "temporaryPassword";

const dialogNames: Record<DialogKind, string> = {
  create: "Novi korisnik",
  edit: "Izmena podataka korisnika",
  role: "Promena uloge korisnika",
  temporaryPassword: "Privremena lozinka",
};

// Each test drives the whole app through a form; on a slow machine that takes several seconds,
// and the first test of the file also pays for the first render (as in CreateUserDialog.test.tsx).
describe("user-management dialogs and the session UI", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;
  let clock: ReturnType<typeof installTestClock>;
  let server: ReturnType<typeof createSessionServer>;
  let renewedBy: ReturnType<typeof trackActivityRenewal>;

  beforeEach(() => {
    clock = installTestClock();
  });

  afterEach(() => {
    // Unmount first, so no render runs on the real clock with fake-clock deadlines.
    cleanup();
    api.defaults.adapter = originalAdapter;
    clock.uninstall();
    vi.restoreAllMocks();
  });

  async function start(options: SessionServerOptions) {
    server = createSessionServer(options);
    server.on("get /users", (config) => reply(config, { status: 200, data: list }));
    server.on("post /users", (config) => reply(config, { status: 201, data: created }));
    server.on("get /users/id-marko", (config) => reply(config, { status: 200, data: marko }));
    api.defaults.adapter = server.adapter;
    renewedBy = trackActivityRenewal();
    renderApp("/korisnici");
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    await findActiveAccountCount(2, { timeout: 10_000 });
    return user;
  }

  /**
   * Opens the dialog of the given kind and returns it, with a field typed where it has one. The
   * first click renews the idle period; the renewed deadlines are applied before this returns.
   */
  function openDialog(kind: DialogKind, user: ReturnType<typeof userEvent.setup>) {
    return renewedBy(server, () => openDialogSteps(kind, user));
  }

  async function openDialogSteps(kind: DialogKind, user: ReturnType<typeof userEvent.setup>) {
    if (kind === "edit") {
      const markoRow = getUserRow("marko");
      await user.click(within(markoRow).getByRole("button", { name: "Izmeni podatke korisnika marko" }));
      const edit = screen.getByRole("dialog", { name: dialogNames.edit });
      await user.type(await within(edit).findByLabelText("Ime"), "ja");
      return edit;
    }
    if (kind === "role") {
      const markoRow = getUserRow("marko");
      await chooseRowMenuItem(markoRow, "Promeni ulogu", user);
      const role = screen.getByRole("dialog", { name: dialogNames.role });
      await user.selectOptions(await within(role).findByLabelText("Uloga"), "Viewer");
      return role;
    }
    await user.click(screen.getByRole("button", { name: "Novi korisnik" }));
    const create = screen.getByRole("dialog", { name: "Novi korisnik" });
    await user.type(within(create).getByLabelText("Korisničko ime"), "novi.korisnik");
    await user.type(within(create).getByLabelText("Ime"), "Marko");
    await user.type(within(create).getByLabelText("Prezime"), "Marković");
    await user.selectOptions(within(create).getByLabelText("Uloga"), "Operator");
    if (kind === "create") {
      return create;
    }
    await user.click(within(create).getByRole("button", { name: "Sačuvaj" }));
    return screen.findByRole("dialog", { name: dialogNames.temporaryPassword });
  }

  const dialogElement = (kind: DialogKind) =>
    Array.from(document.querySelectorAll<HTMLElement>("[role='dialog']")).find(
      (element) => element.querySelector("h2")?.textContent === dialogNames[kind],
    );

  /** The dialog's own controls that Tab reaches, in order. */
  const controls = (dialog: HTMLElement) =>
    Array.from(dialog.querySelectorAll<HTMLElement>("input, select, button")).filter(
      (element) => !(element as HTMLButtonElement).disabled,
    );

  /** The field the dialog keeps input in: the role choice in the role dialog, otherwise `Ime`. */
  const inputLabel = (kind: DialogKind) => (kind === "role" ? "Uloga" : "Ime");

  describe.each<DialogKind>(["create", "edit", "role", "temporaryPassword"])("%s dialog", (kind) => {
    it("keeps the idle warning visible and Nastavi sesiju operable while the dialog is open", async () => {
      const user = await start(shortProfile);
      await openDialog(kind, user);

      // The last key press renewed the idle period; its warning starts 120 s later.
      await clock.advance(125_000);

      const warning = await screen.findByRole("alertdialog", { name: idleWarningTitle });
      const continueButton = within(warning).getByRole("button", { name: "Nastavi sesiju" });
      expect(continueButton.closest("[inert]")).toBeNull();
      expect(continueButton.closest("[aria-hidden='true']")).toBeNull();

      const renewals = server.calls("post", "/auth/session/activity");
      await user.click(continueButton);
      await waitFor(() =>
        expect(screen.queryByRole("alertdialog", { name: idleWarningTitle })).not.toBeInTheDocument(),
      );
      expect(server.calls("post", "/auth/session/activity")).toBe(renewals + 1);
      expect(screen.getByRole("dialog", { name: dialogNames[kind] })).toBeInTheDocument();
    });

    it("keeps the absolute warning visible while the dialog is open", async () => {
      const user = await start(absoluteFirstProfile);
      await openDialog(kind, user);

      await clock.advance(26 * 60_000);

      const warning = await screen.findByRole("alertdialog", { name: absoluteWarningTitle });
      expect(warning.closest("[inert]")).toBeNull();
      expect(warning.closest("[aria-hidden='true']")).toBeNull();
    });

    it("hides the open dialog with the content behind the session check", async () => {
      const user = await start(shortProfile);
      await openDialog(kind, user);
      server.state.offline = true;

      await clock.advance(181_000);

      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      const retry = await within(check).findByRole("button", { name: "Pokušaj ponovo" });
      expect(retry.closest("[inert]")).toBeNull();
      expect(screen.queryByRole("dialog", { name: dialogNames[kind] })).not.toBeInTheDocument();
      const dialog = dialogElement(kind);
      expect(dialog).toBeDefined();
      expect(dialog!.closest(".session-content[inert][aria-hidden='true']")).not.toBeNull();
    });

    it("cycles Tab through the dialog and a visible warning's controls, and wraps within the dialog without one", async () => {
      const user = await start(shortProfile);
      const dialog = await openDialog(kind, user);
      const own = controls(dialog);
      const [first, last] = [own[0], own.at(-1)!];
      if (kind === "create" || kind === "edit") {
        // The side panel's ✕ comes first in its header, so the cycle wraps to it.
        expect(first).toHaveAccessibleName("Zatvori");
      }

      // No warning yet: the cycle is the dialog alone.
      last.focus();
      await user.tab();
      expect(first).toHaveFocus();
      await user.tab({ shift: true });
      expect(last).toHaveFocus();

      await clock.advance(125_000);
      const warning = await screen.findByRole("alertdialog", { name: idleWarningTitle });
      const continueButton = within(warning).getByRole("button", { name: "Nastavi sesiju" });
      // The warning appearing never takes focus.
      expect(last).toHaveFocus();

      await user.tab();
      expect(continueButton).toHaveFocus();
      await user.tab();
      expect(first).toHaveFocus();
      await user.tab({ shift: true });
      expect(continueButton).toHaveFocus();
      await user.tab({ shift: true });
      expect(last).toHaveFocus();
    });

    it("returns focus to the dialog control it left when the warning closes after Nastavi sesiju by keyboard", async () => {
      const user = await start(shortProfile);
      const dialog = await openDialog(kind, user);
      const last = controls(dialog).at(-1)!;
      await clock.advance(125_000);
      const warning = await screen.findByRole("alertdialog", { name: idleWarningTitle });
      last.focus();
      await user.tab();
      expect(within(warning).getByRole("button", { name: "Nastavi sesiju" })).toHaveFocus();

      await user.keyboard("{Enter}");

      await waitFor(() =>
        expect(screen.queryByRole("alertdialog", { name: idleWarningTitle })).not.toBeInTheDocument(),
      );
      await waitFor(() => expect(last).toHaveFocus());
      expect(document.body).not.toHaveFocus();
    });

    it("ignores Escape while focus is in the session warning: the dialog and the warning stay, and nothing renews", async () => {
      const user = await start(shortProfile);
      const dialog = await openDialog(kind, user);
      controls(dialog).at(-1)!.focus();
      await clock.advance(125_000);
      const warning = await screen.findByRole("alertdialog", { name: idleWarningTitle });
      await user.tab();
      const continueButton = within(warning).getByRole("button", { name: "Nastavi sesiju" });
      expect(continueButton).toHaveFocus();
      const renewals = server.calls("post", "/auth/session/activity");

      await user.keyboard("{Escape}");

      expect(screen.getByRole("dialog", { name: dialogNames[kind] })).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      expect(continueButton).toHaveFocus();
      expect(server.calls("post", "/auth/session/activity")).toBe(renewals);
    });

    it("returns focus to the dialog control that last had it when Nastavi sesiju is clicked", async () => {
      const user = await start(shortProfile);
      const dialog = await openDialog(kind, user);
      // A field where the dialog has one, not the side panel's ✕, which comes first in its header.
      const field = controls(dialog).find((control) => control.matches("input, select")) ?? controls(dialog)[0];
      field.focus();
      await clock.advance(125_000);
      const warning = await screen.findByRole("alertdialog", { name: idleWarningTitle });

      await user.click(within(warning).getByRole("button", { name: "Nastavi sesiju" }));

      await waitFor(() =>
        expect(screen.queryByRole("alertdialog", { name: idleWarningTitle })).not.toBeInTheDocument(),
      );
      await waitFor(() => expect(field).toHaveFocus());
    });

    it("handles no keys while the session check hides the dialog, and works again after it", async () => {
      const user = await start(shortProfile);
      const dialog = await openDialog(kind, user);
      const typed =
        kind === "temporaryPassword" ? null : (within(dialog).getByLabelText(inputLabel(kind)) as HTMLInputElement);
      const typedValue = typed?.value;
      server.state.offline = true;
      await clock.advance(181_000);
      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      const retry = await within(check).findByRole("button", { name: "Pokušaj ponovo" });
      retry.focus();

      // jsdom lets focus enter inert content, so the test checks that the dialog does not intervene.
      expect(fireEvent.keyDown(retry, { key: "Tab" })).toBe(true);
      expect(retry).toHaveFocus();
      expect(fireEvent.keyDown(retry, { key: "Tab", shiftKey: true })).toBe(true);
      expect(retry).toHaveFocus();
      expect(fireEvent.keyDown(document, { key: "Escape" })).toBe(true);
      expect(dialogElement(kind)).toBeDefined();

      server.state.offline = false;
      server.renewElsewhere();
      await user.click(retry);
      await waitFor(() =>
        expect(screen.queryByRole("alertdialog", { name: "Provera sesije" })).not.toBeInTheDocument(),
      );
      const shown = screen.getByRole("dialog", { name: dialogNames[kind] });
      if (typed) {
        expect(within(shown).getByLabelText(inputLabel(kind))).toHaveValue(typedValue);
        within(shown).getByLabelText(inputLabel(kind)).focus();
        await user.keyboard("{Escape}");
        expect(screen.queryByRole("dialog", { name: dialogNames[kind] })).not.toBeInTheDocument();
      } else {
        // The one-time password dialog has no Escape; its keys work again: Tab stays inside it.
        const own = controls(shown);
        own.at(-1)!.focus();
        await user.tab();
        expect(own[0]).toHaveFocus();
      }
    });
  });
});
