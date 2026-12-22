import type { ReactNode } from "react";

/** What one record shows in its card; the card list arranges the parts the same way everywhere. */
export type RecordCard = {
  /** Top area, before the heading: for example decorative initials (hidden from screen readers). */
  leading?: ReactNode;
  /** Top area: the record's name, the card's heading, announced before its actions. */
  heading: ReactNode;
  /**
   * Top area, on the heading's line right after it but outside the heading element: for example
   * a small icon button, whose name and bubble text must not become part of the heading's text.
   */
  headingAfter?: ReactNode;
  /** Top area, under the heading: for example the username. */
  subheading?: ReactNode;
  /** Top area, at the right edge: for example a status pill. */
  trailing?: ReactNode;
  /** Middle area: the record's other fields. */
  middle?: ReactNode;
  /** Bottom area: the record's actions. Without actions the card has no bottom area. */
  actions?: ReactNode;
  /** Extra class of the card, for example a muted inactive record. */
  className?: string;
};

/**
 * The narrow-layout presentation of a list: one card per record in a `<ul>`. A list page renders
 * either this or its table, never both, so each record and its actions are in the DOM once.
 */
export function CardList<T>({
  items,
  getKey,
  renderCard,
}: {
  items: readonly T[];
  getKey: (item: T) => string;
  renderCard: (item: T) => RecordCard;
}) {
  return (
    <ul className="card-list">
      {items.map((item) => {
        const card = renderCard(item);
        const classes = ["record-card", card.leading ? "record-card--with-leading" : "", card.className ?? ""];
        return (
          <li key={getKey(item)} className={classes.filter(Boolean).join(" ")}>
            <div className="record-card__top">
              {card.leading}
              <div className="record-card__title">
                {card.headingAfter ? (
                  <div className="record-card__heading-line">
                    <h2 className="record-card__heading">{card.heading}</h2>
                    {card.headingAfter}
                  </div>
                ) : (
                  <h2 className="record-card__heading">{card.heading}</h2>
                )}
                {card.subheading && <div className="record-card__subheading">{card.subheading}</div>}
              </div>
              {card.trailing && <div className="record-card__trailing">{card.trailing}</div>}
            </div>
            {card.middle && <div className="record-card__middle">{card.middle}</div>}
            {card.actions && <div className="record-card__actions">{card.actions}</div>}
          </li>
        );
      })}
    </ul>
  );
}
