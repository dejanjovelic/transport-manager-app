# Slice 26 — Restore a deleted trip

## Goal

An administrator can bring back a trip that was deleted by mistake.

## What to build

**API.** An endpoint restores a trip (`Administrator` policy), without a version or a body; its route is proposed in the implementation preview. Inside the transaction it checks that the trip exists and is deleted (`TRIP_NOT_DELETED`). It clears the stored deletion data, raises the version, and writes one `TripRestored` entry.

**Frontend.** `Vrati`, next to `Detalji` on a deleted trip, opens a confirmation with the trip's date, client, and vehicle. When a similar trip that is not deleted exists, the confirmation also shows the warning of Slice 16 with those trips. The administrator can still restore. After success the list is read again at once and the vehicle list is marked as out of date.

How the confirmation reads the similar trips is proposed in the implementation preview.

## Acceptance criteria

- An `Administrator` can restore; an `Operator` and a `Viewer` get an empty `403`.
- The trip comes back with all its data, disappears from `Obrisane`, and is in `Postojeće`.
- The totals, the mileage, the filled-in rate, and the similar-trip check include it again.
- A trip with an inactive vehicle, driver, client, or city can be restored and keeps those values.
- The confirmation shows every similar trip with route, driver, and price, and restoring is still possible.
- Restoring does not count as entering the trip's rate again.
- Of two simultaneous restores, one succeeds and the other gets `TRIP_NOT_DELETED`.
- The deletion stays in the audit trail.
- At 360 px `Detalji` and `Vrati` stay on one line of the card.

## Affected boundaries

- Application services and API (restore)
- Persistence (trip, audit entry)
- Frontend (action, confirmation)

This is not an implementation checklist.

## Blocked by

- Slice 25 — View deleted trips

## Out of scope

- Restoring expenses (expenses feature)

## Verification

- Integration tests for authorization, states, the race, inactive values, the audit entry, and the effect on totals, mileage, rate, and similar trips.
- Frontend tests for the action, the confirmation with and without similar trips, and the refresh.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Deleted trips", "Similar-trip warning", "Trip list after a change"
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes" (administrator restores)
- `docs/adr/0003-audit-soft-delete-and-no-purge.md`
