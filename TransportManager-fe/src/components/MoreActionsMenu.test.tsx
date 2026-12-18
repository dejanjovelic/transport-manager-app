import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { MoreActionsMenu, type MoreActionsMenuItem } from "./MoreActionsMenu";
import { RuleBlockedButton } from "./RuleBlockedButton";
import { setOpenPopup } from "../utils/openPopup";

const blockedReason = "Radnja nije dozvoljena.";

function renderMenus() {
  const first = vi.fn();
  const third = vi.fn();
  const items: MoreActionsMenuItem[] = [
    { label: "Prva", blockedReason: null, onSelect: first },
    { label: "Druga", blockedReason, onSelect: vi.fn() },
    { label: "Treća", blockedReason: null, onSelect: third },
  ];
  const before = vi.fn();
  const after = vi.fn();
  render(
    <div>
      <table>
        <tbody>
          <tr>
            <td>
              <button type="button" onClick={before}>Pre</button>
              <MoreActionsMenu menuId="menu-a" items={items} />
            </td>
          </tr>
          <tr>
            <td>
              <button type="button" onClick={after}>Posle</button>
              <RuleBlockedButton blockedReason="Razlog dugmeta." reasonId="row-reason" onClick={vi.fn()}>
                Blokirano
              </RuleBlockedButton>
              <MoreActionsMenu menuId="menu-b" items={[{ label: "Jedina", blockedReason: null, onSelect: vi.fn() }]} />
            </td>
          </tr>
        </tbody>
      </table>
      <p>Prazno mesto</p>
    </div>,
  );
  const [buttonA, buttonB] = screen.getAllByRole("button", { name: "Još" });
  return { first, third, before, after, buttonA, buttonB };
}

const menuItem = (name: string) => screen.getByRole("menuitem", { name });
const openMenu = () => screen.queryByRole("menu");
const tap = (target: Element) => userEvent.pointer({ keys: "[TouchA]", target });

afterEach(() => {
  vi.restoreAllMocks();
});

