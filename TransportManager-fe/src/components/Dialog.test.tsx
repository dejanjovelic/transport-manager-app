import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { StrictMode, useState } from "react";
import { UserMinus } from "lucide-react";
import { describe, expect, it, vi } from "vitest";
import { expectDialogIcon } from "../test/dialogIcon";
import { Dialog } from "./Dialog";
import { DialogLayerProvider, DialogUnderlay } from "./DialogLayer";

/** A page with an opener and one dialog, or a second dialog stacked on the first. */
function Harness({ stacked = false }: { stacked?: boolean }) {
  const [open, setOpen] = useState(false);
  const [second, setSecond] = useState(false);
  return (
    <DialogLayerProvider>
      <DialogUnderlay>
        <button type="button">Ispred</button>
        <button type="button" onClick={() => setOpen(true)}>Otvori</button>
        {open && (
          <Dialog title="Prvi" onEscape={() => setOpen(false)}>
            <input aria-label="Polje" />
            <button type="button" disabled>Onemogućeno</button>
            <button type="button" onClick={() => setSecond(true)}>Drugi dijalog</button>
            <button type="button" onClick={() => setOpen(false)}>Zatvori</button>
          </Dialog>
        )}
        {stacked && second && (
          <Dialog title="Drugi" onEscape={() => setSecond(false)}>
            <button type="button" onClick={() => setSecond(false)}>Zatvori drugi</button>
            <button type="button">Još jedno</button>
          </Dialog>
        )}
      </DialogUnderlay>
    </DialogLayerProvider>
  );
}

async function open(stacked = false) {
  render(<Harness stacked={stacked} />);
  await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
  return screen.getByRole("dialog", { name: "Prvi" });
}

const underlay = () => document.querySelector(".dialog-underlay")!;

describe("page scroll lock", () => {
  const locked = () => document.documentElement.classList.contains("dialog-open");

  it("locks the page while a dialog is open and unlocks it only when the last one closes", async () => {
    await open(true);
    expect(locked()).toBe(true);

    await userEvent.click(screen.getByRole("button", { name: "Drugi dijalog" }));
    await userEvent.click(screen.getByRole("button", { name: "Zatvori drugi" }));
    expect(locked()).toBe(true);

    await userEvent.click(screen.getByRole("button", { name: "Zatvori" }));
    expect(locked()).toBe(false);
  });

  it("unlocks the page when the screen with an open dialog goes away", async () => {
    await open();
    expect(locked()).toBe(true);

    cleanup();

    expect(locked()).toBe(false);
  });
});

describe("dialog focus containment", () => {
  it("focuses the first control on open", async () => {
    await open();

    expect(screen.getByLabelText("Polje")).toHaveFocus();
  });

  it("moves Tab from the last control to the first and Shift+Tab from the first to the last", async () => {
    await open();

    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Drugi dijalog" })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Zatvori" })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByLabelText("Polje")).toHaveFocus();

    await userEvent.tab({ shift: true });
    expect(screen.getByRole("button", { name: "Zatvori" })).toHaveFocus();
  });

  it("skips disabled controls", async () => {
    await open();

    await userEvent.tab();

    expect(screen.getByRole("button", { name: "Onemogućeno", hidden: true })).not.toHaveFocus();
    expect(screen.getByRole("button", { name: "Drugi dijalog" })).toHaveFocus();
  });

  it("brings focus from outside the dialog back to its first control on Tab", async () => {
    await open();
    (document.activeElement as HTMLElement).blur();
    expect(document.body).toHaveFocus();

    await userEvent.tab();

    expect(screen.getByLabelText("Polje")).toHaveFocus();
  });

  it("makes the page underneath inert while open, and not after close", async () => {
    const dialog = await open();

    expect(underlay()).toHaveAttribute("inert");
    expect(underlay()).toHaveAttribute("aria-hidden", "true");
    expect(underlay()).not.toContainElement(dialog);

    await userEvent.click(screen.getByRole("button", { name: "Zatvori" }));

    expect(underlay()).not.toHaveAttribute("inert");
    expect(underlay()).not.toHaveAttribute("aria-hidden");
  });

  it("returns focus to the opener when it closes", async () => {
    await open();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Otvori" })).toHaveFocus();
  });

  it("traps focus only in the top dialog and keeps the page inert until both close", async () => {
    await open(true);
    await userEvent.click(screen.getByRole("button", { name: "Drugi dijalog" }));
    const second = screen.getByRole("dialog", { name: "Drugi" });
    expect(screen.getByRole("button", { name: "Zatvori drugi" })).toHaveFocus();

    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Još jedno" })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Zatvori drugi" })).toHaveFocus();
    // Escape closes only the top dialog.
    await userEvent.keyboard("{Escape}");
    expect(second).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Prvi" })).toBeInTheDocument();
    expect(underlay()).toHaveAttribute("inert");
    // The second dialog's opener is in the first dialog, so focus goes back there.
    expect(screen.getByRole("button", { name: "Drugi dijalog" })).toHaveFocus();

    await userEvent.click(screen.getByRole("button", { name: "Zatvori" }));
    expect(underlay()).not.toHaveAttribute("inert");
  });
});

