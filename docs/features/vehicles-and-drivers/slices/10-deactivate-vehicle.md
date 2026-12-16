# Slice 10 — Deactivate a vehicle

## Goal

An administrator can deactivate a vehicle with a required reason, for example when it is sold. The vehicle loses its driver, stays visible as a read-only record, and shows who deactivated it, when, and why.

## What to build

**API.** `POST /api/vehicles/{id}/deactivate` with `reason`, protected by the `Administrator` policy and the anti-forgery header. The reason is required, whitespace normalized, at most 500 characters (`Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.`). The action uses no version. Inside one transaction on freshly read data: vehicle exists (`404`), not already inactive (`400` `VEHICLE_ALREADY_INACTIVE`). On success: `IsActive` false; the reason, time, acting administrator's identifier and full name `Ime Prezime` are stored; the current driver, if any, is removed; the operational status is unchanged; the version rises by 1; one `VehicleDeactivated` entry records `IsActive`, `DeactivationReason`, and `CurrentDriver` only when a driver was removed. The reply is `200` with the vehicle, whose `deactivation` is `{ reason, deactivatedAt, deactivatedByName }`. The write runs inside the busy retry policy.

**Read-only inactive vehicle.**
- Edit, status change, and driver assignment or removal on an inactive vehicle return `400` `VEHICLE_INACTIVE` — `Neaktivno vozilo se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.` and change nothing; it is checked after `404` and `409` and, for assignment, before the driver checks.
- A plate held by an inactive vehicle stays taken for create and edit.

**Frontend.**
- For an `Administrator`, the `Još` menu on the row and on the card gains the status action `Deaktiviraj` on an active vehicle, as its last item after `Promeni status` and `Dodeli vozača`, so the row still shows only `Izmeni` and `Još ▾` (`docs/DESIGN.md`, "Row actions in lists", decided by the user on 2026-12-15); the item is hidden for an `Operator` and a `Viewer`. It opens a centred dialog with the required reason field.
- The vehicle card's top area gains the `Aktivno`/`Neaktivno` pill.
- After success the row and card update in place:
  - the `Neaktivno` label, whose deactivation tooltip `Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato 15.11.2026.` opens on hover, keyboard focus, and a tap, with the shared reason bubble's rules;
  - `Izmeni` stays on the row, blocked, with `Neaktivno vozilo se ne može menjati.` in its tap-opened reason bubble;
  - `Promeni status` and `Dodeli vozača` stay in the `Još` menu, greyed out, with `Neaktivno vozilo se ne može menjati.` as visible second-line text;
  - `Deaktiviraj` is no longer shown;
  - the pop-up `Vozilo {plate} je deaktivirano.` appears.
- When a driver was removed, the driver list is marked stale. The shared handling applies, with the remembered-outcome hint on `VEHICLE_ALREADY_INACTIVE`.

## Acceptance criteria

- An `Administrator` gets `200`; an `Operator` and a `Viewer` get an empty `403`; anonymous `401`.
- A blank or too-long reason is a field error; an unknown vehicle `404`; an inactive vehicle `VEHICLE_ALREADY_INACTIVE` — `Vozilo je već neaktivno.`
- The reply contains the stored reason, time, and full name of the administrator; the version rises by 1; the driver is removed; the status is unchanged.
- The audit entry contains `CurrentDriver: { Old: driver, New: null }` only when a driver was removed.
- Of two concurrent deactivations, one succeeds and the other gets `VEHICLE_ALREADY_INACTIVE`.
- An edit form, status dialog, or assign dialog opened before the deactivation gets `409` on save; with the current version it gets `VEHICLE_INACTIVE`.
- Creating a vehicle or editing another vehicle with the plate of an inactive vehicle returns `VEHICLE_PLATE_TAKEN`.
- The deactivated row and card show `Neaktivno` with its tooltip, which a tap opens; `Izmeni` is blocked with its reason in the bubble; the two `Još` items are greyed out with the visible reason; `Deaktiviraj` is hidden for an `Operator`.
- Active vehicle cards show the `Aktivno` pill.
- After success the pop-up `Vozilo {plate} je deaktivirano.` appears once.
- The removed driver no longer shows a vehicle in the driver list once read again.

## Affected boundaries

- API (deactivate endpoint, generated types)
- Application services (deactivation, inactive-state rule on three actions, audit)
- Persistence (vehicle, audit entry)
- Frontend (status action in the `Još` menu on row and card, reason dialog, inactive row and card state, state pill on the card, pop-up)

This is not an implementation checklist.

## Blocked by

- Slice 06 — Edit a vehicle
- Slice 07 — Change a vehicle's operational status
- Slice 08 — Assign or remove a vehicle's driver
- UI restyle Slice 05 — Open a blocked button's reason on a tap (also used for the `Neaktivno` label)
- UI restyle Slice 06 — Move the less frequent user actions into the `Još` menu (blocked menu items)
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up

## Out of scope

- Finding inactive vehicles after the list is read again (the lifecycle filter, Slice 11)
- Reactivation (Slice 12)
- Deactivating the removed driver (never automatic)

## Verification

- Integration tests for authorization, reason rules, each rejection, the stored data and audit entry with and without a driver, the race, `VEHICLE_INACTIVE` on the three actions with its check order, the `409` of earlier-opened dialogs, and the plate of an inactive vehicle.
- Frontend tests for the status action in the `Još` menu by role on a row and a card, the reason dialog, the tooltip text and its tap opening, the blocked `Izmeni`, the greyed `Još` items with their visible reason, the state pill on the card, and the pop-up.
- A check that the deactivated row and card grey out every value, including the plate, the make, the numbers, and the dates, which Slice 04 shows in their own text colours (noted in the Slice 04 implementation and review).
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes": administrator only, required reason, stored deactivation data, no version, read-only inactive record, automatic driver removal, `Aktivno`/`Neaktivno` wording
- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (status-action slot, hidden for Operator); "Application look and navigation": "Row actions in lists" (the status action is the last item of the `Još` menu)
- `docs/DESIGN.md` — "Vehicle and driver error codes"; "Vehicle and driver audit entries" (`VehicleDeactivated`)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (button explanation, cross-list staleness)
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists" (vehicle rows, blocked items, tap-opened bubbles, inactive-label tooltip), "Centred dialogs", "Success pop-ups"
- `CONTEXT.md` — **Deactivation**
