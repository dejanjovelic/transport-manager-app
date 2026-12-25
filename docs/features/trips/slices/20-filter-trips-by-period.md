# Slice 20 — Show trips of a period, starting with the current month

## Goal

The trip page opens with the current month, and the user can choose another period.

## What to build

**API.** `GET /api/trips` accepts an optional first and last date, both inclusive. The database applies them.

**Frontend.** `Datum od` and `Datum do` use the shared date field and are filled in with the first and last day of the current month. One button clears the filters and returns to the current month. On a narrow screen the filters are in the existing shared filter box.

When a trip saved by a create or edit does not match the shown dates, the success message is `Tura od 27.02.2026. je sačuvana, ali je van prikazanog perioda.`

The button text, the narrow-screen line for a missing date, and whether the current month comes from the device or the server are proposed in the implementation preview.

## Acceptance criteria

- In March 2026 the page opens with 01.03.2026. and 31.03.2026. and shows trips of both days.
- A date applies when it is complete and valid, or when it is chosen in the calendar. While it is being typed, no request is sent and the list does not change.
- An empty date means no limit on that side; with both empty, all trips are shown.
- With `Datum od` later than `Datum do`, the page shows `Datum od ne može biti posle datuma do.` and keeps the list. The API refuses such a range with `400`.
- The button returns to the current month and page 1.
- A trip saved outside the shown dates gives the message with its date; a trip inside them gives the usual message.
- On a narrow screen the box starts closed with `Filteri` and `01.03.2026. – 31.03.2026.`; the dates are in the line but are never counted.

## Affected boundaries

- Persistence (date filter in the database)
- Application services and API
- Frontend (filter bar, success message)

This is not an implementation checklist.

## Blocked by

- Slice 19 — Edit a trip

## Out of scope

- Other filters, search, and sort (Slice 21)
- Changes to the shared filter box and date field beyond what this use needs

## Verification

- Integration tests for both boundaries, one-sided and empty periods, the wrong range, and invalid dates.
- Frontend tests with a fixed date for the start, typing, clearing, the button, the wrong range, both messages, and the box.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips" (current month, list filters, wrong range, "Trip list on the server")
- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen filter box", "Date field"
