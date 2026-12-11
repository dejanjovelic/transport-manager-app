/** The `Aktivan`/`Neaktivan` state of a list record as a pill. */
export function StatusPill({ isActive }: { isActive: boolean }) {
  return isActive ? (
    <span className="status-pill status-pill--active">Aktivan</span>
  ) : (
    <span className="status-pill status-pill--inactive user-flag user-flag--inactive">Neaktivan</span>
  );
}
