/** The labels of the two states; a driver or user is `Aktivan`, a vehicle `Aktivno`. */
type StateLabels = { active: string; inactive: string };

/** A pill colour that replaces the colour of the state (for example a vehicle's operational status). */
export type StatusPillColour = "green" | "grey" | "blue";

const personLabels: StateLabels = { active: "Aktivan", inactive: "Neaktivan" };

/**
 * The `Aktivan`/`Neaktivan` state of a list record as a pill. With `colour`, the pill shows the
 * label of the given state in that colour instead of the state's own colour.
 */
export function StatusPill({
  isActive,
  labels = personLabels,
  colour,
}: {
  isActive: boolean;
  labels?: StateLabels;
  colour?: StatusPillColour;
}) {
  if (colour !== undefined) {
    return <span className={`status-pill status-pill--${colour}`}>{isActive ? labels.active : labels.inactive}</span>;
  }
  return isActive ? (
    <span className="status-pill status-pill--active">{labels.active}</span>
  ) : (
    <span className="status-pill status-pill--inactive user-flag user-flag--inactive">{labels.inactive}</span>
  );
}
