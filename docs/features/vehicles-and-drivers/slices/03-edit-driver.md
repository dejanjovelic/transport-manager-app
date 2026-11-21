# Slice 03 — Edit a driver

## Goal

An operator or administrator can correct a driver's name, phone, and note through `Izmeni podatke`, without silently overwriting a change someone else saved in the meantime.

## What to build

**API.** `PUT /api/drivers/{id}` with `firstName`, `lastName`, `phoneNumber`, `note`, and `version`, protected by `OperatorOrAdministrator` and the anti-forgery header. The field rules and messages are those of Slice 02; a missing `version` is a field error (`Verzija vozača je obavezna.`).

Checks run in the agreed order: request format, driver exists (`404` `DRIVER_NOT_FOUND`), version current (`409` `DRIVER_VERSION_CONFLICT`, comparing the sent version, never the freshly loaded one). On success the changed fields are saved, the version rises by 1, and one `DriverUpdated` audit entry lists only the changed fields as `{ Old, New }`, with `EntityKey` holding the name after the change. An unchanged save returns `200` with the unchanged driver, without raising the version or writing an audit entry; a stale unchanged save still gets `409`. The reply is `200` with the full driver and its new version. The write runs inside the busy retry policy.

**Frontend.**
- `Izmeni podatke` on the driver row, and in the bottom area of the driver card on a narrow screen, opens the edit form as the side panel prefilled from the row, including its version. The panel's title names the driver.
- Driver rows have no `Još` menu: their actions are `Izmeni podatke` and, from Slice 13, the administrator's status action.
- The row-actions column is hidden for a `Viewer`, so the list has no empty column; a `Viewer`'s cards have no actions.
- After success the panel closes, the row is updated in place from the reply and stays in the current view until the list is read again, and the pop-up `Podaci vozača {Prezime Ime} su sačuvani.` appears, also after a save that changed nothing.
- After `409` the panel shows the conflict message, reloads the driver through `GET /api/drivers/{id}`, and replaces the typed values and version with the reloaded ones.
- The shared write-failure handling from Slice 02 applies, including the remembered-outcome hint on `DRIVER_VERSION_CONFLICT`.

## Acceptance criteria

- An `Operator` and an `Administrator` can change each field; the reply carries the new values and `version` raised by 1.
- A `Viewer` and a restricted session get an empty `403`; anonymous gets `401`.
- An unknown id returns `404` `DRIVER_NOT_FOUND`. A stale version returns `409` `DRIVER_VERSION_CONFLICT` — `Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.` and changes nothing.
- Field rules and messages match Slice 02; a missing version is a field error, not `409`.
- The audit entry lists only changed fields; after a name change `EntityKey` is the new `Prezime Ime` and the old name stays in `Changes`.
- An unchanged save with a current version returns `200`, keeps the version, and writes no audit entry; with a stale version it returns `409`.
- The row-actions column is hidden for a `Viewer`; `Izmeni podatke` is visible for an `Operator` and an `Administrator`, with no `Još` button.
- On a narrow screen, `Izmeni podatke` on a card opens the prefilled panel.
- After a successful save, including an unchanged one, the pop-up `Podaci vozača {Prezime Ime} su sačuvani.` appears with the name from the reply.
- After a `409` the panel shows the reloaded values and the conflict message.

## Affected boundaries

- API (edit endpoint, generated frontend types)
- Application services (version check, change detection, audit)
- Persistence (driver, audit entry)
- Frontend (edit side panel, row actions and card actions, pop-up)

This is not an implementation checklist.

## Blocked by

- Slice 02 — Create a driver
- UI restyle Slice 07 — Open the user create and edit forms as a side panel
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up
- UI restyle Slice 10 — Show the driver list in the new look (driver cards)

## Out of scope

- Refusing to edit an inactive driver and the blocked `Izmeni podatke` on an inactive row (Slice 13)
- Marking the vehicle list stale after a name change (Slice 08, once the vehicle list shows drivers)

## Verification

- Integration tests for each authorization case, `404`, `409` (including a stale unchanged save), field rules, the change-only audit entry, `EntityKey` after a rename, and the unchanged-save no-op.
- Frontend tests for the hidden actions column for a `Viewer`, the prefilled panel, the in-place row update, the `409` reload, the pop-up (including after an unchanged save), and the narrow-screen card action.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicle and driver API" (`PUT /api/drivers/{id}`); "Version storage for vehicles and drivers"
- `docs/DESIGN.md` — "Vehicle and driver error codes" (check order, `DRIVER_VERSION_CONFLICT`)
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`DriverUpdated`, `EntityKey`)
- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (hidden actions column for a Viewer)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (version conflict in a dialog, unchanged save, list behavior)
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists" (edit label, driver rows), "Side panel for create and edit forms", "Narrow-screen list layout", "Success pop-ups" (accuracy rule)
