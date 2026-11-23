import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { UserMinus } from "lucide-react";
import { describe, expect, it } from "vitest";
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
