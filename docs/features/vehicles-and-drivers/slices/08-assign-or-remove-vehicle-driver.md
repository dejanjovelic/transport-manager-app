# Slice 08 — Assign or remove a vehicle's driver

## Goal

An operator or administrator can assign a driver to a vehicle or remove the current one through `Dodeli vozača` in the row's `Još ▾` menu. A driver is on at most one vehicle, and both lists show the current assignment.

## What to build

**Data.** The vehicle stores its current driver. A database unique constraint on that reference (ignoring vehicles without a driver) guarantees that a driver is on at most one vehicle, also when two saves race.

**API.**
- `GET /api/drivers/assignable?vehicleId=` (normal-session policy, no paging): drivers who have no vehicle plus that vehicle's current driver, sorted by last name, first name, identifier. An unknown `vehicleId` returns `404` `VEHICLE_NOT_FOUND`.
- `PUT /api/vehicles/{id}/driver` with `driverId` (`null` removes) and `version`, protected by `OperatorOrAdministrator` and the anti-forgery header. Checks in order: vehicle exists (`404` `VEHICLE_NOT_FOUND`), version current (`409`), driver exists (`404` `DRIVER_NOT_FOUND`), driver not on another vehicle (`400` `DRIVER_ALREADY_ASSIGNED` naming that vehicle's plate; a constraint violation from a race returns the same code).
- Choosing the current driver, or removing from a vehicle without one, writes nothing after the checks: `200` with the unchanged vehicle, same version, no audit entry. The service checks this explicitly in code, not through EF Core change tracking.
- Otherwise the vehicle's version rises by 1 and one `VehicleDriverChanged` entry records `CurrentDriver: { Old, New }`, each a `{ "Id", "Name": "Prezime Ime" }` reference as of that moment, or `null`. The reply is `200` with the full vehicle.
- The vehicle shape gains `currentDriver` (`{ id, firstName, lastName }` or `null`); the driver shape gains `currentVehicle` (`{ id, plate }` or `null`).

**Frontend.**
- The vehicle list gains the current-driver column (`Prezime Ime` or `—`), and the vehicle card's middle area gains the same value. The driver list gains the `Vozilo` column (plate or `—`), and the driver card's middle area gains the same value.
- `Dodeli vozača` in the vehicle's `Još ▾` menu, on a row and on a card (hidden for a `Viewer`), opens a centred dialog with the picker from `GET /api/drivers/assignable?vehicleId=`, the option `— bez vozača —`, and the hint `Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.`
- On `DRIVER_ALREADY_ASSIGNED` the dialog shows the message, stays open, and reloads the picker. After `409` it reloads the vehicle and resets the choice. The shared handling applies.
- The vehicle row updates in place. Assigning or removing a driver marks the driver list stale; from now on a driver edit (Slice 03) marks the vehicle list stale too.
- Pop-ups: after assigning or replacing a driver, `Vozač vozila {plate} je promenjen.`; after removing the driver, `Vozač je uklonjen sa vozila {plate}.` When the choice equals the existing state (re-choosing the current driver, or `— bez vozača —` on a vehicle without a driver; the reply carries the same version that was sent), the dialog closes without a pop-up.

## Acceptance criteria

- An `Operator` and an `Administrator` can assign, replace, and remove a driver; each raises the version by 1 and writes one entry. A `Viewer` gets `403`.
- Assigning a driver who is on `BG 253-KL` to another vehicle returns `400` `DRIVER_ALREADY_ASSIGNED` — `Vozač je već dodeljen vozilu BG 253-KL.` and changes nothing; the driver is never moved automatically.
- Of two concurrent assignments of one driver to two vehicles, one succeeds and the other returns `DRIVER_ALREADY_ASSIGNED`, not `500`.
- Unknown vehicle `404` `VEHICLE_NOT_FOUND`; unknown driver `404` `DRIVER_NOT_FOUND`; stale version `409`, including for a request that would be a no-op.
- Re-choosing the current driver and removing from a vehicle without a driver return `200` with the same version and no entry (tested for both cases); the UI shows no pop-up in either case.
- The audit reference keeps the driver's name as it was; a later rename does not change earlier entries.
- The assignable list with `vehicleId` contains unassigned drivers plus the vehicle's own driver, in the agreed order, and excludes drivers on other vehicles; an unknown `vehicleId` returns `404`.
- Both lists show the assignment in the table and on the cards; after an assignment the driver list shows the new plate once read again.
- `Dodeli vozača` is in the `Još` menu on a row and on a card.
- After an assignment or replacement the pop-up `Vozač vozila {plate} je promenjen.` appears; after a removal `Vozač je uklonjen sa vozila {plate}.`

## Affected boundaries

- Persistence (current-driver reference, unique constraint)
- API (assign endpoint, assignable endpoint, both shapes, generated types)
- Application services (assignment rules, no-op, audit)
- Frontend (`Još` menu item, dialog with picker, two new columns and card lines, cross-list staleness, pop-ups)

This is not an implementation checklist.

## Blocked by

- Slice 05 — Create a vehicle
- UI restyle Slice 02 — Restyle the screens without the side menu, the session warnings, and the centred dialogs (centred-dialog look)
- UI restyle Slice 06 — Move the less frequent user actions into the `Još` menu (the shared menu)
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up

## Out of scope

- Choosing a driver on vehicle creation and the assignable list without `vehicleId` (Slice 09)
- Refusing inactive vehicles and inactive drivers, and excluding inactive drivers from the picker (Slices 10 and 13)
- An assignment action on the driver list (never; assignment happens only on the vehicle)
- Searching by driver name or plate, and the driver-list assignment filter (Slices 11 and 14)

## Verification

- Integration tests for authorization, each check and its order, the race, both no-op cases, the audit content, the assignable list, and both new response fields.
- Frontend tests for the two columns and card lines, the menu item, the picker and hint, `— bez vozača —`, the reload after `DRIVER_ALREADY_ASSIGNED`, cross-list staleness, both pop-up texts, and no pop-up for both no-op cases.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": one vehicle per driver, unique constraint, no automatic move; `Dodeli vozača` and the no-op rule; "Driver picker"
- `docs/DESIGN.md` — "Vehicle and driver API" (`PUT /api/vehicles/{id}/driver`, `GET /api/drivers/assignable`, shapes)
- `docs/DESIGN.md` — "Vehicle and driver error codes"; "Vehicle and driver audit entries" (`VehicleDriverChanged`, driver reference form)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (cross-list staleness)
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists" (vehicle rows), "Centred dialogs", "Narrow-screen list layout", "Success pop-ups" (accuracy rule)
