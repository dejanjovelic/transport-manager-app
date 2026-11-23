import { expect } from "vitest";

/**
 * Checks a dialog's decorative icon circle: it sits above the title, shows the named Lucide
 * icon (for example `user-minus`) in the given colour, and is hidden from screen readers.
 */
export function expectDialogIcon(dialog: HTMLElement, icon: string, tone: "info" | "warn" | "success") {
  const circle = dialog.querySelector(".dialog__icon");
  expect(circle).not.toBeNull();
  expect(circle).toHaveAttribute("aria-hidden", "true");
  expect(circle).toHaveClass(`dialog__icon--${tone}`);
  expect(circle!.querySelector(`svg.lucide-${icon}`)).not.toBeNull();
  expect(circle!.nextElementSibling?.tagName).toBe("H2");
}
