interface ButtonLabelProps {
  /** The usual label, for example `Sačuvaj`. */
  label: string;
  /** The label shown instead, for example the waiting text `Čuvanje…`. */
  alternative: string;
  showAlternative: boolean;
}

/**
 * A button label that switches to another text without changing the button's width: both texts
 * sit in the same place, the hidden one invisible, so the button is as wide as the longer one and
 * the buttons beside it never move. Only the shown text is part of the button's accessible name.
 * (docs/DESIGN.md, "Dialog button row and page scroll")
 */
export function ButtonLabel({ label, alternative, showAlternative }: ButtonLabelProps) {
  return (
    <span className="button-label">
      <span className="button-label__text" aria-hidden={showAlternative || undefined}>
        {label}
      </span>
      <span className="button-label__text" aria-hidden={!showAlternative || undefined}>
        {alternative}
      </span>
    </span>
  );
}
