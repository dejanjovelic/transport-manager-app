import {
  defaultStatusSwitchLabels,
  type StatusFilterValue,
  type StatusSwitchLabels,
} from "../utils/statusSwitchLabels";

const statusValues: StatusFilterValue[] = ["active", "inactive", "all"];

/**
 * The status filter as a group of three ordinary buttons; the selected one is `aria-pressed`.
 * A click on another button applies it at once. A click on the selected one changes nothing,
 * as re-choosing the same dropdown value fired no change.
 */
export function StatusSwitch({
  value,
  labelId,
  labels = defaultStatusSwitchLabels,
  onChange,
}: {
  value: StatusFilterValue;
  /** The id of the visible label that names the group. */
  labelId: string;
  /** For example `Aktivna` / `Neaktivna` / `Sva` on the vehicle list. */
  labels?: StatusSwitchLabels;
  onChange: (value: StatusFilterValue) => void;
}) {
  return (
    <div className="status-switch" role="group" aria-labelledby={labelId}>
      {statusValues.map((option) => (
        <button
          key={option}
          type="button"
          className="status-switch__option"
          aria-pressed={option === value}
          onClick={() => {
            if (option !== value) {
              onChange(option);
            }
          }}
        >
          {labels[option]}
        </button>
      ))}
    </div>
  );
}