describe("dialog icon", () => {
  function IconHarness({ icon }: { icon: boolean }) {
    const [open, setOpen] = useState(false);
    return (
      <DialogLayerProvider>
        <DialogUnderlay>
          <button type="button" onClick={() => setOpen(true)}>Otvori</button>
          {open && (
            <Dialog title="Potvrda" icon={icon ? UserMinus : undefined} tone="warn">
              <p>Tekst</p>
              <button type="button">U redu</button>
            </Dialog>
          )}
        </DialogUnderlay>
      </DialogLayerProvider>
    );
  }

  async function openWith(icon: boolean) {
    const rendered = render(<IconHarness icon={icon} />);
    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
    return { ...rendered, dialog: screen.getByRole("dialog") };
  }

  it("draws the icon circle above the title, hidden from screen readers", async () => {
    const { dialog } = await openWith(true);

    expectDialogIcon(dialog, "user-minus", "warn");
  });

  it("leaves the accessible name, description, and first focus as without an icon", async () => {
    const { dialog: plain, unmount } = await openWith(false);
    const without = {
      describedBy: plain.getAttribute("aria-describedby"),
      focused: document.activeElement?.textContent,
    };
    expect(plain).toHaveAccessibleName("Potvrda");
    expect(plain.querySelector(".dialog__icon")).toBeNull();
    unmount();

    const { dialog: withIcon } = await openWith(true);

    expect(withIcon).toHaveAccessibleName("Potvrda");
    expect(withIcon.getAttribute("aria-describedby")).toBe(without.describedBy);
    expect(withIcon).toHaveAccessibleDescription("");
    expect(document.activeElement?.textContent).toBe(without.focused);
    expect(screen.getByRole("button", { name: "U redu" })).toHaveFocus();
  });
});

