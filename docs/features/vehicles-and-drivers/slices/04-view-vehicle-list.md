# Slice 04 — View the vehicle list

## Goal

Every signed-in user with a normal session can open `/vozila` and see the active vehicles sorted by plate, with their operational status, estimated mileage, consumption norm, and the expiration warnings of both dates.

## What to build

**Reference data.** Add the vehicle operational-status table holding only the unique stable code. The production seed adds each missing code among `AVAILABLE`, `IN_SERVICE`, and `ON_TRIP` and never changes or removes an existing row.

**Data.** Add the vehicle record as described in `docs/DESIGN.md`: normalized registration plate, make, model, starting mileage, optional registration expiration and next inspection dates, optional consumption norm, operational status, the `Aktivan`/`Neaktivan` state, the stored deactivation reason, time, and acting administrator, and the integer `Version`. No vehicle data is seeded.

**API.** `GET /api/vehicles`, protected by the fallback normal-session policy. In this slice it returns the default view only: active vehicles sorted by registration plate using `sr-Latn-RS` collation, 25 per page, in the agreed page shape. Each item uses the agreed vehicle shape except `currentDriver`, which Slice 08 adds. `estimatedMileage` equals `startingMileage` until trips exist. `registrationExpiryWarning` and `nextInspectionWarning` are `none`, `expiringSoon`, or `expired`, calculated from the server's local calendar date: `expiringSoon` from 30 calendar days before the date through the date itself, `expired` from the next day; `none` when the date is absent or further away.

**Frontend.**
- Add `/vozila` inside `NormalSessionRoute`, open to every role; the home page shows a `Vozila` link to every role.
- Columns: registration plate; make and model; operational status (`Slobodno`, `Na servisu`, `Na turi`, mapped from the code); estimated mileage labeled as an estimate (for example `125.000 km (procena)`); `Normativ potrošnje`; registration expiration date and next inspection date, each with its `Uskoro ističe` or `Isteklo` badge; the `Aktivan`/`Neaktivan` state.

Wording and number formats that `docs/DESIGN.md` does not fix (headings, empty-list text, the norm's display such as `32,5 l/100 km`) are proposed in the implementation preview.

## Acceptance criteria

- Starting the server twice leaves exactly the three statuses; an existing status row is not changed.
- `GET /api/vehicles` returns `200` to every role with a normal session; anonymous gets `401`, a restricted session `403`, both empty.
- By default only active vehicles are returned, sorted by plate following the Serbian alphabet; pages hold at most 25 rows; a page beyond the last returns an empty list with the total; a page below 1 returns `400`.
- Each item contains the agreed vehicle fields except `currentDriver`; `estimatedMileage` equals `startingMileage`.
- With the server date 19.11.2026 and a date of 20.12.2026 the warning is `none`; on 20.11.2026 and on 20.12.2026 it is `expiringSoon`; on 21.12.2026 it is `expired`. An absent date gives `none`. The browser's date is never used.
- The response carries `no-store`.
- `/vozila` shows the columns with the mapped status labels, the estimate label, and the two badges; the `Vozila` link is visible to every role.

## Affected boundaries

- Persistence (status table, vehicle table, migration)
- Infrastructure (production seed)
- API (list endpoint, generated frontend types)
- Application services (list query, warning calculation, mapping)
- Frontend (page, route, home link)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- The current-driver column and `currentDriver` (Slice 08)
- Filters, search, and other sort orders (Slice 11)
- Every write action (Slices 05–07, 10, 12)
- The `Neaktivan` label tooltip; no inactive vehicle can exist yet (Slice 10)
- Expiration warnings on the dashboard, export, print, and status-definition management (deferred)
- Adding trip distances to the estimated mileage (trips feature)

## Verification

- Production seed tests: two starts leave three statuses; an existing row is kept.
- Integration tests for authorization, the default filter and plate order with Serbian letters, paging boundaries, the item shape, the warning boundaries using `MutableTimeProvider`, and `no-store`.
- Frontend tests for the route, the home link, the status labels, the estimate label, and the badges.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Goal and scope of the first version": production seed, including the vehicle-status rule
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": scope; status codes; estimated mileage; warning dates and "today"; "Vehicle list"; "Vehicle and driver API" (vehicle shape, page shape)
- `docs/DESIGN.md` — "Lists, filtering, and export"
- `CONTEXT.md` — **Vehicle**, **Vehicle operational status**, **Estimated Mileage**, **Consumption Norm**
