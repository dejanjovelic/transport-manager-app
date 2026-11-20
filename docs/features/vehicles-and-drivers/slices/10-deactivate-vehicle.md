# Slice 10 — Deactivate a vehicle

## Goal

An administrator can deactivate a vehicle with a required reason, for example when it is sold. The vehicle loses its driver, stays visible as a read-only record, and shows who deactivated it, when, and why.

## What to build

**API.** `POST /api/vehicles/{id}/deactivate` with `reason`, protected by the `Administrator` policy and the anti-forgery header. The reason is required, whitespace normalized, at most 500 characters (`Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.`). The action uses no version. Inside one transaction on freshly read data: vehicle exists (`404`), not already inactive (`400` `VEHICLE_ALREADY_INACTIVE`). On success: `IsActive` false; the reason, time, acting administrator's identifier and full name `Ime Prezime` are stored; the current driver, if any, is removed; the operational status is unchanged; the version rises by 1; one `VehicleDeactivated` entry records `IsActive`, `DeactivationReason`, and `CurrentDriver` only when a driver was removed. The reply is `200` with the vehicle, whose `deactivation` is `{ reason, deactivatedAt, deactivatedByName }`. The write runs inside the busy retry policy.

**Read-only inactive vehicle.**
- Edit, status change, and driver assignment or removal on an inactive vehicle return `400` `VEHICLE_INACTIVE` — `Neaktivno vozilo se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.` and change nothing; it is checked after `404` and `409` and, for assignment, before the driver checks.
- A plate held by an inactive vehicle stays taken for create and edit.

**Frontend.**
- For an `Administrator`, the row's status-action slot shows `Deaktiviraj` on an active vehicle; it is hidden for an `Operator` and a `Viewer`. It opens a dialog with the required reason field.
- After success the row updates in place: the `Neaktivan` label with the tooltip `Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato 15.11.2026.`; `Izmeni`, `Promeni status`, and `Dodeli vozača` are disabled, not hidden, with the tooltip `Neaktivno vozilo se ne može menjati.`, following the rule for buttons blocked by a rule; `Deaktiviraj` is no longer shown.
- When a driver was removed, the driver list is marked stale. The shared handling applies, with the remembered-outcome hint on `VEHICLE_ALREADY_INACTIVE`.

## Acceptance criteria

- An `Administrator` gets `200`; an `Operator` and a `Viewer` get an empty `403`; anonymous `401`.
- A blank or too-long reason is a field error; an unknown vehicle `404`; an inactive vehicle `VEHICLE_ALREADY_INACTIVE` — `Vozilo je već neaktivno.`
- The reply contains the stored reason, time, and full name of the administrator; the version rises by 1; the driver is removed; the status is unchanged.
- The audit entry contains `CurrentDriver: { Old: driver, New: null }` only when a driver was removed.
- Of two concurrent deactivations, one succeeds and the other gets `VEHICLE_ALREADY_INACTIVE`.
- An edit, status, or assign dialog opened before the deactivation gets `409` on save; with the current version it gets `VEHICLE_INACTIVE`.
- Creating a vehicle or editing another vehicle with the plate of an inactive vehicle returns `VEHICLE_PLATE_TAKEN`.
- The deactivated row shows the label, the tooltip, and the three disabled buttons with their tooltip; `Deaktiviraj` is hidden for an `Operator`.
- The removed driver no longer shows a vehicle in the driver list once read again.

## Affected boundaries

- API (deactivate endpoint, generated types)
- Application services (deactivation, inactive-state rule on three actions, audit)
- Persistence (vehicle, audit entry)
- Frontend (status-action slot, reason dialog, inactive row state)

This is not an implementation checklist.

## Blocked by

- Slice 06 — Edit a vehicle
- Slice 07 — Change a vehicle's operational status
- Slice 08 — Assign or remove a vehicle's driver

## Out of scope

- Finding inactive vehicles after the list is read again (the lifecycle filter, Slice 11)
- Reactivation (Slice 12)
- Deactivating the removed driver (never automatic)

## Verification

- Integration tests for authorization, reason rules, each rejection, the stored data and audit entry with and without a driver, the race, `VEHICLE_INACTIVE` on the three actions with its check order, the `409` of earlier-opened dialogs, and the plate of an inactive vehicle.
- Frontend tests for the slot by role, the reason dialog, the tooltip text, and the disabled buttons.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes": administrator only, required reason, stored deactivation data, no version, read-only inactive record, automatic driver removal
- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (status-action slot, hidden for Operator)
- `docs/DESIGN.md` — "Vehicle and driver error codes"; "Vehicle and driver audit entries" (`VehicleDeactivated`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (button explanation, cross-list staleness)
- `CONTEXT.md` — **Deactivation**
