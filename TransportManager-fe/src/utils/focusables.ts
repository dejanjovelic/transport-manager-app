const focusableSelector = "a[href], button, input, select, textarea, [tabindex]";

/** The controls inside `container` that Tab can reach, in document order. */
export function focusables(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>(focusableSelector)).filter(
    (element) =>
      element.tabIndex >= 0
      && !(element as HTMLButtonElement).disabled
      && !(element instanceof HTMLInputElement && element.type === "hidden"),
  );
}

/**
 * The control Tab or Shift+Tab moves to within `cycle`, wrapping at both ends; from outside the
 * cycle Tab starts at its first control and Shift+Tab at its last.
 */
export function nextInCycle(cycle: HTMLElement[], current: Element | null, backwards: boolean): HTMLElement {
  const index = cycle.indexOf(current as HTMLElement);
  return backwards
    ? cycle[index <= 0 ? cycle.length - 1 : index - 1]
    : cycle[index === -1 || index === cycle.length - 1 ? 0 : index + 1];
}

/**
 * Whether a press on `target` lands on a control that takes focus (or, for a label, gives it to its
 * control). A container that only code can focus (a negative `tabindex`, such as the side panel)
 * is not a control, although the browser focuses it on a press.
 */
export function takesFocusOnPress(target: EventTarget | null): boolean {
  return (
    target instanceof Element
    && target.closest(
      "a[href], button, input, select, textarea, label, [tabindex]:not([tabindex^='-']), [contenteditable='true']",
    ) !== null
  );
}
