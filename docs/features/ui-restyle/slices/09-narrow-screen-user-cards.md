# Slice 09 — Show the user list as cards on a narrow screen

## Goal

At a screen width of 860 px or less, `/korisnici` shows one card per user instead of the table, with the same data, filters, sorting, paging, and actions. The card list, the layout hook, and the test helper are shared, so every later list reuses them.

## What to build

**Shared parts.**
- A hook `useNarrowLayout()` that uses `window.matchMedia('screen and (max-width: 860px)')` with the shared breakpoint constant, reads the width synchronously on the first render through `useSyncExternalStore`, and updates when the width crosses the breakpoint.
- A shared card-list component that renders a `<ul>` with one `<li>` per record. Each list defines only the fields of the card's top, middle, and bottom areas. The top area holds the record's name as the card heading; the bottom area holds the row actions.
- Only one layout is in the DOM at a time: the page renders either the table or the card list, never both with one hidden by CSS.
- A shared test helper stubs `window.matchMedia` for a wide or narrow screen; the shared test setup defaults to wide, so existing tests keep checking the table.

**User card.**
- Top: decorative initials, full name as the heading, username, and the `Aktivan`/`Neaktivan` pill.
- Middle: the role badge and the flags `Zaključan` and `Čeka promenu lozinke`; then email and phone.
- Bottom: `Izmeni podatke`, the status action, and `Još ▾`, with the same blocked states, bubbles, and menu as the row.
- The active-accounts card, filter bar, and pager stay above and below the cards.

**Printing.** Because the media query includes `screen`, printing reports a wide layout and prints the table, also from a narrow window.

## Acceptance criteria

- With a narrow screen stubbed, `/korisnici` shows the cards, and no table is in the DOM; with a wide screen, the table and no cards.
- Each card's heading is the full name and comes before its actions.
- From a card, `Deaktiviraj` opens its confirmation, `Izmeni podatke` opens the panel, and `Još` opens the menu with the same blocked items and reasons as on the row.
- Filters, search, sorting, and paging behave identically in both layouts.
- Crossing the breakpoint in either direction leaves exactly one layout in the DOM; an open `Još` menu or bubble closes, while an open panel or dialog stays.
- On first render on a narrow screen the table is never shown.
- The shared card component has its own tests for the three areas and the heading.
- Manual print check: print preview in a narrow Edge or Chrome window prints the table, not the cards. If the cards are printed, the slice fixes it (for example by re-rendering in a `beforeprint` handler with `flushSync`) or reports the problem to the user.

## Affected boundaries

- Frontend (shared hook, card-list component, test helper and setup, user list, styles)

This is not an implementation checklist.

## Blocked by

- Slice 03 — Show the user list in the new look
- Slice 06 — Move the less frequent user actions into the `Još` menu

## Out of scope

- Driver cards (Slice 10) and vehicle cards (vehicles-and-drivers Slice 04)
- A print view or export (deferred)

## Verification

- Frontend tests for the hook, the card component, the user list in both layouts, actions from a card, and the breakpoint crossing in both directions.
- Manual print-preview check in a narrow Edge or Chrome window, reported in the implementation record.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen list layout", "Row actions in lists"
- `docs/DESIGN.md` — "Lists, filtering, and export" (printed lists stay tables)
- `CONTEXT.md` — **Narrow layout**
