import { Search } from "lucide-react";
import type { UseFormRegisterReturn } from "react-hook-form";

/**
 * The labelled search field of a filter bar, with the magnifier inside it and a compact
 * `Pretraži` submit button next to it. It is a plain text field, so browsers show no clear
 * control that could empty it without searching; the surrounding `role="search"` form marks the
 * search area. The search applies only when the form is submitted (the button or Enter).
 */
export function SearchField({
  id,
  placeholder,
  registration,
}: {
  id: string;
  placeholder: string;
  registration: UseFormRegisterReturn;
}) {
  return (
    <div className="filter-bar__field filter-bar__search">
      <label htmlFor={id} className="filter-bar__label">Pretraga</label>
      <div className="search-field">
        <span className="search-field__box">
          <Search className="search-field__icon" aria-hidden="true" />
          <input id={id} type="text" enterKeyHint="search" placeholder={placeholder} {...registration} />
        </span>
        <button type="submit" className="secondary">Pretraži</button>
      </div>
    </div>
  );
}
