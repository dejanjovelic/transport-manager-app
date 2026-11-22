# Slice 03 — Show the user list in the new look

## Goal

`/korisnici` shows the mockup's page head, filter bar, table, and pager. The status filter becomes the `Aktivni` / `Neaktivni` / `Svi` switch, and the search field gets the magnifier icon. These parts are built as shared parts that the driver and vehicle lists reuse.

## What to build

**Page head.** The title `Korisnici` with `Novi korisnik` on the right, in the mockup's style (with the `user-plus` icon). No subtitle. `Novi korisnik` keeps its blocked state and reason bubble.

**Filter bar (shared).**
- Every filter keeps its visible label above it (`Status`, `Uloga`, `Sortiranje`, `Pretraga`), small and compact. Option texts stay plain (`Prezime`, `Ime`, `Korisničko ime`; `Sve uloge`).
- Status switch: the `Status` dropdown is replaced by three ordinary buttons `Aktivni` / `Neaktivni` / `Svi` in a group (`role="group"`, accessible name `Status`); the selected one has `aria-pressed="true"`, the others `false`; Tab reaches each. A click applies immediately, takes the current search text with it, and returns to page 1; clicking the selected button sends no request. On a narrow screen the switch spans the full width. On a failed list request it behaves exactly like today's dropdown: the new value shows at once, the previous list is not kept, `Učitavanje korisnika...` shows while loading, and the existing failure handling is unchanged.
- Search field: the magnifier icon inside the field and a compact `Pretraži` button next to it, also on phones; `enterKeyHint="search"`. The search still applies only on `Pretraži` or Enter, or with a change of another filter or the sort. No control may empty the field without searching: if the field is `type="search"`, the browser's clear ✕ is either hidden or runs the search with the empty text; the implementation preview names the choice.

**Table.** The mockup's table look with grouped columns that keep every column and flag of the user list: `Korisnik` (decorative initials, full name, username), `Uloga` (role badge), `Status` (`Aktivan`/`Neaktivan` pill, with the flags `Zaključan` and `Čeka promenu lozinke` under it), `Kontakt` (email and phone), and the row actions. Inactive rows are muted. The row actions keep their current buttons in this slice; Slice 06 reorganises them.

**Pager (shared).** The pager line `Prikazano {N} od {ukupno}` next to the existing `Prethodna`, `Strana {page} od {totalPages}`, and `Sledeća`, in the mockup's style. The existing rule of showing the page buttons only when there is more than one page is kept.

**Empty list.** The existing empty text in the mockup's empty-state style, without a `Poništi filtere` button.

## Acceptance criteria

- The status switch shows `Aktivni` selected by default with `aria-pressed="true"`; clicking `Neaktivni` loads the inactive accounts with the current search text and page 1; clicking the selected button sends no request.
- After a failed request under a newly selected button, no list of the previous value is shown, and the existing failure texts appear.
- Every filter has its visible label; sort options have no prefix.
- Typing in the search field sends no request; `Pretraži`, Enter, and a filter or sort change apply it; the chosen clear-✕ behavior is covered by a test and never leaves the list out of step with the field.
- The search field has `enterKeyHint="search"` and the magnifier icon.
- The table shows the grouped columns with every listed value and flag; initials are hidden from screen readers.
- The pager shows `Prikazano {N} od {ukupno}`; page buttons work as before.
- All existing user-list behavior tests pass, adjusted only where they addressed the status dropdown.

## Affected boundaries

- Frontend (user list page, shared filter-bar parts, pager, styles)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu
- Slice 01a — Make the local-zero session tests reliable

## Out of scope

- The active-accounts card (Slice 04)
- The `Još` menu and the new row layout (Slice 06)
- The narrow-screen cards (Slice 09)
- Search while typing and `Poništi filtere` (not adopted)

## Verification

- Frontend tests for the switch (default, apply, no request on the selected button, ARIA state, failure under a new value), labels, search apply rules and the clear-✕ behavior, `enterKeyHint`, grouped columns, and the pager line.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "List search", "Status filter", "Filter labels", "Further mockup parts"
- `docs/DESIGN.md` — "Authentication, sessions, and users": "User list" (columns, flags, filters)
- `docs/DESIGN.md` — "Lists, filtering, and export" (server-side paging, 25 rows)
- `docs/ui/maketa-korisnici.html` — visual reference only
