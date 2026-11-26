import { UserCheck } from "lucide-react";

type Props = {
  count: number;
  limit: number;
};

/**
 * The `Aktivni nalozi` card of the user list: the count against the limit, a note, and a bar.
 * At the limit the card is amber, above it red; above it the note is announced as an alert.
 * The icon and the bar are decorative, so only the text is read.
 */
export function ActiveAccountsCard({ count, limit }: Props) {
  const over = count > limit;
  const full = count === limit;
  const fill = Math.min(100, (count / limit) * 100);
  const stateClass = over ? " stat-card--over" : full ? " stat-card--full" : "";

  return (
    <div className={`stat-card${stateClass}`}>
      <div className="stat-card__icon" aria-hidden="true">
        <UserCheck />
      </div>
      <div className="stat-card__text">
        <p className="stat-card__label">Aktivni nalozi</p>
        <p className="stat-card__value">
          {count} <small>/ {limit}</small>
        </p>
        {over ? (
          <p className="stat-card__note" role="alert">
            Aktivno je {count} naloga, a dozvoljeno je najviše {limit}. Broj aktivnih naloga može se
            smanjiti samo deaktivacijom.
          </p>
        ) : (
          <p className="stat-card__note">
            {full ? "Dostignut je najveći dozvoljeni broj aktivnih naloga." : `Slobodnih mesta: ${limit - count}.`}
          </p>
        )}
      </div>
      <div className="stat-card__bar" aria-hidden="true">
        <span style={{ width: `${fill}%` }} />
      </div>
    </div>
  );
}
