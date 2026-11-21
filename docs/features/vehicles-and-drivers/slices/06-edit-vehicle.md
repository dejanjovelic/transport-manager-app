# Slice 06 — Edit a vehicle

## Goal

An operator or administrator can correct a vehicle's plate, make, model, starting mileage, dates, and consumption norm through `Izmeni podatke`, without overwriting a newer change.

## What to build

**API.** `PUT /api/vehicles/{id}` with the seven edit fields and `version`, protected by `OperatorOrAdministrator` and the anti-forgery header. Field rules, plate normalization, and messages are those of Slice 05; a missing version is a field error (`Verzija vozila je obavezna.`).

Checks: request format, vehicle exists (`404`), version current (`409` `VEHICLE_VERSION_CONFLICT`, comparing the sent version), then `VEHICLE_PLATE_TAKEN` when the new plate matches another vehicle (the vehicle's own plate never conflicts with itself, including a differently formatted input such as `bg253kl`). The edit never changes the status or the driver. On success the version rises by 1 and one `VehicleUpdated` entry lists only the changed fields, with `EntityKey` the plate after the change. An unchanged save returns `200` without raising the version or writing an entry; a stale unchanged save gets `409`. The reply is `200` with the full vehicle; warnings and estimated mileage reflect the new values. The write runs inside the busy retry policy, and a constraint violation from a race returns `VEHICLE_PLATE_TAKEN`.

**Frontend.** `Izmeni podatke` on the vehicle row, and in the bottom area of the vehicle card on a narrow screen (both hidden for a `Viewer`), opens the edit form as the side panel prefilled from the row. After success the panel closes, the row updates in place from the reply, and the pop-up `Podaci vozila {plate} su sačuvani.` appears with the plate from the reply, also after a save that changed nothing. After `409` the panel reloads the vehicle and replaces the typed values and version. The shared handling applies, with the remembered-outcome hint on `VEHICLE_VERSION_CONFLICT` and `VEHICLE_PLATE_TAKEN`.

## Acceptance criteria

- An `Operator` and an `Administrator` can change each field; the reply has the new values and `version` raised by 1. A `Viewer` gets `403`.
- Changing the starting mileage changes `estimatedMileage` accordingly; changing a date updates its warning.
- `404` `VEHICLE_NOT_FOUND` for an unknown id; `409` `VEHICLE_VERSION_CONFLICT` — `Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.` for a stale version, changing nothing.
- A plate equal to another vehicle's (ignoring case, spaces, and hyphens) returns `VEHICLE_PLATE_TAKEN` naming that vehicle; re-entering the vehicle's own plate in another format is accepted.
- The status and the driver are unchanged by an edit.
- The audit entry lists only changed fields under the entity property names (for example `RegistrationPlate`); after a plate change `EntityKey` is the new plate.
- An unchanged save returns `200`, keeps the version, and writes no entry; a stale one returns `409`.
- The row-actions column is hidden for a `Viewer`; `Izmeni podatke` on a row and on a card opens the prefilled panel; after a `409` the panel shows the reloaded values.
- After a successful save, including an unchanged one, the pop-up `Podaci vozila {plate} su sačuvani.` appears with the plate after the change.

## Affected boundaries

- API (edit endpoint, generated frontend types)
- Application services (version check, plate rule, change detection, audit)
- Persistence (vehicle, audit entry)
- Frontend (edit side panel, row actions and card actions, pop-up)

This is not an implementation checklist.

## Blocked by

- Slice 05 — Create a vehicle
- UI restyle Slice 07 — Open the user create and edit forms as a side panel
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up

## Out of scope

- Status change (Slice 07) and driver assignment (Slice 08)
- Refusing an edit of an inactive vehicle and the blocked `Izmeni podatke` (Slice 10)

## Verification

- Integration tests for authorization, `404`, `409` including a stale unchanged save, the plate rule including the own plate in another format, the derived values, the change-only audit entry, and the no-op.
- Frontend tests for the prefilled panel from a row and from a card, the in-place update, the `409` reload, and the pop-up (including after an unchanged save).
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": `Izmeni podatke` fields; starting mileage stays editable; plate rules
- `docs/DESIGN.md` — "Version storage for vehicles and drivers"; "Vehicle and driver error codes"
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`VehicleUpdated`, field-name rule, `EntityKey`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions"
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists" (edit label, vehicle rows), "Side panel for create and edit forms", "Success pop-ups" (accuracy rule)
