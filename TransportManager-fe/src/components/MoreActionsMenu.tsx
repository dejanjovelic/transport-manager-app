import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type MouseEvent,
  type PointerEvent,
} from "react";
import { ChevronDown, type LucideIcon } from "lucide-react";
import { placeMenu } from "../utils/menuPlacement";
import { closePopup, setOpenPopup, useIsOpenPopup } from "../utils/openPopup";

export interface MoreActionsMenuItem {
  label: string;
  icon?: LucideIcon;
  /** Why a rule blocks the action, shown as the item's second line; `null` when it is allowed. */
  blockedReason: string | null;
  onSelect: () => void;
}

/** Whether a press on `target` moves focus there (or, for a label, to its control). */
function takesFocusOnPress(target: EventTarget | null): boolean {
  return (
    target instanceof Element
    && target.closest("a[href], button, input, select, textarea, label, [tabindex], [contenteditable='true']") !== null
  );
}

/** Which item gets focus when the menu opens, and whether its focus ring shows. */
type Opening = { focus: "first" | "last"; input: "keyboard" | "pointer" };

/**
 * The `Još ▾` button of a list row and the menu of the row's less frequent actions. A blocked
 * action stays in the menu (`aria-disabled`), with its reason as visible text on a second line
 * linked through `aria-describedby`; choosing it does nothing.
 *
 * The menu follows the WAI-ARIA menu button pattern: Enter, Space, a click, or a tap opens it
 * on the first item, Down and Up on the button open it on the first or last item, the arrow
 * keys (which wrap), Home, and End move between items, and Escape closes it and returns focus
 * to the button. Tab closes it and moves on to the control after the button, Shift+Tab to the
 * button. After Escape or Shift+Tab the button shows its focus ring. A mouse moves focus to the item it is over, so only one item is highlighted, and the
 * focus ring shows only after a key.
 *
 * It is placed against the window (`position: fixed`), so no scrolling ancestor clips it,
 * opening upward when there is no room below. It stays right after the button in the DOM, so
 * the tab order is the button's. Only one menu or reason bubble is open at a time. A press
 * elsewhere closes it without stopping that press (as with the reason bubble), and so do a
 * scroll that moves the button and a window resize.
 *
 * When the menu closes for any reason while focus is inside it (a scroll, a resize, a reason
 * bubble opening, a press on the page), focus returns to the button; only a press on another
 * control takes focus to that control, as the press itself would.
 */
