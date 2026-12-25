# Slice 25 — View deleted trips

## Goal

An administrator can see which trips were deleted, by whom, when, and why.

## What to build

**API.** `GET /api/trips` accepts the deleted state, applied by the database, and `GET /api/trips/{id}` returns a deleted trip. Both do so only for an administrator.

**Frontend.** Only an administrator sees the filter `Postojeće` / `Obrisane`, starting with `Postojeće`. With `Obrisane`, the row and card also show the reason, who deleted the trip, and when; the summary cards are hidden; the other filters work. `Detalji` is the only action until Slice 26 and also shows the deletion data.

## Acceptance criteria

- An `Administrator` sees the filter; an `Operator` and a `Viewer` do not.
- An `Operator` or `Viewer` who asks the API for deleted trips gets an empty `403`, and `404` for one deleted trip.
- `Obrisane` shows only deleted trips and `Postojeće` only the others.
- The period, client, vehicle, driver, route search, and sort work with `Obrisane`.
- The row, the card, and `Detalji` show the reason, the full name, and the local date of the deletion.
- The summary cards are hidden with `Obrisane` and return with `Postojeće`.
- A deleted trip has no `Izmeni` and no `Još ▾`.
- On a narrow screen `Obrisane` is counted and shown in the line; `Postojeće` is neither.
- With `Obrisane` the table fits at 1280 px.

## Affected boundaries

- Persistence and application services (deleted state)
- API authorization
- Frontend (filter, list, details)

This is not an implementation checklist.

## Blocked by

- Slice 18 — View all data of a trip
- Slice 24 — Delete a trip

## Out of scope

- Restoring a trip (Slice 26)
- A page for the audit trail

## Verification

- Integration tests for each role on the list and on one trip, and for the combined filters.
- Frontend tests for the filter by role, the deletion data, hidden cards, actions, and the box.
- Manual check of the width in a real browser.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Deleted trips", "Trip details"
- `docs/DESIGN.md` — "Application look and navigation": "Trip rows", "Narrow-screen filter box"
