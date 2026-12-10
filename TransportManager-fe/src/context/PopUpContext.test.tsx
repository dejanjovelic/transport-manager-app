import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useRef, useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { User, UserList, UserListItem } from "../api/users";
import { Dialog } from "../components/Dialog";
import { DialogLayerProvider, DialogUnderlay } from "../components/DialogLayer";
import { findActiveAccountCount } from "../test/activeAccounts";
import { popUpRegion, popUpTexts } from "../test/popUps";
import { renderApp } from "../test/renderApp";
import {
  createSessionServer,
  installTestClock,
  reply,
  trackActivityRenewal,
} from "../test/sessionTestServer";
import { chooseRowMenuItem, getUserRow } from "../test/userRows";
import { PopUpProvider } from "./PopUpContext";
import { usePopUps } from "./PopUpContextDefinition";

/** A page with a button that shows numbered pop-ups and a dialog that can show one too. */
function Page() {
  const { show } = usePopUps();
  const shown = useRef(0);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [showerInDialog, setShowerInDialog] = useState(true);

  return (
    <>
      <button type="button" onClick={() => show(`Poruka ${(shown.current += 1)}`)}>Prikaži</button>
      <button type="button" onClick={() => setDialogOpen(true)}>Otvori</button>
      {dialogOpen && (
        <Dialog title="Probni dijalog" onEscape={() => setDialogOpen(false)}>
          <button type="button">Prvo</button>
          <button type="button" onClick={() => show("Iz dijaloga")}>Drugo</button>
          {showerInDialog && (
            <button
              type="button"
              onClick={() => {
                show("Iz dijaloga");
                setShowerInDialog(false);
              }}
            >
              Treće
            </button>
          )}
        </Dialog>
      )}
    </>
  );
}

/** Built as in the session content: the page and its dialogs, then the pop-ups. */
function renderPage() {
  render(
    <DialogLayerProvider>
      <PopUpProvider>
        <DialogUnderlay>
          <Page />
        </DialogUnderlay>
      </PopUpProvider>
    </DialogLayerProvider>,
  );
}

const advance = (ms: number) => act(() => vi.advanceTimersByTime(ms));
const popUp = (text: string) => within(popUpRegion()).getByText(text).closest<HTMLElement>(".pop-up")!;
const closeButton = (text: string) => within(popUp(text)).getByRole("button", { name: "Zatvori" });

// Exact fake time: events are fired directly, because user-event (through Testing Library's
// async wrapper) waits for a timer that only runs when time moves on its own.
describe("success pop-ups", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "setInterval", "clearInterval", "Date"] });
  });

  afterEach(() => {
    cleanup();
    vi.useRealTimers();
  });

  /** A button is focused by the mouse click that activates it, as in a browser. */
  const click = (element: HTMLElement) => {
    act(() => element.focus());
    fireEvent.click(element);
  };

  it("shows the message in a polite status region without moving focus", () => {
    renderPage();
    const trigger = screen.getByRole("button", { name: "Prikaži" });
    click(trigger);

    expect(popUpTexts()).toEqual(["Poruka 1"]);
    const region = popUpRegion();
    expect(region).toHaveAttribute("aria-atomic", "false");
    expect(region).toContainElement(closeButton("Poruka 1"));
    expect(trigger).toHaveFocus();
  });

  it("disappears 5 seconds after it appears, not earlier", () => {
    renderPage();
    click(screen.getByRole("button", { name: "Prikaži" }));

    advance(4_999);
    expect(popUpTexts()).toEqual(["Poruka 1"]);

    advance(1);
    expect(popUpTexts()).toEqual([]);
  });

  it("closes at once on its ✕", () => {
    renderPage();
    click(screen.getByRole("button", { name: "Prikaži" }));

    click(closeButton("Poruka 1"));

    expect(popUpTexts()).toEqual([]);
  });

  it("stays while the pointer is over it, then continues with the time that was left", () => {
    renderPage();
    click(screen.getByRole("button", { name: "Prikaži" }));
    advance(2_000);

    fireEvent.pointerEnter(popUp("Poruka 1"));
    advance(60_000);
    expect(popUpTexts()).toEqual(["Poruka 1"]);

    fireEvent.pointerLeave(popUp("Poruka 1"));
    advance(2_999);
    expect(popUpTexts()).toEqual(["Poruka 1"]);
    advance(1);
    expect(popUpTexts()).toEqual([]);
  });

  it("stays while its ✕ has focus, then continues with the time that was left", () => {
    renderPage();
    const trigger = screen.getByRole("button", { name: "Prikaži" });
    click(trigger);
    advance(1_000);

    act(() => closeButton("Poruka 1").focus());
    advance(60_000);
    expect(popUpTexts()).toEqual(["Poruka 1"]);

    act(() => trigger.focus());
    advance(3_999);
    expect(popUpTexts()).toEqual(["Poruka 1"]);
    advance(1);
    expect(popUpTexts()).toEqual([]);
  });

  it("stacks several pop-ups newest on top, each with its own timer", () => {
    renderPage();
    const trigger = screen.getByRole("button", { name: "Prikaži" });
    click(trigger);
    advance(1_000);
    click(trigger);

    expect(popUpTexts()).toEqual(["Poruka 2", "Poruka 1"]);
    expect(trigger).toHaveFocus();

    advance(4_000);
    expect(popUpTexts()).toEqual(["Poruka 2"]);
    advance(1_000);
    expect(popUpTexts()).toEqual([]);
  });
});

