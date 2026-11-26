import {
  useEffect,
  useLayoutEffect,
  useRef,
  useSyncExternalStore,
  type FocusEvent,
  type MouseEvent,
  type PointerEvent,
} from "react";
import { placeReasonBubble } from "./reasonBubblePlacement";

// Which reason bubble is open in the whole application: at most one, keyed by its reason id.
let openBubble: string | null = null;
const listeners = new Set<() => void>();

function setOpenBubble(id: string | null) {
  if (openBubble !== id) {
    openBubble = id;
    listeners.forEach((listener) => listener());
  }
}

function closeBubble(id: string) {
  if (openBubble === id) {
    setOpenBubble(null);
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

const getOpenBubble = () => openBubble;

// Whether the last input was a key rather than a pointer (mouse, finger, or pen). Browsers show
// `:focus-visible` after a key, and the bubble follows the same rule; recording it as well keeps
// that true where `:focus-visible` is only approximated, as in jsdom, which can miss a Tab.
let keyboardInput = false;
if (typeof document !== "undefined") {
  document.addEventListener(
    "keydown",
    (event) => {
      if (!event.altKey && !event.ctrlKey && !event.metaKey) {
        keyboardInput = true;
      }
    },
    true,
  );
  for (const type of ["pointerdown", "mousedown", "touchstart"]) {
    document.addEventListener(type, () => (keyboardInput = false), true);
  }
}

/** Whether focus on `element` came from the keyboard, as `:focus-visible` says for a button. */
function focusFromKeyboard(element: HTMLElement) {
  return element === document.activeElement && (keyboardInput || element.matches(":focus-visible"));
}

/** How long the bubble stays after the mouse leaves, so the pointer can move onto it. */
export const hoverLeaveDelayMs = 150;

/**
 * The reason bubble of an element that a rule blocks (a button, or later a status label). It
 * opens on mouse hover, on keyboard focus (as `:focus-visible`, so the focus a tap gives does
 * not open it), and on a tap, which toggles it; a mouse click changes nothing, and a click from
 * the keyboard (Enter or Space) only opens it. Only one bubble is open at a time. A tap or click elsewhere, Escape, focus
 * leaving the element, a scroll that moves it, and a window resize close it; Escape also keeps
 * it closed until the pointer leaves or focus moves away. While open, the bubble is placed
 * against the window, so no scrolling ancestor clips it, on `side` or else where it fits.
 *
 * The bubble element stays in the DOM while closed (`hidden`), so `aria-describedby` always
 * points to its text. With `enabled` false (no reason, or waiting for the server) it does
 * nothing.
 */
export function useReasonBubble<T extends HTMLElement>({
  reasonId,
  enabled,
  side,
}: {
  reasonId: string;
  enabled: boolean;
  side: "start" | "end";
}) {
  const open = useSyncExternalStore(subscribe, getOpenBubble, getOpenBubble) === reasonId && enabled;
  const wrapperRef = useRef<HTMLSpanElement>(null);
  const triggerRef = useRef<T>(null);
  const bubbleRef = useRef<HTMLSpanElement>(null);
  // Opened by a tap or from the keyboard, so it stays without hover or focus.
  const pinned = useRef(false);
  // The pointer type of the last press on the element, which tells a mouse click from a tap.
  const pressPointer = useRef<string | null>(null);
  // Closed by Escape or a second click: hover and focus do not reopen it until they end.
  const dismissed = useRef(false);
  const hovered = useRef(false);
  const leaveTimer = useRef<number | undefined>(undefined);
  const placedAt = useRef<{ left: number; top: number } | null>(null);

  const show = (pin: boolean) => {
    if (pin) {
      pinned.current = true;
      dismissed.current = false;
    }
    if (!dismissed.current) {
      setOpenBubble(reasonId);
    }
  };

  const hide = () => {
    pinned.current = false;
    closeBubble(reasonId);
  };

  const keyboardFocused = () => {
    const trigger = triggerRef.current;
    return trigger !== null && focusFromKeyboard(trigger);
  };

  // Placed against the window before paint each time it opens.
  useLayoutEffect(() => {
    const trigger = triggerRef.current;
    const bubble = bubbleRef.current;
    if (!open || !trigger || !bubble) {
      return;
    }
    const element = trigger.getBoundingClientRect();
    const size = bubble.getBoundingClientRect();
    const placement = placeReasonBubble(
      element,
      { width: size.width, height: size.height },
      {
        width: document.documentElement.clientWidth || window.innerWidth,
        height: document.documentElement.clientHeight || window.innerHeight,
      },
      side,
    );
    bubble.style.left = `${placement.left}px`;
    bubble.style.top = `${placement.top}px`;
    bubble.style.setProperty("--reason-bubble-arrow", `${placement.arrow}px`);
    bubble.dataset.side = placement.side;
    placedAt.current = { left: element.left, top: element.top };
  }, [open, side]);

  // The ways to close an open bubble that start outside the element.
  useEffect(() => {
    if (!open) {
      return;
    }
    const closeOnOutsidePress = (event: Event) => {
      if (!(event.target instanceof Node) || !wrapperRef.current?.contains(event.target)) {
        hide();
      }
    };
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        dismissed.current = true;
        hide();
      }
    };
    // Any scroll that moves the element (the page, or the table sideways). A scroll that leaves
    // it in place, such as the browser's own scroll of a newly focused element into view, which
    // ends before the bubble is placed, does not close it.
    const closeOnScroll = () => {
      const element = triggerRef.current?.getBoundingClientRect();
      if (!element || !placedAt.current || element.left !== placedAt.current.left || element.top !== placedAt.current.top) {
        hide();
      }
    };
    document.addEventListener("pointerdown", closeOnOutsidePress, true);
    document.addEventListener("keydown", closeOnEscape);
    document.addEventListener("scroll", closeOnScroll, true);
    window.addEventListener("resize", hide);
    return () => {
      document.removeEventListener("pointerdown", closeOnOutsidePress, true);
      document.removeEventListener("keydown", closeOnEscape);
      document.removeEventListener("scroll", closeOnScroll, true);
      window.removeEventListener("resize", hide);
    };
  });

  // A bubble whose element no longer has a reason, or is gone, does not stay open.
  useEffect(() => {
    if (!enabled) {
      closeBubble(reasonId);
    }
    return () => closeBubble(reasonId);
  }, [enabled, reasonId]);

  // A closed bubble is no longer kept open, also when another bubble replaced it, so a later
  // hover alone does not keep it.
  useEffect(() => {
    if (!open) {
      pinned.current = false;
    }
  }, [open]);

  useEffect(() => () => window.clearTimeout(leaveTimer.current), []);

  return {
    open,
    wrapperProps: {
      ref: wrapperRef,
      onPointerEnter: (event: PointerEvent) => {
        if (!enabled || event.pointerType !== "mouse") {
          return;
        }
        hovered.current = true;
        window.clearTimeout(leaveTimer.current);
        show(false);
      },
      onPointerLeave: (event: PointerEvent) => {
        if (!enabled || event.pointerType !== "mouse") {
          return;
        }
        hovered.current = false;
        dismissed.current = false;
        window.clearTimeout(leaveTimer.current);
        leaveTimer.current = window.setTimeout(() => {
          if (!pinned.current && !hovered.current && !keyboardFocused()) {
            closeBubble(reasonId);
          }
        }, hoverLeaveDelayMs);
      },
    },
    triggerProps: {
      ref: triggerRef,
      "aria-describedby": enabled ? reasonId : undefined,
      onPointerDown: (event: PointerEvent<T>) => {
        pressPointer.current = event.pointerType;
      },
      onFocus: (event: FocusEvent<T>) => {
        if (enabled && focusFromKeyboard(event.currentTarget)) {
          show(false);
        }
      },
      onBlur: () => {
        if (enabled) {
          dismissed.current = false;
          hide();
        }
      },
    },
    /**
     * The element's click: a tap (finger or pen) toggles the bubble; a mouse click changes
     * nothing, as the mouse shows it on hover; Enter or Space only opens it.
     */
    toggle: (event: MouseEvent) => {
      const pointer = pressPointer.current;
      pressPointer.current = null;
      if (!enabled) {
        return;
      }
      const fromKeyboard = event.detail === 0;
      if (pointer === "mouse" && !fromKeyboard) {
        return;
      }
      if (open && pinned.current && !fromKeyboard) {
        hide();
        dismissed.current = true;
      } else {
        show(true);
      }
    },
    bubbleProps: {
      ref: bubbleRef,
      id: reasonId,
      role: "tooltip",
      hidden: !open,
      // A press on the bubble keeps focus on its element, so the bubble stays open.
      onMouseDown: (event: MouseEvent) => event.preventDefault(),
    },
  };
}
