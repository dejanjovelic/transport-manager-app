# Slice 10 — Show the driver list in the new look

## Goal

`/vozaci`, built by vehicles-and-drivers Slice 01, shows the new page head, table, and pager, and at 860 px or less one card per driver, so the driver write slices can add their actions to the new look directly.

## What to build

- Page head with the title `Vozači`, in the style of the user list. No subtitle. No `Novi vozač` yet.
- Table in the new look with the current columns: `Prezime i ime`, `Broj telefona`, and the `Aktivan`/`Neaktivan` status as a pill. Inactive rows are muted.
- The shared pager with `Prikazano {N} od {ukupno}`, and the existing empty and failure texts (`Lista vozača trenutno nije dostupna.`) in the new look.
- Narrow screen (shared card list): top area with `Prezime Ime` as the heading; middle area with the phone number. The card has no `Aktivan`/`Neaktivan` pill (vehicles-and-drivers Slice 13 adds it) and no actions yet (the bottom area stays empty until vehicles-and-drivers Slice 03).

## Acceptance criteria

- `/vozaci` shows the page head, the restyled table with the three columns, and the pager line.
- With a narrow screen stubbed, the cards are shown and no table is in the DOM; each card's heading is `Prezime Ime` and its middle shows the phone; it shows no state pill.
- Paging works identically in both layouts.
- The existing driver-list tests pass, adjusted only for the new structure.

## Affected boundaries

- Frontend (driver list page, styles)

This is not an implementation checklist.

## Blocked by

- Slice 03 — Show the user list in the new look (shared page head, table look, and pager)
- Slice 03a — Show the application frame: brand in the top bar, breadcrumbs above the title (the `/vozaci` page head without the `TransportManager` line; the breadcrumbs it first added were removed on 2026-11-24)
- Slice 09 — Show the user list as cards on a narrow screen (shared card list, hook, and test helper)

## Out of scope

- Filters, search, and sort (vehicles-and-drivers Slice 14)
- `Novi vozač` and every row action (vehicles-and-drivers Slices 02, 03, 13, 15)
- The `Vozilo` column and card line (vehicles-and-drivers Slice 08)
- The state pill on the card (vehicles-and-drivers Slice 13)

## Verification

- Frontend tests for the table, pager line, and narrow-screen cards (heading, phone, no state pill, table absent).
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen list layout" (each list defines its card content)
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": "Driver list" (columns)
- `docs/features/vehicles-and-drivers/slices/01-view-driver-list.md` (the page being restyled)
