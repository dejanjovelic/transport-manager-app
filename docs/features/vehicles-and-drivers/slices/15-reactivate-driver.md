# Slice 15 — Reactivate a driver

## Goal

An administrator can bring a deactivated driver back. The driver becomes `Aktivan`, without a vehicle, and can be edited and assigned again.

## What to build

**API.** `POST /api/drivers/{id}/reactivate`, no body, protected by the `Administrator` policy and the anti-forgery header. No version is used. Inside one transaction on freshly read data: driver exists (`404`), not already active (`400` `DRIVER_ALREADY_ACTIVE` — `Vozač je već aktivan.`). On success: `IsActive` true; the stored reason, time, and administrator are cleared; the driver stays without a vehicle; the version rises by 1; one `DriverReactivated` entry records `IsActive: { Old: false, New: true }` and `DeactivationReason: { Old: reason, New: null }`. The reply is `200` with the driver (`deactivation` null). The write runs inside the busy retry policy.

**Frontend.** For an `Administrator`, the status-action slot of an inactive driver shows `Ponovo aktiviraj` instead of `Deaktiviraj`; hidden for an `Operator` and a `Viewer`. It opens a confirmation dialog and sends the request only on confirmation. After success the row updates in place: `Aktivan`, no vehicle, `Izmeni` enabled again. The shared handling applies, with the remembered-outcome hint on `DRIVER_ALREADY_ACTIVE`. The confirmation wording is proposed in the implementation preview.

## Acceptance criteria

- An `Administrator` gets `200`; an `Operator` and a `Viewer` get an empty `403`; anonymous `401`.
- An unknown driver returns `404`; an active driver returns `DRIVER_ALREADY_ACTIVE` and changes nothing.
- After reactivation the driver is `Aktivan` with `deactivation` null, no vehicle, and the version raised by 1; earlier deactivation entries are unchanged.
- Of two concurrent reactivations, one succeeds and the other gets `DRIVER_ALREADY_ACTIVE`.
- The driver appears again in `GET /api/drivers/assignable` and can be assigned to a vehicle; editing succeeds with the new version; an edit dialog opened before the reactivation gets `409`.
- `Ponovo aktiviraj` appears only on an inactive row for an `Administrator`, asks for confirmation, and after success `Izmeni` is enabled.

## Affected boundaries

- API (reactivate endpoint, generated types)
- Application services (reactivation, audit)
- Persistence (driver, audit entry)
- Frontend (status-action slot, confirmation dialog)

This is not an implementation checklist.

## Blocked by

- Slice 14 — Filter, search, and sort the driver list (the `Neaktivni` filter to find the driver)

## Out of scope

- Restoring the previous vehicle assignment (never automatic)

## Verification

- Integration tests for authorization, each rejection, the resulting state, the audit entry, the race, and the driver being assignable and editable again.
- Frontend tests for the slot by role and state, the confirmation dialog, and the enabled `Izmeni`.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes": administrator only, reactivation clears the stored data, no version
- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (status-action slot)
- `docs/DESIGN.md` — "Vehicle and driver error codes"; "Vehicle and driver audit entries" (`DriverReactivated`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (reactivation confirmation)
