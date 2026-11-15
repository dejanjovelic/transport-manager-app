import { useState, type ReactNode } from "react";

/**
 * A button that a rule can block. While `blockedReason` is set, the button stays focusable
 * (`aria-disabled`, not `disabled`), using it does nothing, and the reason is a tooltip shown on
 * hover and on keyboard focus and linked through `aria-describedby`; Escape hides the tooltip
 * without moving focus. `disabled` is only for waiting on the server.
 */
export function RuleBlockedButton({
  blockedReason,
  reasonId,
  tooltipSide = "start",
  className,
  disabled,
  onClick,
  children,
}: {
  blockedReason: string | null;
  reasonId: string;
  /** The side of the button the tooltip appears on; `end` where there is no room before it. */
  tooltipSide?: "start" | "end";
  className?: string;
  disabled?: boolean;
  onClick: () => void;
  children: ReactNode;
}) {
  const [dismissed, setDismissed] = useState(false);
  const blocked = blockedReason !== null;
  const wrapperClass = [
    "blocked-action",
    `blocked-action--${tooltipSide}`,
    dismissed ? "blocked-action--dismissed" : "",
  ].filter(Boolean).join(" ");

  return (
    <span className={wrapperClass} onMouseLeave={() => setDismissed(false)}>
      <button
        type="button"
        className={className}
        disabled={disabled}
        aria-disabled={blocked ? true : undefined}
        aria-describedby={blocked ? reasonId : undefined}
        onKeyDown={(event) => {
          if (blocked && event.key === "Escape") {
            setDismissed(true);
          }
        }}
        onBlur={() => setDismissed(false)}
        onClick={() => {
          if (!blocked) {
            onClick();
          }
        }}
      >
        {children}
      </button>
      {blocked && (
        <span className="blocked-action__tooltip" role="tooltip" id={reasonId}>
          {blockedReason}
        </span>
      )}
    </span>
  );
}
