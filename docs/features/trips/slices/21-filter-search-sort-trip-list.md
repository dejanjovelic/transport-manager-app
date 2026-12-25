# Slice 21 — Filter, search, and sort the trip list

## Goal

Users can find trips by client, vehicle, driver, or route, and order them.

## What to build

**API.** `GET /api/trips` also accepts one client, one vehicle, one driver, a route search, and a sort. The database applies the client, vehicle, and driver, together with the dates and the deleted state. The route search and the sort then run on the server, only on the trips that remain. The search covers the city and company of each stop and the route note, never the client.

**Frontend.** The client filter uses the search field of Slice 12. Vehicle and driver are dropdowns. All three also offer inactive records, marked as inactive. The sort offers `Najnovije` (default), `Najstarije`, `Najveća cena` (compared in EUR), and `Najviše kilometara`. The reset button of Slice 20 also clears these filters.

Labels and the search placeholder are proposed in the implementation preview.

## Acceptance criteria

- Each filter returns exactly the matching trips, and all filters combine with the period.
- A search finds a trip by a city, a company at a stop, or the note. A word found only in the client's name does not match.
- `š` finds `Š`; `s` does not find `š`.
- `Najveća cena` compares EUR and RSD trips by their EUR amounts. Ties and equal dates put the last entered trip first, and paging stays stable.
- Choices apply at once with the text in the search field; typing alone sends no request; every change returns to page 1.
- Inactive clients, vehicles, and drivers can be chosen as filters and are marked; a driver with a repeated name shows the number.
- Trips outside the period or the chosen client, vehicle, and driver are not read from the database.
- Invalid parameter values return `400`; an empty value counts as absent.
- On a narrow screen, choosing Metalac gives `Filteri (1)` and `01.03.2026. – 31.03.2026. · Metalac`. The sort is neither counted nor shown.

## Affected boundaries

- Persistence (filters in the database)
- Application services and API (search, sort)
- Frontend (filter bar)

This is not an implementation checklist.

## Blocked by

- Slice 12 — Type to find a client and a city in the trip form
- Slice 20 — Show trips of a period, starting with the current month

## Out of scope

- The `Postojeće` / `Obrisane` filter (Slice 25)
- Export and print

## Verification

- Integration tests for each filter and combination, the search fields, every sort with ties, and `400` cases; a test that the filters are part of the database query.
- Frontend tests for the controls, the apply rules, inactive marks, reset, and the box.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Trip list filters", "Trip list columns and sorting", "Trip list on the server"
- `docs/DESIGN.md` — "Vehicle and driver API" (query value rules)
- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen filter box", "List search", "Filter labels"
