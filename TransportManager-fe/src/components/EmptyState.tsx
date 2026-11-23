import { SearchX } from "lucide-react";

/** Shown in place of a list's table when nothing matches; the icon is decorative. */
export function EmptyState({ text }: { text: string }) {
  return (
    <div className="empty-state">
      <span className="empty-state__icon" aria-hidden="true">
        <SearchX />
      </span>
      <p>{text}</p>
    </div>
  );
}
