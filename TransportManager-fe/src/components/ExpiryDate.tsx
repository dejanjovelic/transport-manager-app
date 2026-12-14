import type { ExpiryWarning } from "../api/vehicles";
import { formatCalendarDate } from "../utils/vehicleDisplay";

/** An absent value, `—`, muted. */
export function EmptyValue() {
  return <span className="empty-value">—</span>;
}

/**
 * A vehicle's registration expiration or next inspection date with its badge, optionally after a
 * muted prefix such as `Reg.`. The warning comes from the server, which judges it by its own date;
 * the browser's date is never used.
 */
export function ExpiryDate({ date, warning, prefix }: { date: string | null; warning: ExpiryWarning; prefix?: string }) {
  return (
    <span className="expiry-date">
      {/* The spaces between the parts keep them apart for a screen reader; the gap spaces them visually. */}
      {prefix !== undefined && <><span className="expiry-date__prefix">{prefix}</span>{" "}</>}
      {date === null ? (
        <EmptyValue />
      ) : (
        <>
          <span>{formatCalendarDate(date)}</span>
          {warning === "expiringSoon" && <>{" "}<span className="expiry-badge expiry-badge--soon">Uskoro ističe</span></>}
          {warning === "expired" && <>{" "}<span className="expiry-badge expiry-badge--expired">Isteklo</span></>}
        </>
      )}
    </span>
  );
}