describe("more-actions menu", () => {
  it("is a closed menu button named Još, with the arrow hidden from screen readers", () => {
    const { buttonA } = renderMenus();

    expect(buttonA).toHaveAttribute("aria-haspopup", "menu");
    expect(buttonA).toHaveAttribute("aria-expanded", "false");
    expect(buttonA.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
    expect(openMenu()).not.toBeInTheDocument();
  });

  it("opens on a click with focus on the first item but without the keyboard focus ring", async () => {
    const { buttonA } = renderMenus();

    await userEvent.click(buttonA);

    const menu = screen.getByRole("menu", { name: "Još" });
    expect(buttonA).toHaveAttribute("aria-expanded", "true");
    expect(buttonA).toHaveAttribute("aria-controls", menu.id);
    expect(screen.getAllByRole("menuitem").map((item) => item.textContent)).toEqual(["Prva", `Druga${blockedReason}`, "Treća"]);
    expect(menuItem("Prva")).toHaveFocus();
    expect(menu).toHaveAttribute("data-input", "pointer");

    await userEvent.click(buttonA);
    expect(openMenu()).not.toBeInTheDocument();
    expect(buttonA).toHaveAttribute("aria-expanded", "false");
  });

  it("opens on a tap with focus on the first item", async () => {
    const { buttonA } = renderMenus();

    await tap(buttonA);

    expect(menuItem("Prva")).toHaveFocus();
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "pointer");
  });

  it.each(["{Enter}", " "])("opens with %s on the first item, with the focus ring", async (key) => {
    const { buttonA } = renderMenus();
    buttonA.focus();

    await userEvent.keyboard(key);

    expect(menuItem("Prva")).toHaveFocus();
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "keyboard");
  });

  it("opens with Down on the first item and with Up on the last item", async () => {
    const { buttonA } = renderMenus();
    buttonA.focus();

    await userEvent.keyboard("{ArrowDown}");
    expect(menuItem("Prva")).toHaveFocus();
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "keyboard");

    await userEvent.keyboard("{Escape}");
    await userEvent.keyboard("{ArrowUp}");
    expect(menuItem("Treća")).toHaveFocus();
  });

  it("moves with the arrow keys through every item, blocked ones included, wrapping, and with Home and End", async () => {
    const { buttonA } = renderMenus();
    buttonA.focus();
    await userEvent.keyboard("{Enter}");

    await userEvent.keyboard("{ArrowDown}");
    expect(menuItem("Druga")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    expect(menuItem("Treća")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    expect(menuItem("Prva")).toHaveFocus();
    await userEvent.keyboard("{ArrowUp}");
    expect(menuItem("Treća")).toHaveFocus();
    await userEvent.keyboard("{Home}");
    expect(menuItem("Prva")).toHaveFocus();
    await userEvent.keyboard("{End}");
    expect(menuItem("Treća")).toHaveFocus();
  });

  it("closes on Escape and returns focus to Još", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    await userEvent.keyboard("{ArrowDown}");

    await userEvent.keyboard("{Escape}");

    expect(openMenu()).not.toBeInTheDocument();
    expect(buttonA).toHaveFocus();
  });

  // Firefox shows no :focus-visible ring on focus moved by script when the menu was used with a
  // mouse, so Još marks the ring itself after a keyboard close.
  it("shows Još's focus ring after Escape, also when the menu was opened and used with a mouse", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    await userEvent.hover(menuItem("Druga"));
    await userEvent.click(menuItem("Druga"));

    await userEvent.keyboard("{Escape}");

    expect(buttonA).toHaveFocus();
    expect(buttonA).toHaveAttribute("data-focus-ring", "true");
  });

  it("shows Još's focus ring after a click on Još and Escape right away", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "pointer");

    await userEvent.keyboard("{Escape}");

    expect(openMenu()).not.toBeInTheDocument();
    expect(buttonA).toHaveFocus();
    expect(buttonA).toHaveAttribute("data-focus-ring", "true");
  });

  it("drops Još's focus ring when focus leaves it", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    await userEvent.keyboard("{Escape}");

    await userEvent.tab();

    expect(buttonA).not.toHaveAttribute("data-focus-ring");
  });

  it("closes on Tab and moves to the control after Još", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    await userEvent.keyboard("{ArrowDown}");

    await userEvent.tab();

    expect(openMenu()).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Posle" })).toHaveFocus();
  });

  it("closes on Shift+Tab and moves to Još", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    await userEvent.keyboard("{End}");

    await userEvent.tab({ shift: true });

    expect(openMenu()).not.toBeInTheDocument();
    expect(buttonA).toHaveFocus();
    expect(buttonA).toHaveAttribute("data-focus-ring", "true");
  });

  it("moves focus to the item under the mouse, so only that item is highlighted", async () => {
    const { buttonA } = renderMenus();
    buttonA.focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "keyboard");

    await userEvent.hover(menuItem("Treća"));

    expect(menuItem("Treća")).toHaveFocus();
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "pointer");

    await userEvent.keyboard("{ArrowUp}");
    expect(menuItem("Druga")).toHaveFocus();
    expect(screen.getByRole("menu")).toHaveAttribute("data-input", "keyboard");
  });

  it("closes before running the chosen action, with focus back on Još", async () => {
    const { buttonA, first } = renderMenus();
    let focusWhenRun: Element | null = null;
    first.mockImplementation(() => {
      focusWhenRun = document.activeElement;
    });
    await userEvent.click(buttonA);

    await userEvent.click(menuItem("Prva"));

    expect(first).toHaveBeenCalledTimes(1);
    // When the action runs (and a dialog would take note of what had focus), focus is on Još.
    expect(focusWhenRun).toBe(buttonA);
    expect(openMenu()).not.toBeInTheDocument();
    expect(buttonA).toHaveFocus();
    expect(buttonA).not.toHaveAttribute("data-focus-ring");
  });

  it.each(["{Enter}", " "])("runs an allowed item with %s", async (key) => {
    const { buttonA, third } = renderMenus();
    buttonA.focus();
    await userEvent.keyboard("{Enter}{End}");

    await userEvent.keyboard(key);

    expect(third).toHaveBeenCalledTimes(1);
    expect(openMenu()).not.toBeInTheDocument();
  });

  it("keeps a blocked item, greyed out with its reason as visible text, and choosing it does nothing", async () => {
    const { buttonA } = renderMenus();
    await userEvent.click(buttonA);
    const blocked = menuItem("Druga");

    expect(blocked).toHaveAttribute("aria-disabled", "true");
    expect(blocked).not.toBeDisabled();
    expect(blocked).toHaveAccessibleDescription(blockedReason);
    expect(screen.getByText(blockedReason)).toBeVisible();
    expect(menuItem("Prva")).not.toHaveAttribute("aria-disabled");
    expect(menuItem("Prva")).not.toHaveAccessibleDescription();

    await userEvent.click(blocked);
    expect(blocked).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    await userEvent.keyboard(" ");
    await tap(blocked);
    expect(screen.getByRole("menu")).toBeInTheDocument();
  });

  it("closes on a press outside, and the pressed control still works", async () => {
    const { buttonA, after } = renderMenus();
    await userEvent.click(buttonA);

    await userEvent.click(screen.getByText("Prazno mesto"));
    expect(openMenu()).not.toBeInTheDocument();

    await userEvent.click(buttonA);
    await userEvent.click(screen.getByRole("button", { name: "Posle" }));
    expect(openMenu()).not.toBeInTheDocument();
    expect(after).toHaveBeenCalledTimes(1);

    await userEvent.click(buttonA);
    await tap(screen.getByText("Prazno mesto"));
    expect(openMenu()).not.toBeInTheDocument();

    // A press that does not take focus away from the menu (for example on a scroll bar).
    await userEvent.click(buttonA);
    fireEvent.pointerDown(screen.getByText("Prazno mesto"));
    expect(openMenu()).not.toBeInTheDocument();
  });

  it("is one popup at a time with the other menus and the reason bubbles", async () => {
    const { buttonA, buttonB } = renderMenus();
    const blockedButton = screen.getByRole("button", { name: "Blokirano" });
    const bubble = document.getElementById("row-reason")!;

    await userEvent.click(buttonA);
    await userEvent.click(buttonB);
    expect(screen.getAllByRole("menu")).toHaveLength(1);
    expect(buttonA).toHaveAttribute("aria-expanded", "false");
    expect(buttonB).toHaveAttribute("aria-expanded", "true");

    await tap(blockedButton);
    expect(bubble).toBeVisible();
    expect(openMenu()).not.toBeInTheDocument();

    // From the keyboard, where no press closes the bubble first.
    blockedButton.focus();
    expect(bubble).toBeVisible();
    buttonA.focus();
    await userEvent.keyboard("{ArrowDown}");
    expect(bubble).not.toBeVisible();
    expect(screen.getByRole("menu")).toBeInTheDocument();
  });

  it("closes on a scroll that moves Još and on a window resize, but not on a scroll that leaves it in place", async () => {
    const { buttonA } = renderMenus();
    let top = 100;
    const rect = vi.spyOn(buttonA, "getBoundingClientRect").mockImplementation(
      () => ({ left: 300, top, width: 60, height: 34, right: 360, bottom: top + 34, x: 300, y: top, toJSON: () => ({}) }),
    );
    await userEvent.click(buttonA);

    fireEvent.scroll(document);
    expect(screen.getByRole("menu")).toBeInTheDocument();

    top = 80;
    fireEvent.scroll(document);
    expect(openMenu()).not.toBeInTheDocument();

    top = 100;
    await userEvent.click(buttonA);
    fireEvent(window, new Event("resize"));
    expect(openMenu()).not.toBeInTheDocument();
    rect.mockRestore();
  });

  describe("returns focus to Još when it closes while focus is inside it", () => {
    function mockButtonTop(button: HTMLElement) {
      const position = { top: 100 };
      vi.spyOn(button, "getBoundingClientRect").mockImplementation(() => ({
        left: 300,
        top: position.top,
        width: 60,
        height: 34,
        right: 360,
        bottom: position.top + 34,
        x: 300,
        y: position.top,
        toJSON: () => ({}),
      }));
      return position;
    }

    it("on a scroll that moves Još", async () => {
      const { buttonA } = renderMenus();
      const position = mockButtonTop(buttonA);
      await userEvent.click(buttonA);
      expect(menuItem("Prva")).toHaveFocus();

      position.top = 80;
      fireEvent.scroll(document);

      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();
    });

    it("on a window resize", async () => {
      const { buttonA } = renderMenus();
      await userEvent.keyboard("{Tab}{Tab}{Enter}");
      expect(menuItem("Prva")).toHaveFocus();

      fireEvent(window, new Event("resize"));

      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();
    });

    it("on a reason bubble opening under the mouse", async () => {
      const { buttonA } = renderMenus();
      const blockedButton = screen.getByRole("button", { name: "Blokirano" });
      await userEvent.click(buttonA);
      expect(menuItem("Prva")).toHaveFocus();

      await userEvent.hover(blockedButton);

      expect(document.getElementById("row-reason")).toBeVisible();
      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();
    });

    it("on another menu or bubble taking the open slot", async () => {
      const { buttonA, buttonB } = renderMenus();
      await userEvent.click(buttonA);

      // As when a bubble opens from a key press elsewhere while focus stays in this menu.
      act(() => setOpenPopup("row-reason"));

      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();
      expect(buttonB).not.toHaveFocus();
    });

    it("on a press on a spot of the page that takes no focus, by mouse and by touch", async () => {
      const { buttonA } = renderMenus();
      await userEvent.click(buttonA);

      await userEvent.click(screen.getByText("Prazno mesto"));
      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();

      await userEvent.click(buttonA);
      await tap(screen.getByText("Prazno mesto"));
      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();

      // A press that does not move focus at all (for example on a scroll bar).
      await userEvent.click(buttonA);
      fireEvent.pointerDown(screen.getByText("Prazno mesto"));
      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).toHaveFocus();
    });

    // Browsers can close the menu before the press moves focus: Još then gets focus first, and the
    // press on a spot that takes no focus blurs it. Još takes focus back until the press ends.
    it("also when the press blurs Još after the menu has closed", async () => {
      const { buttonA } = renderMenus();
      const empty = screen.getByText("Prazno mesto");
      await userEvent.click(buttonA);

      act(() => {
        fireEvent.pointerDown(empty);
      });
      expect(buttonA).toHaveFocus();
      act(() => buttonA.blur());
      expect(buttonA).toHaveFocus();

      fireEvent.click(empty);
      act(() => buttonA.blur());
      expect(buttonA).not.toHaveFocus();
    });

    it("on a press on a container that only code can focus, such as the side panel", async () => {
      render(
        <section tabIndex={-1} aria-label="Panel">
          <h2>Naslov panela</h2>
          <MoreActionsMenu menuId="menu-panel" items={[{ label: "Jedina", blockedReason: null, onSelect: vi.fn() }]} />
        </section>,
      );
      const button = screen.getByRole("button", { name: "Još" });
      await userEvent.click(button);

      await userEvent.click(screen.getByText("Naslov panela"));

      expect(openMenu()).not.toBeInTheDocument();
      expect(button).toHaveFocus();
    });

    it("but a press on another control takes focus there and reaches it", async () => {
      const { buttonA, after } = renderMenus();
      await userEvent.click(buttonA);

      await userEvent.click(screen.getByRole("button", { name: "Posle" }));

      expect(openMenu()).not.toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Posle" })).toHaveFocus();
      expect(after).toHaveBeenCalledTimes(1);
    });

    it("but not when focus was not inside it", async () => {
      const { buttonA } = renderMenus();
      await userEvent.click(buttonA);
      // Focus left without closing the menu, for example through a script.
      act(() => screen.getByRole("button", { name: "Posle" }).focus());
      expect(openMenu()).not.toBeInTheDocument();

      expect(screen.getByRole("button", { name: "Posle" })).toHaveFocus();
    });

    it("and Tab still moves on to the control after Još", async () => {
      const { buttonA } = renderMenus();
      await userEvent.click(buttonA);

      await userEvent.tab();

      expect(openMenu()).not.toBeInTheDocument();
      expect(buttonA).not.toHaveFocus();
      expect(screen.getByRole("button", { name: "Posle" })).toHaveFocus();
    });
  });

  it("opens upward near the window's bottom, placed before its first item is focused without scrolling", async () => {
    const { buttonA } = renderMenus();
    const windowHeight = window.innerHeight;
    const menuHeight = 150;
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) {
      const box = (left: number, top: number, width: number, height: number) =>
        ({ left, top, width, height, right: left + width, bottom: top + height, x: left, y: top, toJSON: () => ({}) }) as DOMRect;
      if (this === buttonA) {
        return box(900, windowHeight - 60, 60, 34);
      }
      if (this.getAttribute("role") === "menu") {
        return box(0, 0, 200, menuHeight);
      }
      return box(0, 0, 0, 0);
    });
    const focusCalls: { item: string | null; side: string | undefined; options: FocusOptions | undefined }[] = [];
    const focus = HTMLElement.prototype.focus;
    vi.spyOn(HTMLElement.prototype, "focus").mockImplementation(function (this: HTMLElement, options?: FocusOptions) {
      if (this.getAttribute("role") === "menuitem") {
        focusCalls.push({ item: this.textContent, side: this.closest<HTMLElement>("[role=menu]")?.dataset.side, options });
      }
      focus.call(this, options);
    });

    await userEvent.click(buttonA);

    const menu = screen.getByRole("menu");
    expect(menu).toHaveAttribute("data-side", "above");
    expect(menu.style.top).toBe(`${windowHeight - 60 - 6 - menuHeight}px`);
    expect(menu.style.left).toBe(`${900 + 60 - 200}px`);
    expect(focusCalls[0]).toEqual({ item: "Prva", side: "above", options: { preventScroll: true } });
  });

  it("closes when its row is removed", async () => {
    const items = [{ label: "Prva", blockedReason: null, onSelect: vi.fn() }];
    const { rerender } = render(<MoreActionsMenu menuId="menu-gone" items={items} />);
    await userEvent.click(screen.getByRole("button", { name: "Još" }));
    rerender(<p>Prazno</p>);
    rerender(<MoreActionsMenu menuId="menu-gone" items={items} />);

    expect(openMenu()).not.toBeInTheDocument();
  });
});