describe("side panel", () => {
  /** A page with an opener and a panel whose body has a field, or no controls while loading. */
  function PanelHarness({ loading = false }: { loading?: boolean }) {
    const [open, setOpen] = useState(false);
    const [saving, setSaving] = useState(false);
    const close = saving ? undefined : () => setOpen(false);
    return (
      <DialogLayerProvider>
        <DialogUnderlay>
          <button type="button" onClick={() => setOpen(true)}>Otvori</button>
          {open && (
            <Dialog title="Panel" variant="panel" icon={UserMinus} onEscape={close}>
              {loading ? (
                <p>Učitavanje...</p>
              ) : (
                <form>
                  <input aria-label="Polje" />
                  <div className="dialog-actions">
                    <button type="button" disabled={saving} onClick={close}>Otkaži</button>
                    <button type="button" onClick={() => setSaving(true)}>Sačuvaj</button>
                  </div>
                </form>
              )}
            </Dialog>
          )}
        </DialogUnderlay>
      </DialogLayerProvider>
    );
  }

  async function openPanel(loading = false) {
    render(<PanelHarness loading={loading} />);
    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
    return screen.getByRole("dialog", { name: "Panel" });
  }

  const closeButton = () => screen.getByRole("button", { name: "Zatvori" });

  it("is a modal dialog named by its title, with the ✕ Zatvori in its header and no icon circle", async () => {
    const panel = await openPanel();

    expect(panel).toHaveAttribute("aria-modal", "true");
    expect(panel).toHaveClass("dialog--panel");
    expect(panel.parentElement).toHaveClass("dialog-backdrop--panel");
    expect(panel.querySelector(".dialog__icon")).toBeNull();
    const header = panel.querySelector(".dialog__header")!;
    expect(header).toContainElement(screen.getByRole("heading", { name: "Panel" }));
    expect(header).toContainElement(closeButton());
    expect(closeButton().querySelector("svg")).toHaveAttribute("aria-hidden", "true");
    expect(panel.querySelector(".dialog__body")).toContainElement(screen.getByLabelText("Polje"));
  });

  it("focuses the first control of its body, not the ✕, without scrolling", async () => {
    const focus = vi.spyOn(HTMLElement.prototype, "focus");

    await openPanel();

    expect(screen.getByLabelText("Polje")).toHaveFocus();
    expect(closeButton()).not.toHaveFocus();
    const call = focus.mock.calls.findIndex((_, index) => focus.mock.instances[index] === screen.getByLabelText("Polje"));
    expect(focus.mock.calls[call]).toEqual([{ preventScroll: true }]);
    focus.mockRestore();
  });

  it("focuses the panel itself, not the ✕, while its body has no controls", async () => {
    const panel = await openPanel(true);

    expect(panel).toHaveFocus();
    expect(closeButton()).not.toHaveFocus();
  });

  it("reaches the ✕ by Tab after the last control and by Shift+Tab from the first", async () => {
    await openPanel();

    await userEvent.tab();
    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Sačuvaj" })).toHaveFocus();
    await userEvent.tab();
    expect(closeButton()).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByLabelText("Polje")).toHaveFocus();
    await userEvent.tab({ shift: true });
    expect(closeButton()).toHaveFocus();
  });

  it("closes on ✕ and on Escape, and returns focus to the opener", async () => {
    await openPanel();

    await userEvent.click(closeButton());
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Otvori" })).toHaveFocus();
    expect(underlay()).not.toHaveAttribute("inert");

    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("does not close on a click on the dimmed area, and keeps the page behind inert", async () => {
    const panel = await openPanel();

    await userEvent.click(panel.parentElement!);

    expect(screen.getByRole("dialog", { name: "Panel" })).toBeInTheDocument();
    expect(underlay()).toHaveAttribute("inert");
    expect(underlay()).not.toContainElement(panel);
  });

  it("disables the ✕ and ignores Escape without a close handler", async () => {
    await openPanel();

    await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));

    expect(closeButton()).toBeDisabled();
    await userEvent.click(closeButton());
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: "Panel" })).toBeInTheDocument();
  });

  it("leaves a centred dialog without a ✕", async () => {
    await open();

    expect(screen.getByRole("dialog", { name: "Prvi" }).querySelector(".dialog__close")).toBeNull();
    expect(screen.getByRole("dialog", { name: "Prvi" })).not.toHaveClass("dialog--panel");
  });
});

// main.tsx renders the app in StrictMode, which in development runs each effect twice (mount,
// cleanup, mount). The opener must survive that, or focus is lost when the dialog closes.
describe("focus return under StrictMode", () => {
  it("returns focus to the opener after Escape in a centred dialog", async () => {
    render(<StrictMode><Harness /></StrictMode>);
    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
    expect(screen.getByLabelText("Polje")).toHaveFocus();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Otvori" })).toHaveFocus();
  });

  it("returns focus to the opener after a button in a centred dialog closes it", async () => {
    render(<StrictMode><Harness /></StrictMode>);
    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));

    await userEvent.click(screen.getByRole("button", { name: "Zatvori" }));

    expect(screen.getByRole("button", { name: "Otvori" })).toHaveFocus();
  });

  it("returns focus to the opener after the panel's ✕ and after Escape", async () => {
    render(
      <StrictMode>
        <DialogLayerProvider>
          <DialogUnderlay>
            <PanelOpener />
          </DialogUnderlay>
        </DialogLayerProvider>
      </StrictMode>,
    );
    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
    expect(screen.getByLabelText("Polje")).toHaveFocus();

    await userEvent.click(screen.getByRole("button", { name: "Zatvori" }));
    expect(screen.getByRole("button", { name: "Otvori" })).toHaveFocus();

    await userEvent.click(screen.getByRole("button", { name: "Otvori" }));
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("button", { name: "Otvori" })).toHaveFocus();
  });
});

function PanelOpener() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <button type="button" onClick={() => setOpen(true)}>Otvori</button>
      {open && (
        <Dialog title="Panel" variant="panel" onEscape={() => setOpen(false)}>
          <input aria-label="Polje" />
        </Dialog>
      )}
    </>
  );
}
