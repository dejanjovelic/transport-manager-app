import { X, type LucideIcon } from "lucide-react";
import { useEffect, useId, useRef, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { focusables, nextInCycle } from "../utils/focusables";
import { useDialogLayer } from "./DialogLayerDefinition";

/** The colour of a dialog's icon circle, as in the mockup's confirmation dialog. */
export type DialogTone = "info" | "warn" | "success";

/**
 * `centred`: the mockup's confirmation-dialog card in the middle of the screen. `panel`: the
 * side panel for create and edit forms, sliding in from the right edge (docs/DESIGN.md, "Side
 * panel for create and edit forms"). Both follow the same focus, session-UI, and Escape rules.
 */
export type DialogVariant = "centred" | "panel";

interface DialogProps {
  title: string;
  children: ReactNode;
  /** Shown in a decorative circle above the title, hidden from screen readers; centred only. */
  icon?: LucideIcon;
  tone?: DialogTone;
  /**
   * Called on Escape and, in the panel, by the header's ✕ button (`Zatvori`), which is disabled
   * without it. Without it the dialog can be closed only by its own buttons. A click outside
   * never closes a dialog.
   */
  onEscape?: () => void;
  className?: string;
  variant?: DialogVariant;
}

/**
 * Where focus goes when the dialog opens. A centred dialog takes its first control. The panel
 * takes the first control of its body, never the ✕ in its header, or the panel itself while
 * the body has none (for example while a form is loading).
 */
function initialFocusTarget(element: HTMLElement, variant: DialogVariant): HTMLElement {
  if (variant === "panel") {
    const body = element.querySelector<HTMLElement>(".dialog__body");
    return (body && focusables(body)[0]) ?? element;
  }
  return focusables(element)[0] ?? element;
}

/**
 * A modal dialog over a backdrop that keeps the page underneath from being clicked. Rendered
 * into the current screen's dialog layer, the page under it is inert, and Tab cycles through
 * the dialog's controls plus those of a visible session warning. While the session check hides
 * the content (and the dialog with it), the dialog handles no keys.
 */
export function Dialog({
  title,
  children,
  icon: Icon,
  tone = "info",
  onEscape,
  className,
  variant = "centred",
}: DialogProps) {
  const layer = useDialogLayer();
  const titleId = useId();
  const dialog = useRef<HTMLElement>(null);
  const lastFocused = useRef<HTMLElement | null>(null);
  // Recorded on the first mount only. StrictMode (main.tsx) runs the mount effect twice in
  // development; by the second run focus is already inside the dialog, which must not become
  // the opener. Refs survive that re-run, so the first value is kept.
  const openerRef = useRef<HTMLElement | null | undefined>(undefined);
  const escape = useRef(onEscape);
  // The variant of a mounted dialog never changes; a ref keeps it out of the effects' deps.
  const variantRef = useRef(variant);

  useEffect(() => {
    escape.current = onEscape;
  }, [onEscape]);

  const registerDialog = layer?.registerDialog;
  useEffect(() => {
    const element = dialog.current;
    if (!element) {
      return undefined;
    }
    if (openerRef.current === undefined) {
      openerRef.current = document.activeElement instanceof HTMLElement && document.activeElement !== document.body
        ? document.activeElement
        : null;
    }
    const opener = openerRef.current;
    const unregister = registerDialog?.({
      element,
      opener,
      lastFocused: () =>
        lastFocused.current?.isConnected ? lastFocused.current : initialFocusTarget(element, variantRef.current),
      initialFocus: () => initialFocusTarget(element, variantRef.current),
    });
    // The panel starts off-screen while it slides in; scrolling it into view would make it jump.
    initialFocusTarget(element, variantRef.current).focus(
      variantRef.current === "panel" ? { preventScroll: true } : undefined,
    );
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
      nextInCycle(cycle, document.activeElement, event.shiftKey).focus();
    };
    element.addEventListener("focusin", onFocusIn);
    document.addEventListener("keydown", onKeyDown);
    return () => {
      element.removeEventListener("focusin", onFocusIn);
      document.removeEventListener("keydown", onKeyDown);
    };
  }, [isTopDialog, companions]);

  const panel = variant === "panel";
  const classes = ["dialog", panel && "dialog--panel", className].filter(Boolean).join(" ");
  const content = (
    <div className={panel ? "dialog-backdrop dialog-backdrop--panel" : "dialog-backdrop"}>
      <section
        ref={dialog}
        className={classes}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        tabIndex={-1}
      >
        {panel ? (
          <>
            <header className="dialog__header">
              <h2 id={titleId}>{title}</h2>
              <button
                type="button"
                className="ghost icon-button dialog__close"
                aria-label="Zatvori"
                disabled={!onEscape}
                onClick={onEscape}
              >
                <X aria-hidden="true" />
              </button>
            </header>
            <div className="dialog__body">{children}</div>
          </>
        ) : (
          <>
            {Icon && (
              <span className={`dialog__icon dialog__icon--${tone}`} aria-hidden="true">
                <Icon />
              </span>
            )}
            <h2 id={titleId}>{title}</h2>
            {children}
          </>
        )}
      </section>
    </div>
  );

  return layer?.host ? createPortal(content, layer.host) : content;
}
