# Slice 11 — Filter, search, and sort the vehicle list

## Goal

Users can narrow and order the vehicle list: by lifecycle state, operational status, and warnings; by text across plate, make, model, and driver name; and by four sort orders.

## What to build

**API.** `GET /api/vehicles` accepts:
- `status`: `active` (default), `inactive`, `all`;
- `operationalStatus`: `AVAILABLE`, `IN_SERVICE`, `ON_TRIP`; absent means all;
- `warningsOnly`: boolean, default `false`; when true, only vehicles with at least one date in `expiringSoon` or `expired`;
- `search`: trimmed, blank means no search; case-insensitive substring across plate, make, model, and the current driver's first and last name, using `sr-Latn-RS` uppercasing without ignoring diacritics (`š` finds `Š`; `s` does not find `š`);
- `sort`: `plate` (default), `makeModel` (make, then model), `estimatedMileage`, `nearestExpiration` (the earlier of the two dates; vehicles without either date after all others), always ascending, with the plate as the final tie-breaker;
- `page`.

Values are accepted only as these names in any letter case. An unknown or numeric value, a comma-separated combination, or a filter or sort parameter given more than once returns `400` `ValidationProblemDetails`; an empty value counts as absent. The warning filter and sort use the server's local date.

**Frontend.** Controls on `/vozila`: lifecycle `Aktivna` / `Neaktivna` / `Sva`; operational status (all, `Slobodno`, `Na servisu`, `Na turi`); `Samo sa upozorenjem`; one search field with `Pretraži`; sort choice. Choices apply as soon as they change, the search applies on `Pretraži` or Enter and with any choice change, typing alone sends nothing, and every change returns to page 1.

## Acceptance criteria

- `status=inactive` returns only inactive vehicles and `all` both; the default stays active.
- `operationalStatus=IN_SERVICE` returns only vehicles `Na servisu`.
- `warningsOnly=true` keeps exactly the vehicles with at least one `expiringSoon` or `expired` date on the server's date.
- Searching `253` finds `BG 253-KL`; `petrović` finds a vehicle whose driver is `Petrović`; `š` finds `Š`; `s` does not find `š`; blank search returns the unfiltered view.
- Each sort orders ascending with the plate as tie-breaker; `nearestExpiration` puts expired dates first and vehicles without dates last.
- Unknown, numeric, combined, or repeated `status`, `operationalStatus`, `warningsOnly`, or `sort` values return `400`; an empty value is treated as absent.
- On `/vozila` an inactive vehicle found through `Neaktivna` shows its `Neaktivan` tooltip; the controls follow the apply rules and return to page 1.

## Affected boundaries

- API (query parameters, generated types)
- Application services (filtering, search, sorting)
- Frontend (list controls)

This is not an implementation checklist.

## Blocked by

- Slice 08 — Assign or remove a vehicle's driver (search by driver name)
- Slice 10 — Deactivate a vehicle (inactive vehicles to filter)

## Out of scope

- Ignoring spaces or hyphens in plate search (not part of the design)
- Export and print (deferred)

## Verification

- Integration tests for each filter, their combination, the search rules with Serbian letters, each sort including vehicles without dates and the tie-breaker, the warning filter with `MutableTimeProvider`, and every `400` case.
- Frontend tests for the controls and their apply rules.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicle list" (filters, search, sort); "Vehicle and driver API" (`GET /api/vehicles` parameters and value rules)
- `docs/DESIGN.md` — warning "today" rule
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (list controls, nearest-expiration sort)
- `docs/DESIGN.md` — "User list" (`sr-Latn-RS` search rule referenced by the vehicle list)
