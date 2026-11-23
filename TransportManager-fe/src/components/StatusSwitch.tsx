/** The `active` / `inactive` / `all` status filter shared by the lists. */
export type StatusFilterValue = "active" | "inactive" | "all";

const statusOptions: { value: StatusFilterValue; label: string }[] = [
  { value: "active", label: "Aktivni" },
  { value: "inactive", label: "Neaktivni" },
  { value: "all", label: "Svi" },
];

/**
 * The status filter as a group of three ordinary buttons; the selected one is `aria-pressed`.
 * A click on another button applies it at once. A click on the selected one changes nothing,
 * as re-choosing the same dropdown value fired no change.
 */
export function StatusSwitch({
  value,
  labelId,
  onChange,
}: {
  value: StatusFilterValue;
  /** The id of the visible label that names the group. */
  labelId: string;
  onChange: (value: StatusFilterValue) => void;
}) {
  return (
    <div className="status-switch" role="group" aria-labelledby={labelId}>
      {statusOptions.map((option) => (
        <button
          key={option.value}
          type="button"
          className="status-switch__option"
          aria-pressed={option.value === value}
          onClick={() => {
            if (option.value !== value) {
              onChange(option.value);
            }
          }}
        >
          {option.label}
        </button>
      ))}
    </div>
  );
}
