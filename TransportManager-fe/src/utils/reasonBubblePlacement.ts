/** The side of its element a reason bubble opens on. `start` and `end` are left and right. */
export type BubbleSide = "start" | "end" | "below" | "above";

export interface BubbleBox {
  left: number;
  top: number;
  width: number;
  height: number;
}

export interface BubblePlacement {
  side: BubbleSide;
  left: number;
  top: number;
  /** Where the arrow points, measured from the bubble's top (`start`/`end`) or left edge. */
  arrow: number;
}

/** The space between the element and its bubble, which holds the arrow. */
export const bubbleGap = 10;
/** The least distance from the bubble to the window's edge. */
export const bubbleMargin = 8;
/** How far the arrow keeps from the bubble's corners. */
const arrowInset = 12;

function clamp(value: number, min: number, max: number) {
  return Math.min(Math.max(value, min), Math.max(min, max));
}

/**
 * Places a bubble fully inside the window: on the preferred side of the element, else on the
 * other side, else below it, else above it. When none fits (a narrow window), it opens below,
 * kept inside the window as far as possible. Along the side it is centred on the element and
 * moved inside the window, with the arrow still pointing at the element.
 */
export function placeReasonBubble(
  element: BubbleBox,
  bubble: { width: number; height: number },
  window: { width: number; height: number },
  preferred: "start" | "end",
): BubblePlacement {
  const across = (side: "start" | "end"): BubblePlacement => {
    const centre = element.top + element.height / 2;
    const top = clamp(centre - bubble.height / 2, bubbleMargin, window.height - bubbleMargin - bubble.height);
    const left = side === "start" ? element.left - bubbleGap - bubble.width : element.left + element.width + bubbleGap;
    return { side, left, top, arrow: clamp(centre - top, arrowInset, bubble.height - arrowInset) };
  };
  const along = (side: "below" | "above"): BubblePlacement => {
    const centre = element.left + element.width / 2;
    const left = clamp(centre - bubble.width / 2, bubbleMargin, window.width - bubbleMargin - bubble.width);
    const top = side === "below" ? element.top + element.height + bubbleGap : element.top - bubbleGap - bubble.height;
    return { side, left, top, arrow: clamp(centre - left, arrowInset, bubble.width - arrowInset) };
  };
  const fits = (placement: BubblePlacement) =>
    placement.left >= bubbleMargin &&
    placement.left + bubble.width <= window.width - bubbleMargin &&
    placement.top >= bubbleMargin &&
    placement.top + bubble.height <= window.height - bubbleMargin;

  const other = preferred === "start" ? "end" : "start";
  const candidates = [across(preferred), across(other), along("below"), along("above")];
  return candidates.find(fits) ?? candidates[2];
}
