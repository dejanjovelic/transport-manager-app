# Slice 07 — Change a vehicle's operational status

## Goal

An operator or administrator can set a vehicle to `Slobodno`, `Na servisu`, or `Na turi` through `Promeni status` in the row's `Još ▾` menu.

## What to build

**API.** `PUT /api/vehicles/{id}/status` with `status` (`AVAILABLE`, `IN_SERVICE`, `ON_TRIP`) and `version`, protected by `OperatorOrAdministrator` and the anti-forgery header. A missing or unknown status is a field error (`Izabrani status nije ispravan.`); a missing version is `Verzija vozila je obavezna.`

Checks: request format, vehicle exists (`404`), version current (`409`). On success the status changes, the version rises by 1, and one `VehicleStatusChanged` entry records `Status: { Old, New }` as codes. Choosing the current status returns `200` without a version change or entry; a stale one gets `409`. The reply is `200` with the full vehicle. The write runs inside the busy retry policy.

**Frontend.**
- The vehicle row, and the bottom area of the vehicle card on a narrow screen, gain the shared `Još ▾` menu (hidden for a `Viewer`) with `Promeni status`. An `Operator` now sees `Izmeni` and `Još ▾`.
- Shared `Još` menu: when the menu closes for any reason while focus is inside it, focus returns to `Još`. Today a scroll that moves `Još`, a window resize, or a reason bubble opening closes the menu and leaves focus on the page itself. The fix is in the shared component, so it also applies to the user list. A press on another control still reaches that control, as `docs/DESIGN.md` already requires (decided by the user on 2026-12-09 in the review of UI restyle Slice 06).
- `Promeni status` opens a small centred dialog with one choice of status, opened directly from the row and its version. The row updates in place.
- After a successful change the pop-up `Status vozila {plate} je promenjen.` appears. When the chosen status equals the existing one (the reply carries the same version that was sent), the dialog closes without a pop-up.
- After `409` the dialog reloads the vehicle and resets the choice to the reloaded status. The shared handling applies, with the remembered-outcome hint on `VEHICLE_VERSION_CONFLICT`.

## Acceptance criteria

- An `Operator` and an `Administrator` can change the status; the reply has the new status and `version` raised by 1. A `Viewer` gets `403`.
- The status is accepted in any letter case, trimmed, and stored as its upper-case code, as the role in a role change. An unknown status value, a numeric value sent as text (`"1"`), a blank or null value, or a missing status is rejected as a field error with the agreed message; a JSON number keeps the framework's generic JSON error, as for roles. (Changed by the user on 2026-12-15, during the implementation of this slice.)
- `404` for an unknown vehicle; `409` `VEHICLE_VERSION_CONFLICT` for a stale version, changing nothing.
- The audit entry is `Status: { "Old": "AVAILABLE", "New": "IN_SERVICE" }` (codes, not labels).
- Choosing the current status returns `200`, keeps the version, and writes no entry; the UI shows no pop-up.
- An edit form opened before the status change gets `409` on save.
- `Promeni status` is in the `Još` menu on a row and on a card, and the `Još` button is hidden for a `Viewer`.
- When the `Još` menu closes for any reason while focus is inside it (including a scroll that moves `Još`, a window resize, and a reason bubble opening), focus returns to `Još`, on the vehicle list and on the user list.
- The dialog shows the Serbian labels; after a `409` it shows the reloaded status.
- After a real change the pop-up `Status vozila {plate} je promenjen.` appears once.

## Affected boundaries

- API (status endpoint, generated frontend types)
- Application services (version check, no-op, audit)
- Persistence (vehicle, audit entry)
- Frontend (`Još` menu on vehicle rows and cards, status dialog, pop-up; the shared `Još` menu's focus after closing, which also changes the user list)

This is not an implementation checklist.

## Blocked by

- Slice 05 — Create a vehicle
- UI restyle Slice 02 — Restyle the screens without the side menu, the session warnings, and the centred dialogs (centred-dialog look)
- UI restyle Slice 06 — Move the less frequent user actions into the `Još` menu (the shared menu)
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up

## Out of scope

- Refusing a status change on an inactive vehicle and the blocked menu item (Slice 10)
- Deriving the status from trips (never; the status is manual)
- Managing status definitions (deferred)

## Verification

- Integration tests for authorization, field errors, `404`, `409`, the audit entry, the no-op, and the `409` of an earlier-opened edit.
- Frontend tests for the `Još` menu on a row and a card, its absence for a `Viewer`, focus returning to `Još` when the menu closes on a scroll, a resize, or a reason bubble opening, the dialog labels, the in-place update, the `409` reload, the pop-up after a change, and no pop-up after choosing the current status.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": manual status; `Promeni status`; every action raises the version
- `docs/DESIGN.md` — "Vehicle and driver API" (`PUT /api/vehicles/{id}/status`); "Vehicle and driver error codes"
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`VehicleStatusChanged`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions"
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists" (vehicle rows), "Centred dialogs", "Success pop-ups" (accuracy rule)
- `CONTEXT.md` — **Vehicle operational status**, **More-actions menu**
