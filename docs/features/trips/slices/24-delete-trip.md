# Slice 24 — Delete a trip

## Goal

An operator or administrator can remove a wrongly entered trip, with a reason. The data is kept.

## What to build

**API.** An endpoint deletes a trip with a required reason (`OperatorOrAdministrator` policy), without a version; its route is proposed in the implementation preview. Inside the transaction it checks that the trip exists and is not already deleted (`TRIP_ALREADY_DELETED`). It stores the reason, the time, and the user with their full name at that moment, raises the version, and writes one `TripDeleted` entry. Editing a deleted trip is refused with `TRIP_DELETED` — `Obrisana tura se ne može menjati.`

**Frontend.** `Još ▾` after `Izmeni` holds `Obriši`. It opens a centred confirmation with the reason. After success the list and cards are read again at once, and the vehicle list is marked as out of date.

Where focus goes when the row disappears, and what is shown when the last trip of the last page is deleted, are proposed in the implementation preview.

## Acceptance criteria

- An `Operator` can delete a trip entered by anyone, and so can an `Administrator`. A `Viewer` gets an empty `403` and sees only `Detalji`.
- A missing, blank, or longer than 500 characters reason gives `Razlog brisanja je obavezan i može imati najviše 500 karaktera.`
- The trip disappears from the list at once, and the cards and the vehicle's mileage no longer include it.
- Its rate is no longer filled in or used for the warning, and it no longer causes a similar-trip warning.
- The trip, its stops, and its earlier audit entries stay in the database.
- Of two simultaneous deletes, one succeeds and the other gets `TRIP_ALREADY_DELETED`.
- A form opened before the deletion is refused with `Obrisana tura se ne može menjati.` or the version conflict, by the agreed check order, and changes nothing.
- `GET /api/trips/{id}` answers `404` for the deleted trip.
- At 360 px `Detalji`, `Izmeni`, and `Još ▾` stay on one line of the card, and the table fits at 1280 px.

## Affected boundaries

- Application services and API (delete)
- Persistence (deletion data, audit entry)
- Frontend (`Još` menu, confirmation)

This is not an implementation checklist.

## Blocked by

- Slice 16 — Warn about a similar trip when adding one
- Slice 19 — Edit a trip
- Slice 22 — Show totals of the filtered trips
- Slice 23 — Add trips to a vehicle's estimated mileage

## Out of scope

- Seeing deleted trips (Slice 25) and restoring them (Slice 26)
- Blocking the delete because of expenses (expenses feature)
- Bulk delete (not built)

## Verification

- Integration tests for authorization, the reason, the stored data, the race, the audit entry, and the effect on the list, totals, mileage, rate, and similar trips.
- Frontend tests for the menu by role, the confirmation, and the refresh.
- Manual check of the two widths in a real browser.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes" (soft delete)
- `docs/DESIGN.md` — "Trips": "Trip field limits and messages", "Trip refusals", "Trip list after a change"
- `docs/DESIGN.md` — "Application look and navigation": "Trip rows"
- `docs/adr/0003-audit-soft-delete-and-no-purge.md`
- `CONTEXT.md` — **Soft Delete**
