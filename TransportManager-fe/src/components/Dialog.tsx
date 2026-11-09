import { useEffect, useId, useRef, type ReactNode } from "react";

interface DialogProps {
  title: string;
  children: ReactNode;
  /**
   * Called on Escape. Without it the dialog can be closed only by its own buttons. A click
   * outside never closes a dialog.
   */
  onEscape?: () => void;
  className?: string;
}

/** A modal dialog over a backdrop that keeps the page underneath from being clicked. */
export function Dialog({ title, children, onEscape, className }: DialogProps) {
  const titleId = useId();
  const dialog = useRef<HTMLElement>(null);

  useEffect(() => {
    const first = dialog.current?.querySelector<HTMLElement>(
      "input, select, textarea, button:not([disabled])",
    );
    first?.focus();
  }, []);

  useEffect(() => {
    if (!onEscape) {
      return undefined;
    }
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        onEscape();
      }
    };
    document.addEventListener("keydown", handleKeyDown);
    return () => document.removeEventListener("keydown", handleKeyDown);
  }, [onEscape]);

  return (
    <div className="dialog-backdrop">
      <section
        ref={dialog}
        className={className ? `dialog ${className}` : "dialog"}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
      >
        <h2 id={titleId}>{title}</h2>
        {children}
      </section>
    </div>
  );
}