// Real mouse clicks through user-event, on real time: each test ends well within 5 seconds.
describe("focus after a mouse click on a pop-up's ✕", () => {
  afterEach(() => cleanup());

  it("returns to the page element that had it before", async () => {
    renderPage();
    const user = userEvent.setup();
    const trigger = screen.getByRole("button", { name: "Prikaži" });
    await user.click(trigger);

    const close = closeButton("Poruka 1");
    await user.click(close);

    expect(close).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
  });

  it("returns into the open dialog, to the control that had it before", async () => {
    renderPage();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Otvori" }));
    const dialog = screen.getByRole("dialog", { name: "Probni dijalog" });
    const shower = within(dialog).getByRole("button", { name: "Drugo" });
    await user.click(shower);

    // The pop-up stays above the open dialog and its ✕ takes a mouse click.
    await user.click(closeButton("Iz dijaloga"));

    expect(popUpTexts()).toEqual([]);
    expect(screen.getByRole("dialog", { name: "Probni dijalog" })).toBeInTheDocument();
    expect(shower).toHaveFocus();
  });

  it("goes to where the open dialog puts it when it opens, if that control is gone", async () => {
    renderPage();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Otvori" }));
    const dialog = screen.getByRole("dialog", { name: "Probni dijalog" });
    await user.click(within(dialog).getByRole("button", { name: "Treće" }));
    expect(within(dialog).queryByRole("button", { name: "Treće" })).not.toBeInTheDocument();

    await user.click(closeButton("Iz dijaloga"));

    expect(popUpTexts()).toEqual([]);
    expect(within(dialog).getByRole("button", { name: "Prvo" })).toHaveFocus();
  });
});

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
  items: [row("administrator", { role: "Administrator" }), row("marko", { isLockedOut: true })],
  page: 1,
  pageSize: 25,
  totalCount: 2,
  totalPages: 1,
  activeAccountCount: 2,
};

const unlocked: User = { ...row("marko"), concurrencyStamp: "stamp-2" };
const unlockedText = "Nalog marko je otključan.";

// The first render of a test file can be slow; the app tests drive the whole user list.
describe("success pop-ups as private content", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;
  let clock: ReturnType<typeof installTestClock>;
  let server: ReturnType<typeof createSessionServer>;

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

  /** Unlocks marko on the user list and keeps the pointer over the pop-up, so it stays. */
  async function startWithPopUp() {
    server = createSessionServer();
    server.on("get /users", (config) => reply(config, { status: 200, data: list }));
    server.on("post /users/id-marko/unlock", (config) => reply(config, { status: 200, data: unlocked }));
    api.defaults.adapter = server.adapter;
    const renewedBy = trackActivityRenewal();
    renderApp("/korisnici");
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    await findActiveAccountCount(2, { timeout: 10_000 });

    await renewedBy(server, async () => {
      await chooseRowMenuItem(getUserRow("marko"), "Otključaj", user);
      const dialog = screen.getByRole("dialog", { name: "Otključavanje korisnika" });
      await user.click(within(dialog).getByRole("button", { name: "Otključaj" }));
      await waitFor(() => expect(popUpTexts()).toEqual([unlockedText]));
    });
    await user.hover(popUp(unlockedText));
    return user;
  }

  it("is hidden with the private content while Provera sesije is shown", async () => {
    await startWithPopUp();
    server.state.offline = true;

    await clock.advance(31 * 60_000);

    await screen.findByRole("alertdialog", { name: "Provera sesije" });
    // Still kept (the pointer holds it), but inert and hidden under the check screen.
    const kept = screen.getByText(unlockedText);
    expect(kept.closest(".session-content[inert][aria-hidden='true']")).not.toBeNull();
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });

  it("is removed on sign-out", async () => {
    const user = await startWithPopUp();
    server.on("post /auth/sign-out", (config) => reply(config, { status: 204 }));
    expect(popUpTexts()).toEqual([unlockedText]);

    await user.click(screen.getByRole("button", { name: "Odjavi se" }));

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.queryByText(unlockedText)).not.toBeInTheDocument();
  });
});
