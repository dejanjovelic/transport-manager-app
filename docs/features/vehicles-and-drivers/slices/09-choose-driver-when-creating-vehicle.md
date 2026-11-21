# Slice 09 — Choose a driver when creating a vehicle

## Goal

When creating a vehicle, an operator or administrator can optionally choose its driver in the `Novo vozilo` panel.

## What to build

**API.**
- `POST /api/vehicles` accepts an optional `driverId`. When present, the driver must exist (`404` `DRIVER_NOT_FOUND`) and must not be on another vehicle (`400` `DRIVER_ALREADY_ASSIGNED` naming that vehicle's plate; a constraint violation from a race returns the same code). Nothing is created when a check fails.
- The `VehicleCreated` entry records `CurrentDriver` as `{ Old: null, New: { "Id", "Name": "Prezime Ime" } }`, or `New: null` without a driver. The new vehicle still starts as `AVAILABLE`.
- `GET /api/drivers/assignable` without `vehicleId` returns only drivers who have no vehicle, in the agreed order.

**Frontend.** The `Novo vozilo` side panel gains an optional driver field fed by `GET /api/drivers/assignable` with the picker hint; leaving it empty means no driver. On `DRIVER_ALREADY_ASSIGNED` the panel shows the message, stays open, keeps the input, and reloads the picker. Creating a vehicle with a driver marks the driver list stale. The pop-up after success stays the one from Slice 05.

**Check order.** An unknown driver returns `404` `DRIVER_NOT_FOUND` before any `400`. When the plate is taken and the chosen driver is on another vehicle, the response is `VEHICLE_PLATE_TAKEN`.

## Acceptance criteria

- Creating with a free driver returns `201` with that `currentDriver`; the driver list shows the new plate for that driver once read again.
- Creating with a driver on `BG 253-KL` returns `DRIVER_ALREADY_ASSIGNED` — `Vozač je već dodeljen vozilu BG 253-KL.`; an unknown driver returns `404` `DRIVER_NOT_FOUND`; in both cases no vehicle is created.
- Of two concurrent creates choosing the same driver, one succeeds and the other gets `DRIVER_ALREADY_ASSIGNED`, not `500`.
- The audit entry records the chosen driver reference, or `null`.
- The assignable list without `vehicleId` contains only drivers without a vehicle.
- When the plate is taken and the chosen driver is on another vehicle, the response is `VEHICLE_PLATE_TAKEN`; with an unknown driver and a taken plate it is `404` `DRIVER_NOT_FOUND`.

## Affected boundaries

- API (create request, assignable endpoint without `vehicleId`, generated types)
- Application services (create checks, audit)
- Frontend (driver field in the create panel)

This is not an implementation checklist.

## Blocked by

- Slice 08 — Assign or remove a vehicle's driver
- UI restyle Slice 07 — Open the user create and edit forms as a side panel (already required through Slice 05)

## Out of scope

- Refusing an inactive driver and excluding inactive drivers from the picker (Slice 13)

## Verification

- Integration tests for each check, the race, the audit content, the assignable list without `vehicleId`, and the check order (taken plate with an assigned driver; unknown driver with a taken plate).
- Frontend tests for the optional field in the panel, the hint, and the reload after `DRIVER_ALREADY_ASSIGNED`.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": optional driver on creation; "Driver picker" (without `vehicleId`)
- `docs/DESIGN.md` — "Vehicle and driver API" (`POST /api/vehicles` with optional `driverId`)
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`VehicleCreated`, `CurrentDriver`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (cross-list staleness, vehicle creation check order)
- `docs/DESIGN.md` — "Application look and navigation": "Side panel for create and edit forms"
