import { menuGap, menuMargin, type MenuPlacement } from "./menuPlacement";
import type { BubbleBox } from "./reasonBubblePlacement";

/**
 * Places a date field's calendar against the window: under the field with their left edges
 * aligned, or above it when there is not enough room below and more room above. It is moved left
 * when it would pass the window's right edge. A calendar wider than the window less its margins
 * (a 320 px screen with touch-sized days) is centred, so as little as possible is cut off.
 */
export function placeCalendar(
  field: BubbleBox,
  calendar: { width: number; height: number },
  window: { width: number; height: number },
): MenuPlacement {
  const maxLeft = window.width - menuMargin - calendar.width;
  const left = maxLeft < menuMargin
    ? Math.max(0, (window.width - calendar.width) / 2)
    : Math.max(menuMargin, Math.min(field.left, maxLeft));
  const below = field.top + field.height + menuGap;
  const roomBelow = window.height - menuMargin - below;
  const roomAbove = field.top - menuGap - menuMargin;
  if (roomBelow >= calendar.height || roomBelow >= roomAbove) {
    return {
      side: "below",
      left,
      top: Math.max(menuMargin, Math.min(below, window.height - menuMargin - calendar.height)),
    };
  }
  return { side: "above", left, top: Math.max(menuMargin, field.top - menuGap - calendar.height) };
}
