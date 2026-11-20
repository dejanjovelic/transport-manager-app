# Slice 07 — Change a vehicle's operational status

## Goal

An operator or administrator can set a vehicle to `Slobodno`, `Na servisu`, or `Na turi` through `Promeni status` on its row.

## What to build

**API.** `PUT /api/vehicles/{id}/status` with `status` (`AVAILABLE`, `IN_SERVICE`, `ON_TRIP`) and `version`, protected by `OperatorOrAdministrator` and the anti-forgery header. A missing or unknown status is a field error (`Izabrani status nije ispravan.`); a missing version is `Verzija vozila je obavezna.`

Checks: request format, vehicle exists (`404`), version current (`409`). On success the status changes, the version rises by 1, and one `VehicleStatusChanged` entry records `Status: { Old, New }` as codes. Choosing the current status returns `200` without a version change or entry; a stale one gets `409`. The reply is `200` with the full vehicle. The write runs inside the busy retry policy.

**Frontend.** `Promeni status` in the row-actions column (hidden for a `Viewer`) opens a small dialog with one choice of status, opened directly from the row and its version. The row updates in place. After `409` the dialog reloads the vehicle and resets the choice to the reloaded status. The shared handling applies, with the remembered-outcome hint on `VEHICLE_VERSION_CONFLICT`.

## Acceptance criteria

- An `Operator` and an `Administrator` can change the status; the reply has the new status and `version` raised by 1. A `Viewer` gets `403`.
- An unknown status value, a numeric value, or a missing status is rejected as a field error with the agreed message.
- `404` for an unknown vehicle; `409` `VEHICLE_VERSION_CONFLICT` for a stale version, changing nothing.
- The audit entry is `Status: { "Old": "AVAILABLE", "New": "IN_SERVICE" }` (codes, not labels).
- Choosing the current status returns `200`, keeps the version, and writes no entry.
- An edit dialog opened before the status change gets `409` on save.
- The dialog shows the Serbian labels; after a `409` it shows the reloaded status.

## Affected boundaries

- API (status endpoint, generated frontend types)
- Application services (version check, no-op, audit)
- Persistence (vehicle, audit entry)
- Frontend (status dialog)

This is not an implementation checklist.

## Blocked by

- Slice 05 — Create a vehicle

## Out of scope

- Refusing a status change on an inactive vehicle and the disabled button (Slice 10)
- Deriving the status from trips (never; the status is manual)
- Managing status definitions (deferred)

## Verification

- Integration tests for authorization, field errors, `404`, `409`, the audit entry, the no-op, and the `409` of an earlier-opened edit.
- Frontend tests for the dialog labels, in-place update, and `409` reload.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": manual status; `Promeni status`; every action raises the version
- `docs/DESIGN.md` — "Vehicle and driver API" (`PUT /api/vehicles/{id}/status`); "Vehicle and driver error codes"
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`VehicleStatusChanged`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions"
- `CONTEXT.md` — **Vehicle operational status**
