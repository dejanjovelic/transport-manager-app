import { useId, useState, type FormEventHandler, type ReactNode } from "react";
import { ChevronDown } from "lucide-react";
import { useNarrowLayout } from "../utils/useNarrowLayout";

/** One part of the line that shows what limits the list. */
export type FilterSummaryPart = {
  /** The text its control shows, for example `Sa vozilom`. */
  text: string;
  /** Whether it adds to the number in the title, for example not for a status at its starting value. */
  counted: boolean;
};

/**
 * The filters of a list. On a narrow screen they are in a box that starts closed: its title opens
 * and closes it and shows how many filters are active, and a line under the title always shows what
 * limits the list. On a wide screen only the filter bar is shown.
 *
 * The form stays mounted in both layouts and while the box is closed, so the chosen filters and
 * the typed search text are kept.
 */
export function FilterBox({
  summary,
  appliedSearch,
  onSubmit,
  children,
}: {
  /** The status, then the other active filters in the order of their controls. Never the sort. */
  summary: FilterSummaryPart[];
  /** The search the list was read with, not the text being typed; empty without a search. */
  appliedSearch: string;
  onSubmit: FormEventHandler<HTMLFormElement>;
  children: ReactNode;
}) {
  const narrow = useNarrowLayout();
  const [open, setOpen] = useState(false);
  const formId = useId();
  const parts = appliedSearch === "" ? summary : [...summary, { text: `„${appliedSearch}“`, counted: true }];
  const activeCount = parts.filter((part) => part.counted).length;

  return (
    <>
      {narrow && (
        <div className={open ? "filter-box filter-box--open" : "filter-box"}>
          <button
            type="button"
            className="ghost filter-box__title"
            aria-expanded={open}
            aria-controls={formId}
            onClick={() => setOpen(!open)}
          >
            {activeCount === 0 ? "Filteri" : `Filteri (${activeCount})`}
            <ChevronDown aria-hidden="true" />
          </button>
          <p className="filter-box__summary">{parts.map((part) => part.text).join(" · ")}</p>
        </div>
      )}
      <form id={formId} className="filter-bar" role="search" hidden={narrow && !open} onSubmit={onSubmit}>
        {children}
      </form>
    </>
  );
}
