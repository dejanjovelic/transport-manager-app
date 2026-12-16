# Slice 12 — Reactivate a vehicle

## Goal

An administrator can bring a deactivated vehicle back into use. It returns as `Slobodno`, without a driver, and can be changed again.

## What to build

**API.** `POST /api/vehicles/{id}/reactivate`, no body, protected by the `Administrator` policy and the anti-forgery header. No version is used. Inside one transaction on freshly read data: vehicle exists (`404`), not already active (`400` `VEHICLE_ALREADY_ACTIVE` — `Vozilo je već aktivno.`). On success: `IsActive` true; the stored reason, time, and administrator are cleared; the operational status becomes `AVAILABLE`; the vehicle stays without a driver; the version rises by 1; one `VehicleReactivated` entry records `IsActive: { Old: false, New: true }`, `DeactivationReason: { Old: reason, New: null }`, and `Status: { Old, New: "AVAILABLE" }` only when the status changed. The reply is `200` with the vehicle (`deactivation` null). The write runs inside the busy retry policy.

**Frontend.** For an `Administrator`, the last item of the `Još` menu of an inactive vehicle, on the row and on the card, is the status action `Ponovo aktiviraj` instead of `Deaktiviraj` (`docs/DESIGN.md`, "Row actions in lists", decided by the user on 2026-12-15); it is hidden for an `Operator` and a `Viewer`. It opens a centred confirmation dialog, for example `Vozilo BG 253-KL biće ponovo aktivirano sa statusom Slobodno, bez vozača.`, and sends the request only on confirmation. After success the row and card update in place: `Aktivno`, `Slobodno`, no driver, `Izmeni` enabled again, and `Promeni status` and `Dodeli vozača` enabled again in the `Još` menu; the pop-up `Vozilo {plate} je ponovo aktivirano.` appears. The shared handling applies, with the remembered-outcome hint on `VEHICLE_ALREADY_ACTIVE`.

## Acceptance criteria

- An `Administrator` gets `200`; an `Operator` and a `Viewer` get an empty `403`; anonymous `401`.
- An unknown vehicle returns `404`; an active vehicle returns `VEHICLE_ALREADY_ACTIVE` and changes nothing.
- After reactivation the vehicle is `Aktivno`, `AVAILABLE`, without a driver, with `deactivation` null and the version raised by 1; the previous status and driver are not restored.
- The audit entry includes `Status` only when the status was not already `AVAILABLE`; earlier deactivation entries are unchanged.
- Of two concurrent reactivations, one succeeds and the other gets `VEHICLE_ALREADY_ACTIVE`.
- Edit, status change, and driver assignment succeed again on the reactivated vehicle (with its new version); a dialog opened before the reactivation gets `409`.
- `Ponovo aktiviraj` appears in the `Još` menu only on an inactive row or card for an `Administrator`, asks for confirmation, and after success the row and card show the enabled actions and the `Aktivno` state.
- After success the pop-up `Vozilo {plate} je ponovo aktivirano.` appears once.

## Affected boundaries

- API (reactivate endpoint, generated types)
- Application services (reactivation, audit)
- Persistence (vehicle, audit entry)
- Frontend (status action in the `Još` menu on row and card, confirmation dialog, pop-up)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Filter, search, and sort the vehicle list (the `Neaktivna` filter to find the vehicle)
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up

## Out of scope

- Restoring the previous status or driver (never automatic)

## Verification

- Integration tests for authorization, each rejection, the resulting state, the audit entry with and without a status change, the race, and the actions working again.
- Frontend tests for the status action in the `Još` menu by role and state on a row and a card, the confirmation dialog, the enabled actions after success, and the pop-up.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes": administrator only; reactivated vehicle is `AVAILABLE` without a driver; reactivation clears the stored data; no version; `Aktivno`/`Neaktivno` wording
- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (status-action slot); "Application look and navigation": "Row actions in lists" (the status action is the last item of the `Još` menu)
- `docs/DESIGN.md` — "Vehicle and driver error codes"; "Vehicle and driver audit entries" (`VehicleReactivated`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (reactivation confirmation)
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists", "Centred dialogs", "Success pop-ups"
