import { useLayoutEffect, useRef, type KeyboardEvent } from "react";
import { StickyNote } from "lucide-react";
import { useReasonBubble } from "../utils/useReasonBubble";

/** One line of the note's text, in pixels: its line height, else 1.35 times its font size. */
function lineHeight(element: HTMLElement) {
  const style = getComputedStyle(element);
  const line = parseFloat(style.lineHeight);
  if (Number.isFinite(line) && line > 0) {
    return line;
  }
  const font = parseFloat(style.fontSize);
  return Number.isFinite(font) && font > 0 ? font * 1.35 : 16;
}

/**
 * Where a key scrolls the note's text, or `null` for a key that does not scroll it. Down and Up
 * move one line, Page Down and Page Up the visible height less one line (the overlap browsers
 * keep), and Home and End go to the start and the end.
 */
function scrollTarget(key: string, text: HTMLElement): number | null {
  const line = lineHeight(text);
  const page = Math.max(text.clientHeight - line, line);
  switch (key) {
    case "ArrowDown":
      return text.scrollTop + line;
    case "ArrowUp":
      return text.scrollTop - line;
    case "PageDown":
      return text.scrollTop + page;
    case "PageUp":
      return text.scrollTop - page;
    case "Home":
      return 0;
    case "End":
      return text.scrollHeight - text.clientHeight;
    default:
      return null;
  }
}

/**
 * The note icon button after a driver's name, which opens the full note in a bubble with the
 * rules of the deactivation bubble: mouse hover, keyboard focus, and a tap (see
 * `useReasonBubble`). The note keeps its line breaks, and a long one scrolls inside the bubble;
 * while the bubble is open and its text overflows, the scrolling keys scroll it and focus stays
 * on the button, and it always opens at the start (docs/DESIGN.md, "Driver note in the list"). A driver without a note gets
 * nothing. `idPrefix` keeps a card's bubble apart from the row's.
 */
export function DriverNote({
  driverId,
  name,
  note,
  idPrefix,
}: {
  driverId: number | string;
  name: string;
  note: string | null | undefined;
  idPrefix: string;
}) {
  const hasNote = typeof note === "string" && note.trim() !== "";
  const bubble = useReasonBubble<HTMLButtonElement>({
    reasonId: `${idPrefix}driver-note-${driverId}`,
    enabled: hasNote,
    side: "end",
  });
  const textRef = useRef<HTMLSpanElement>(null);

  // A note always opens at its start, however it is opened; the browser would otherwise restore
  // where it was scrolled to before it closed. Before paint, so the old position never shows.
  useLayoutEffect(() => {
    if (bubble.open && textRef.current) {
      textRef.current.scrollTop = 0;
    }
  }, [bubble.open]);

  if (!hasNote) {
    return null;
  }

  // Only an open bubble whose text does not fit takes the keys; otherwise they keep their normal
  // behaviour, such as scrolling the page.
  const scrollNote = (event: KeyboardEvent<HTMLButtonElement>) => {
    const text = textRef.current;
    if (!bubble.open || !text || event.altKey || event.ctrlKey || event.metaKey || text.scrollHeight <= text.clientHeight) {
      return;
    }
    const target = scrollTarget(event.key, text);
    if (target === null) {
      return;
    }
    event.preventDefault();
    text.scrollTop = Math.min(Math.max(target, 0), text.scrollHeight - text.clientHeight);
  };

  return (
    <span className="driver-note" {...bubble.wrapperProps}>
      <button
        type="button"
        className="driver-note__button"
        aria-label={`Napomena: ${name}`}
        {...bubble.triggerProps}
        onClick={bubble.toggle}
        onKeyDown={scrollNote}
      >
        <StickyNote aria-hidden="true" />
      </button>
      <span className="reason-bubble reason-bubble--note" {...bubble.bubbleProps}>
        {/* tabIndex -1: Chrome would otherwise make the scrolling box a Tab stop, and Tab from
            the button would move into it, close the bubble, and lose focus. */}
        <span className="reason-bubble__scroll" ref={textRef} tabIndex={-1}>
          {note}
        </span>
      </span>
    </span>
  );
}
