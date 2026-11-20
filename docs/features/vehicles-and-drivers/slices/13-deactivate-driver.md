# Slice 13 — Deactivate a driver

## Goal

An administrator can deactivate a driver with a required reason, for example when the driver leaves. The driver is removed from their vehicle, can no longer be chosen for a vehicle, and stays visible as a read-only record.

## What to build

**API.** `POST /api/drivers/{id}/deactivate` with `reason`, protected by the `Administrator` policy and the anti-forgery header; reason rules and message as for vehicles. No version is used. Inside one transaction on freshly read data: driver exists (`404`), not already inactive (`400` `DRIVER_ALREADY_INACTIVE` — `Vozač je već neaktivan.`). On success: `IsActive` false; the reason, time, and administrator's identifier and full name are stored; the driver's version rises by 1; one `DriverDeactivated` entry records `IsActive` and `DeactivationReason`. When the driver was on a vehicle, that vehicle's current driver is cleared, its version rises by 1, and a second entry `VehicleDriverRemovedOnDriverDeactivation` on the vehicle records `CurrentDriver: { Old: driver, New: null }`. The reply is `200` with the driver. The write runs inside the busy retry policy.

**Inactive driver rules.**
- Editing an inactive driver returns `400` `DRIVER_INACTIVE` — `Neaktivan vozač se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.` (after `404` and `409`).
- Choosing an inactive driver through `Dodeli vozača` or on vehicle creation returns `400` `DRIVER_INACTIVE` — `Neaktivan vozač se ne može dodeliti vozilu.`; for assignment it is checked after "driver exists" and before "driver on another vehicle"; on vehicle creation a taken plate still wins (`VEHICLE_PLATE_TAKEN`).
- `GET /api/drivers/assignable` offers only active drivers, with and without `vehicleId`.

**Frontend.**
- For an `Administrator`, the driver row's status-action slot shows `Deaktiviraj` on an active driver; hidden for an `Operator` and a `Viewer`. It opens a dialog with the required reason.
- After success the row updates in place: `Neaktivan` with the tooltip in the agreed form, `Izmeni` disabled with `Neaktivan vozač se ne može menjati.`, and `Deaktiviraj` no longer shown. When the driver had a vehicle, the vehicle list is marked stale.
- The `Dodeli vozača` dialog and the `Novo vozilo` form show `DRIVER_INACTIVE`, stay open, and reload the picker.
- The shared handling applies, with the remembered-outcome hint on `DRIVER_ALREADY_INACTIVE`.

## Acceptance criteria

- An `Administrator` gets `200`; an `Operator` and a `Viewer` get an empty `403`; anonymous `401`.
- A blank or too-long reason is a field error; an unknown driver `404`; an inactive driver `DRIVER_ALREADY_INACTIVE`.
- A driver on `BG 253-KL` is removed from it; both versions rise by 1; exactly the two agreed entries are written in one transaction. A driver without a vehicle gets only `DriverDeactivated`.
- A dialog for that vehicle opened before the deactivation gets `409`.
- Editing the inactive driver returns `DRIVER_INACTIVE` with the edit message; choosing them for a vehicle (assign or create) returns `DRIVER_INACTIVE` with the assignment message, and nothing is saved.
- The assignable list never contains an inactive driver.
- Of two concurrent deactivations, one succeeds and the other gets `DRIVER_ALREADY_INACTIVE`.
- The row shows the label, tooltip, and disabled `Izmeni`; the vehicle list no longer shows the driver once read again.

## Affected boundaries

- API (deactivate endpoint, generated types)
- Application services (deactivation, removal from the vehicle, inactive-driver rules, audit)
- Persistence (driver, vehicle, audit entries)
- Frontend (status-action slot, reason dialog, inactive row, picker reload)

This is not an implementation checklist.

## Blocked by

- Slice 03 — Edit a driver
- Slice 09 — Choose a driver when creating a vehicle

## Out of scope

- Finding inactive drivers after the list is read again (Slice 14)
- Reactivation (Slice 15)
- Changing historical trips (none exist; never changed)

## Verification

- Integration tests for authorization, reason rules, each rejection, the stored data, the two audit entries and both versions, the race, the `409` of an earlier-opened vehicle dialog, both `DRIVER_INACTIVE` messages with their check order, and the assignable list.
- Frontend tests for the slot by role, the reason dialog, the tooltip, the disabled `Izmeni`, and the picker reload on `DRIVER_INACTIVE`.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes": administrator only, reason, stored data, removal of the assignment, read-only record
- `docs/DESIGN.md` — "Version storage for vehicles and drivers" (vehicle version rises on automatic removal)
- `docs/DESIGN.md` — "Vehicle and driver error codes" (`DRIVER_INACTIVE` messages, assignment check order); "Driver picker"
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`DriverDeactivated`, `VehicleDriverRemovedOnDriverDeactivation`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions"