export function MoreActionsMenu({ menuId, items }: { menuId: string; items: MoreActionsMenuItem[] }) {
  const open = useIsOpenPopup(menuId);
  const [opening, setOpening] = useState<Opening>({ focus: "first", input: "pointer" });
  // Whether the last move in the open menu came from a key, which shows the focus ring.
  const [input, setInput] = useState<Opening["input"]>("pointer");
  // Whether Još shows its focus ring after a keyboard close. Focus moved there by script gets no
  // :focus-visible ring in Firefox when the menu was used with a mouse.
  const [buttonRing, setButtonRing] = useState(false);
  const wrapperRef = useRef<HTMLSpanElement>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const placedAt = useRef<{ left: number; top: number } | null>(null);
  // Whether focus is on one of the items, so that closing the menu must put it back on Još.
  const focusInMenu = useRef(false);
  // Set by a press outside on a spot that takes no focus: the browser then blurs Još again after
  // the menu has put focus there, and Još takes it back until that press has ended.
  const holdButtonFocus = useRef(false);
  const wasOpen = useRef(false);
  const buttonId = `${menuId}-button`;

  const show = (next: Opening) => {
    setOpening(next);
    setInput(next.input);
    setOpenPopup(menuId);
  };

  const close = () => closePopup(menuId);

  const closeToButton = (byKey: boolean) => {
    focusInMenu.current = false;
    buttonRef.current?.focus({ preventScroll: true });
    setButtonRing(byKey);
    close();
  };

  const menuItems = () => Array.from(menuRef.current?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? []);

  const focusItem = (item: HTMLElement | undefined) => item?.focus({ preventScroll: true });

  // Placed against the window before paint, and only then focused, so focusing never scrolls
  // the page (which would close the menu again).
  useLayoutEffect(() => {
    const button = buttonRef.current;
    const menu = menuRef.current;
    if (!open || !button || !menu) {
      return;
    }
    const rect = button.getBoundingClientRect();
    const size = menu.getBoundingClientRect();
    const placement = placeMenu(
      rect,
      { width: size.width, height: size.height },
      {
        width: document.documentElement.clientWidth || window.innerWidth,
        height: document.documentElement.clientHeight || window.innerHeight,
      },
    );
    menu.style.left = `${placement.left}px`;
    menu.style.top = `${placement.top}px`;
    menu.dataset.side = placement.side;
    placedAt.current = { left: rect.left, top: rect.top };
    const all = menuItems();
    focusItem(opening.focus === "first" ? all[0] : all.at(-1));
  }, [open, opening]);

  // Closed while focus was on an item (the items are gone now): focus goes back to Još.
  useLayoutEffect(() => {
    if (wasOpen.current && !open && focusInMenu.current) {
      focusInMenu.current = false;
      setButtonRing(false);
      buttonRef.current?.focus({ preventScroll: true });
    }
    wasOpen.current = open;
  }, [open]);

  // The ways to close an open menu that start outside it.
  useEffect(() => {
    if (!open) {
      return;
    }
    const closeOnOutsidePress = (event: Event) => {
      if (!(event.target instanceof Node) || !wrapperRef.current?.contains(event.target)) {
        if (takesFocusOnPress(event.target)) {
          // The pressed control takes focus, as the press itself would.
          focusInMenu.current = false;
        } else if (focusInMenu.current) {
          holdButtonFocus.current = true;
          document.addEventListener("click", () => (holdButtonFocus.current = false), { capture: true, once: true });
        }
        close();
      }
    };
    const closeOnScroll = () => {
      const rect = buttonRef.current?.getBoundingClientRect();
      if (!rect || !placedAt.current || rect.left !== placedAt.current.left || rect.top !== placedAt.current.top) {
        close();
      }
    };
    document.addEventListener("pointerdown", closeOnOutsidePress, true);
    document.addEventListener("scroll", closeOnScroll, true);
    window.addEventListener("resize", close);
    return () => {
      document.removeEventListener("pointerdown", closeOnOutsidePress, true);
      document.removeEventListener("scroll", closeOnScroll, true);
      window.removeEventListener("resize", close);
    };
  });

  // A menu whose row is gone does not stay open.
  useEffect(() => () => closePopup(menuId), [menuId]);

  const onButtonClick = (event: MouseEvent) => {
    if (open) {
      close();
    } else {
      show({ focus: "first", input: event.detail === 0 ? "keyboard" : "pointer" });
    }
  };

  const onButtonKeyDown = (event: KeyboardEvent) => {
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      show({ focus: event.key === "ArrowDown" ? "first" : "last", input: "keyboard" });
    }
  };

  const onMenuKeyDown = (event: KeyboardEvent) => {
    const all = menuItems();
    const index = all.indexOf(document.activeElement as HTMLElement);
    const move = (target: HTMLElement | undefined) => {
      event.preventDefault();
      setInput("keyboard");
      focusItem(target);
    };
    switch (event.key) {
      case "ArrowDown":
        move(all[(index + 1) % all.length]);
        break;
      case "ArrowUp":
        move(all[(index - 1 + all.length) % all.length]);
        break;
      case "Home":
        move(all[0]);
        break;
      case "End":
        move(all.at(-1));
        break;
      case "Escape":
        event.preventDefault();
        closeToButton(true);
        break;
      case "Tab":
        // Tab needs nothing here: the items are not in the tab order and the menu follows the
        // button in the DOM, so the browser moves on to the control after the button, and
        // focus leaving the menu closes it.
        if (event.shiftKey) {
          event.preventDefault();
          closeToButton(true);
        }
        break;
    }
  };

  return (
    <span
      className="more-actions"
      ref={wrapperRef}
      onBlur={(event) => {
        if (open && !(event.relatedTarget instanceof Node && wrapperRef.current?.contains(event.relatedTarget))) {
          close();
        }
      }}
    >
      <button
        type="button"
        ref={buttonRef}
        id={buttonId}
        className="ghost more-actions__button"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        data-focus-ring={buttonRing || undefined}
        onBlur={(event) => {
          setButtonRing(false);
          if (holdButtonFocus.current && event.relatedTarget === null) {
            event.currentTarget.focus({ preventScroll: true });
          } else {
            holdButtonFocus.current = false;
          }
        }}
        onClick={onButtonClick}
        onKeyDown={onButtonKeyDown}
      >
        Još
        <ChevronDown aria-hidden="true" />
      </button>
      {open && (
        <div
          ref={menuRef}
          id={menuId}
          role="menu"
          aria-labelledby={buttonId}
          className="more-actions__menu"
          data-input={input}
          onKeyDown={onMenuKeyDown}
          onFocus={() => (focusInMenu.current = true)}
          onBlur={(event) => {
            // Focus moved on to a control (Tab, Shift+Tab, a press). When the focused item is
            // removed, or the window loses focus, there is no such control, and focus stays "inside".
            if (event.relatedTarget instanceof Node && !event.currentTarget.contains(event.relatedTarget)) {
              focusInMenu.current = false;
            }
          }}
        >
          {items.map((item, index) => {
            const itemId = `${menuId}-item-${index}`;
            const blocked = item.blockedReason !== null;
            const Icon = item.icon;
            return (
              <button
                key={item.label}
                type="button"
                role="menuitem"
                tabIndex={-1}
                className="more-actions__item"
                aria-disabled={blocked ? true : undefined}
                aria-labelledby={`${itemId}-label`}
                aria-describedby={blocked ? `${itemId}-reason` : undefined}
                onPointerMove={(event: PointerEvent<HTMLButtonElement>) => {
                  if (event.pointerType === "mouse") {
                    setInput("pointer");
                    if (document.activeElement !== event.currentTarget) {
                      focusItem(event.currentTarget);
                    }
                  }
                }}
                onClick={() => {
                  if (blocked) {
                    return;
                  }
                  // The menu closes, with focus back on its button, before the dialog opens, so
                  // the dialog returns focus to the button when it closes.
                  closeToButton(false);
                  item.onSelect();
                }}
              >
                {Icon && <Icon aria-hidden="true" />}
                <span className="more-actions__text">
                  <span id={`${itemId}-label`} className="more-actions__label">{item.label}</span>
                  {blocked && (
                    <span id={`${itemId}-reason`} className="more-actions__reason">{item.blockedReason}</span>
                  )}
                </span>
              </button>
            );
          })}
        </div>
      )}
    </span>
  );
}
