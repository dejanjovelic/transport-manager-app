import { type ReactNode } from "react";
import { useReasonBubble } from "../utils/useReasonBubble";

/**
 * A button that a rule can block. While `blockedReason` is set, the button stays focusable
 * (`aria-disabled`, not `disabled`), and using it only opens or closes its reason bubble, which
 * is linked through `aria-describedby` (see `useReasonBubble` for when it opens and closes).
 * `disabled` is only for waiting on the server: a disabled button has no bubble.
 */
export function RuleBlockedButton({
  blockedReason,
  reasonId,
  tooltipSide = "start",
  className,
  ariaLabel,
  disabled,
  onClick,
  children,
}: {
  blockedReason: string | null;
  /** The accessible name when it is longer than the visible label, for example with the record's name. */
  ariaLabel?: string;
  reasonId: string;
  /** The side of the button the bubble prefers; `end` where there is usually no room before it. */
  tooltipSide?: "start" | "end";
  className?: string;
  disabled?: boolean;
  onClick: () => void;
  children: ReactNode;
}) {
  const blocked = blockedReason !== null && !disabled;
  const bubble = useReasonBubble<HTMLButtonElement>({ reasonId, enabled: blocked, side: tooltipSide });

  return (
    <span className="blocked-action" {...bubble.wrapperProps}>
      <button
        type="button"
        className={className}
        aria-label={ariaLabel}
        disabled={disabled}
        aria-disabled={blocked ? true : undefined}
        {...bubble.triggerProps}
        onClick={(event) => {
          if (blocked) {
            bubble.toggle(event);
          } else {
            // Safari does not focus a pressed button; a dialog returns focus to what had it.
            event.currentTarget.focus({ preventScroll: true });
            onClick();
          }
        }}
      >
        {children}
      </button>
      {blocked && (
        <span className="reason-bubble" {...bubble.bubbleProps}>
          {blockedReason}
        </span>
      )}
    </span>
  );
}
