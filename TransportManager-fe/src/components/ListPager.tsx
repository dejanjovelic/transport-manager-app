import { Pagination } from "./Pagination";

/**
 * The pager line of a server-paged list: how many rows this page shows out of all matching
 * results, next to the page buttons, which appear only when there is more than one page.
 */
export function ListPager({
  page,
  totalPages,
  shownCount,
  totalCount,
  onPageChange,
}: {
  page: number;
  totalPages: number;
  shownCount: number;
  totalCount: number;
  onPageChange: (page: number) => void;
}) {
  return (
    <div className="pager">
      <span className="pager__summary">
        Prikazano <strong>{shownCount}</strong> od <strong>{totalCount}</strong>
      </span>
      <Pagination page={page} totalPages={totalPages} onPageChange={onPageChange} />
    </div>
  );
}
