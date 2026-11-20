/** Previous and next page buttons of a server-paged list; rendered only when there is more than one page. */
export function Pagination({
  page,
  totalPages,
  onPageChange,
}: {
  page: number;
  totalPages: number;
  onPageChange: (page: number) => void;
}) {
  if (totalPages <= 1) {
    return null;
  }
  return (
    <nav className="pagination" aria-label="Stranice">
      <button
        type="button"
        className="secondary"
        disabled={page <= 1}
        onClick={() => onPageChange(page - 1)}
      >
        Prethodna
      </button>
      <span>Strana {page} od {totalPages}</span>
      <button
        type="button"
        className="secondary"
        disabled={page >= totalPages}
        onClick={() => onPageChange(page + 1)}
      >
        Sledeća
      </button>
    </nav>
  );
}
