import type { LucideIcon } from "lucide-react";
import { useEffect, useId, useRef, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { useDialogLayer } from "./DialogLayerDefinition";

/** The colour of a dialog's icon circle, as in the mockup's confirmation dialog. */
export type DialogTone = "info" | "warn" | "success";

interface DialogProps {
  title: string;
  children: ReactNode;
  /** Shown in a decorative circle above the title, hidden from screen readers. */
  icon?: LucideIcon;
  tone?: DialogTone;
  /**
   * Called on Escape. Without it the dialog can be closed only by its own buttons. A click
   * outside never closes a dialog.
   */
  onEscape?: () => void;
  className?: string;
}

const focusableSelector = "a[href], button, input, select, textarea, [tabindex]";

/** The controls inside `container` that Tab can reach, in document order. */
function focusables(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>(focusableSelector)).filter(
    (element) =>
      element.tabIndex >= 0
      && !(element as HTMLButtonElement).disabled
      && !(element instanceof HTMLInputElement && element.type === "hidden"),
  );
}

/**
 * A modal dialog over a backdrop that keeps the page underneath from being clicked. Rendered
 * into the current screen's dialog layer, the page under it is inert, and Tab cycles through
 * the dialog's controls plus those of a visible session warning. While the session check hides
 * the content (and the dialog with it), the dialog handles no keys.
 */
export function Dialog({ title, children, icon: Icon, tone = "info", onEscape, className }: DialogProps) {
  const layer = useDialogLayer();
  const titleId = useId();
  const dialog = useRef<HTMLElement>(null);
  const lastFocused = useRef<HTMLElement | null>(null);
  const escape = useRef(onEscape);

  useEffect(() => {
    escape.current = onEscape;
  }, [onEscape]);

  const registerDialog = layer?.registerDialog;
  useEffect(() => {
    const element = dialog.current;
    if (!element) {
      return undefined;
    }
    const opener = document.activeElement instanceof HTMLElement && document.activeElement !== document.body
      ? document.activeElement
      : null;
    const unregister = registerDialog?.({
      element,
      opener,
      lastFocused: () => (lastFocused.current?.isConnected ? lastFocused.current : focusables(element)[0] ?? null),
    });
    (focusables(element)[0] ?? element).focus();
    return () => {
      if (unregister) {
        unregister();
      } else if (opener?.isConnected) {
        opener.focus();
      }
    };
  }, [registerDialog]);

  const isTopDialog = layer?.isTopDialog;
  const companions = layer?.companions;
  useEffect(() => {
    const element = dialog.current;
    if (!element) {
      return undefined;
    }
    const onFocusIn = (event: FocusEvent) => {
      if (event.target instanceof HTMLElement && event.target !== element) {
        lastFocused.current = event.target;
      }
    };
    const onKeyDown = (event: KeyboardEvent) => {
      // Hidden behind the session check (inert content) or under another dialog: hands off.
      if (element.closest("[inert]") !== null || (isTopDialog && !isTopDialog(element))) {
        return;
      }
      const companionElements = companions?.() ?? [];
      if (event.key === "Escape") {
        // Escape in the session warning does nothing: it neither closes this dialog nor the
        // warning, and it does not continue the session (docs/DESIGN.md, dialog rules).
        if (!companionElements.some((companion) => companion.contains(document.activeElement))) {
          escape.current?.();
        }
        return;
      }
      if (event.key !== "Tab") {
        return;
      }
      const cycle = [...focusables(element), ...companionElements.flatMap(focusables)];
      event.preventDefault();
      if (cycle.length === 0) {
        element.focus();
        return;
      }
      const index = cycle.indexOf(document.activeElement as HTMLElement);
      const next = event.shiftKey
        ? cycle[index <= 0 ? cycle.length - 1 : index - 1]
        : cycle[index === -1 || index === cycle.length - 1 ? 0 : index + 1];
      next.focus();
    };
    element.addEventListener("focusin", onFocusIn);
    document.addEventListener("keydown", onKeyDown);
    return () => {
      element.removeEventListener("focusin", onFocusIn);
      document.removeEventListener("keydown", onKeyDown);
    };
  }, [isTopDialog, companions]);

  const content = (
    <div className="dialog-backdrop">
      <section
        ref={dialog}
        className={className ? `dialog ${className}` : "dialog"}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        tabIndex={-1}
      >
        {Icon && (
          <span className={`dialog__icon dialog__icon--${tone}`} aria-hidden="true">
            <Icon />
          </span>
        )}
        <h2 id={titleId}>{title}</h2>
        {children}
      </section>
    </div>
  );

  return layer?.host ? createPortal(content, layer.host) : content;
}
