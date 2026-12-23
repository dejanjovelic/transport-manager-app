import type { components } from "../api/generated/api-schema";
import { formatInstantAsLocalDate } from "../utils/vehicleDisplay";
import { useReasonBubble } from "../utils/useReasonBubble";
import { StatusPill } from "./StatusPill";

type Deactivation = components["schemas"]["DeactivationDto"];

/** The tooltip of the inactive label: `Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato.` */
function deactivationText(deactivation: Deactivation): string {
  return `Deaktivirao: ${deactivation.deactivatedByName}, ${formatInstantAsLocalDate(deactivation.deactivatedAt)} Razlog: ${deactivation.reason}`;
}

/**
 * The active/inactive state of a vehicle (`Aktivno`/`Neaktivno`) or a driver (`Aktivan`/`Neaktivan`).
 * The inactive label is a button that opens the stored deactivation in a bubble, with the rules of a
 * blocked button's reason bubble: on mouse hover, keyboard focus, and a tap (docs/DESIGN.md, "Row
 * actions in lists"). `reasonId` must be unique on the page, so a card's bubble stays apart from the row's.
 */
export function RecordStateLabel({
  isActive,
  deactivation,
  labels,
  reasonId,
}: {
  isActive: boolean;
  deactivation: Deactivation | null | undefined;
  labels: { active: string; inactive: string };
  reasonId: string;
}) {
  const shown = isActive ? null : (deactivation ?? null);
  const bubble = useReasonBubble<HTMLButtonElement>({ reasonId, enabled: shown !== null, side: "start" });
  if (shown === null) {
    return <StatusPill isActive={isActive} labels={labels} />;
  }
  return (
    <span className="blocked-action state-label" {...bubble.wrapperProps}>
      <button
        type="button"
        className="status-pill status-pill--inactive status-pill--button"
        {...bubble.triggerProps}
        onClick={bubble.toggle}
      >
        {labels.inactive}
      </button>
      <span className="reason-bubble" {...bubble.bubbleProps}>
        {deactivationText(shown)}
      </span>
    </span>
  );
}
