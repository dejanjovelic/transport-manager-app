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
  disabled,
  onClick,
  children,
}: {
  blockedReason: string | null;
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
        disabled={disabled}
        aria-disabled={blocked ? true : undefined}
        {...bubble.triggerProps}
        onClick={(event) => {
          if (blocked) {
            bubble.toggle(event);
          } else {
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
