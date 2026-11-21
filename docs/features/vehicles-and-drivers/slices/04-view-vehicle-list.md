# Slice 04 — View the vehicle list

## Goal

Every signed-in user with a normal session can open `/vozila` from the side menu and see the active vehicles sorted by plate, with their operational status, estimated mileage, consumption norm, and the expiration warnings of both dates, as a table on wide screens and as cards on narrow screens.

## What to build

**Reference data.** Add the vehicle operational-status table holding only the unique stable code. The production seed adds each missing code among `AVAILABLE`, `IN_SERVICE`, and `ON_TRIP` and never changes or removes an existing row.

**Data.** Add the vehicle record as described in `docs/DESIGN.md`: normalized registration plate, make, model, starting mileage, optional registration expiration and next inspection dates, optional consumption norm, operational status, the `Aktivno`/`Neaktivno` state, the stored deactivation reason, time, and acting administrator, and the integer `Version`. No vehicle data is seeded.

**API.** `GET /api/vehicles`, protected by the fallback normal-session policy. In this slice it returns the default view only: active vehicles sorted by registration plate using `sr-Latn-RS` collation, 25 per page, in the agreed page shape. Each item uses the agreed vehicle shape except `currentDriver`, which Slice 08 adds. `estimatedMileage` equals `startingMileage` until trips exist. `registrationExpiryWarning` and `nextInspectionWarning` are `none`, `expiringSoon`, or `expired`, calculated from the server's local calendar date: `expiringSoon` from 30 calendar days before the date through the date itself, `expired` from the next day; `none` when the date is absent or further away.

**Frontend.**
- Add `/vozila` inside `NormalSessionRoute`, open to every role. The side menu gains a `Vozila` entry (icon `truck`, under `Glavni meni`, after `Vozači`) for every role with a normal session. No home-page link is added.
- The page uses the shared new look: page head with the title `Vozila`, the shared table look, and the shared pager with `Prikazano {N} od {ukupno}`.
- Columns: registration plate; make and model; operational status (`Slobodno`, `Na servisu`, `Na turi`, mapped from the code); estimated mileage labeled as an estimate (for example `125.000 km (procena)`); `Normativ potrošnje`; registration expiration date and next inspection date, each with its `Uskoro ističe` or `Isteklo` badge; the `Aktivno`/`Neaktivno` state.
- Narrow screen (860 px or less, shared card list): the top area has the plate as the card heading; the middle area shows make and model, the operational status, the estimated mileage with its estimate label, the consumption norm, and both dates with their badges; the bottom area holds the row actions added by later slices. The card shows no `Aktivno`/`Neaktivno` pill; Slice 10 adds it, once inactive vehicles can exist.

Wording and number formats that `docs/DESIGN.md` does not fix (empty-list text, the norm's display such as `32,5 l/100 km`) are proposed in the implementation preview.

## Acceptance criteria

- Starting the server twice leaves exactly the three statuses; an existing status row is not changed.
- `GET /api/vehicles` returns `200` to every role with a normal session; anonymous gets `401`, a restricted session `403`, both empty.
- By default only active vehicles are returned, sorted by plate following the Serbian alphabet; pages hold at most 25 rows; a page beyond the last returns an empty list with the total; a page below 1 returns `400`.
- Each item contains the agreed vehicle fields except `currentDriver`; `estimatedMileage` equals `startingMileage`.
- With the server date 19.11.2026 and a date of 20.12.2026 the warning is `none`; on 20.11.2026 and on 20.12.2026 it is `expiringSoon`; on 21.12.2026 it is `expired`. An absent date gives `none`. The browser's date is never used.
- The response carries `no-store`.
- The side menu shows `Vozila` to an `Administrator`, an `Operator`, and a `Viewer`, and it opens `/vozila` with the entry highlighted.
- `/vozila` shows the columns with the mapped status labels, the estimate label, the two badges, and the `Aktivno` state.
- With a narrow screen stubbed, the cards are shown and no table is in the DOM; each card's heading is the plate and its middle shows the listed values; no card shows an `Aktivno`/`Neaktivno` pill.

## Affected boundaries

- Persistence (status table, vehicle table, migration)
- Infrastructure (production seed)
- API (list endpoint, generated frontend types)
- Application services (list query, warning calculation, mapping)
- Frontend (page, route, side-menu entry, table and card content)

This is not an implementation checklist.

## Blocked by

- UI restyle Slice 01 — Show every normal-session page in the shared layout with the side menu
- UI restyle Slice 03 — Show the user list in the new look (shared page head, table look, and pager)
- UI restyle Slice 09 — Show the user list as cards on a narrow screen (shared card list, hook, and test helper)

## Out of scope

- The current-driver column, card line, and `currentDriver` (Slice 08)
- Filters, search, and other sort orders (Slice 11)
- Every write action and `Novo vozilo` (Slices 05–07, 10, 12)
- The `Neaktivno` label tooltip and the state pill on the card; no inactive vehicle can exist yet (Slice 10)
- Expiration warnings on the dashboard, export, print, and status-definition management (deferred)
- Adding trip distances to the estimated mileage (trips feature)

## Verification

- Production seed tests: two starts leave three statuses; an existing row is kept.
- Integration tests for authorization, the default filter and plate order with Serbian letters, paging boundaries, the item shape, the warning boundaries using `MutableTimeProvider`, and `no-store`.
- Frontend tests for the route, the `Vozila` menu entry for every role, the status labels, the estimate label, the badges, and the narrow-screen cards (heading, content, no state pill, table absent).
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Goal and scope of the first version": production seed, including the vehicle-status rule
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": scope; status codes; estimated mileage; warning dates and "today"; "Vehicle list"; "Vehicle and driver pages and permissions" (side-menu entry); "Vehicle and driver API" (vehicle shape, page shape)
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes" (`Aktivno`/`Neaktivno` wording for vehicles)
- `docs/DESIGN.md` — "Application look and navigation": "Side menu", "Narrow-screen list layout", "Further mockup parts"
- `docs/DESIGN.md` — "Lists, filtering, and export"
- `CONTEXT.md` — **Vehicle**, **Vehicle operational status**, **Estimated Mileage**, **Consumption Norm**
