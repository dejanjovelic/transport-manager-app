import type { BubbleBox } from "./reasonBubblePlacement";

export interface MenuPlacement {
  side: "below" | "above";
  left: number;
  top: number;
}

/** The space between the button and its menu. */
export const menuGap = 6;
/** The least distance from the menu to the window's edge. */
export const menuMargin = 8;

/**
 * Places a more-actions menu against the window: below its button with their right edges
 * aligned, moved sideways to stay inside the window. When there is not enough room below and
 * more room above, it opens upward. In a window too small for either, it takes the larger side
 * and is kept inside the window as far as possible.
 */
export function placeMenu(
  button: BubbleBox,
  menu: { width: number; height: number },
  window: { width: number; height: number },
): MenuPlacement {
  const maxLeft = window.width - menuMargin - menu.width;
  const left = Math.max(menuMargin, Math.min(button.left + button.width - menu.width, maxLeft));
  const below = button.top + button.height + menuGap;
  const above = button.top - menuGap - menu.height;
  const roomBelow = window.height - menuMargin - below;
  const roomAbove = button.top - menuGap - menuMargin;
  if (roomBelow >= menu.height || roomBelow >= roomAbove) {
    return { side: "below", left, top: Math.max(menuMargin, Math.min(below, window.height - menuMargin - menu.height)) };
  }
  return { side: "above", left, top: Math.max(menuMargin, above) };
}
