# Slice 02 — Create a driver

## Goal

An operator or administrator can add a new driver through `Novi vozač`; a viewer cannot.

## What to build

**Authorization.** Add the `OperatorOrAdministrator` policy in `Startup/AuthenticationPolicies.cs`: an authenticated user, `RequiresPasswordChange` equal to `False`, and exactly one role claim whose value is `Operator` or `Administrator`, reading only the current principal's claims like the `Administrator` policy. A failing role or a restricted session gets the existing empty `403`; an unauthenticated call gets the existing empty `401`. Later vehicle and driver write slices reuse this policy.

**API.**
- `POST /api/drivers` with `firstName`, `lastName`, `phoneNumber`, `note`, protected by `OperatorOrAdministrator` and the `X-CSRF-TOKEN` anti-forgery header.
- Field limits and normalization as agreed: names required, whitespace normalized, at most 100 characters; phone optional, whitespace normalized, at most 32 characters, blank stored as null; note optional, trimmed, at most 1000 characters, line breaks kept, blank stored as null. Each field error uses its agreed Serbian message and arrives all at once as `ValidationProblemDetails`.
- The driver is created as `Aktivan` with version `1`. In the same transaction, one `DriverCreated` audit entry is written with `FirstName`, `LastName`, `PhoneNumber`, `Note`, and `IsActive` as `{ Old: null, New }`, actor type `SignedInUser`, `EntityType` `Driver`, and `EntityKey` `Prezime Ime`. A failed audit write rolls the creation back.
- Success returns `201` with the driver and a `Location` header pointing to `GET /api/drivers/{id}`, which this slice also adds (normal-session policy; `404` `DRIVER_NOT_FOUND` for an unknown id).
- The write runs inside the SQLite busy retry policy; exhausted retries return `503` `DATABASE_BUSY`.

**Frontend.**
- `Novi vozač` in the `/vozaci` page head, hidden for a `Viewer`, opens the create form as the side panel (title `Novi vozač`, ✕ `Zatvori`, `Otkaži` and the save button at the bottom). The panel follows the dialog rules and repeats the field limits.
- Field errors are shown beside their fields.
- Shared write-failure handling for vehicle and driver dialogs and panels: `DATABASE_BUSY` keeps the input and allows saving again; a connectivity failure shows the agreed unknown-outcome text for drivers and marks the driver queries stale; the remembered-outcome hint applies to the agreed codes. Later vehicle and driver slices reuse this handling with the vehicle wording.
- After success the panel closes, the pop-up `Vozač {Prezime Ime} je dodat.` appears (for example `Vozač Petrović Marko je dodat.`), and the driver list is read again, so the new driver appears in its sorted position.

## Acceptance criteria

- An `Operator` and an `Administrator` get `201` with the new driver (`isActive` true, `version` 1, `deactivation` null) and the `Location` header; `GET` on that location returns the driver.
- A `Viewer` and a restricted session get an empty `403`; an anonymous request gets an empty `401`; a missing anti-forgery token gets `400` and creates nothing.
- Blank or too-long names, a too-long phone, and a too-long note are rejected together with their agreed messages under camelCase keys, and nothing is saved.
- Leading, trailing, and repeated spaces in names and phone are normalized; a blank phone or note is stored as null; a note keeps its line breaks.
- Exactly one `DriverCreated` audit entry with the agreed fields is written per creation; when the audit write fails, no driver is saved.
- `GET /api/drivers/{id}` returns `404` `DRIVER_NOT_FOUND` — `Vozač nije pronađen.` for an unknown id.
- Exhausted busy retries return `503` `DATABASE_BUSY` and save nothing.
- `Novi vozač` is hidden for a `Viewer` and visible for an `Operator` and an `Administrator`; it opens the side panel.
- After success the pop-up `Vozač {Prezime Ime} je dodat.` appears once; a failed save shows no pop-up.
- After a connectivity failure the panel stays open with the input and shows `Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.`

## Affected boundaries

- Authentication and authorization (new `OperatorOrAdministrator` policy)
- API (create and single-driver endpoints, generated frontend types)
- Application services (validation, creation, audit)
- Persistence (driver, audit entry)
- Frontend (create side panel, pop-up, shared vehicle/driver write-failure handling)

This is not an implementation checklist.

## Blocked by

- Slice 01 — View the driver list
- UI restyle Slice 07 — Open the user create and edit forms as a side panel (the side-panel variant)
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up (the shared pop-ups)
- UI restyle Slice 10 — Show the driver list in the new look

## Out of scope

- Editing a driver (Slice 03)
- Assigning a driver to a vehicle (Slices 08 and 09)
- Deactivation and reactivation (Slices 13 and 15)
- Any duplicate-name check; names are not unique

## Verification

- Integration tests for each authorization case, each field rule with its message and key, normalization, the audit entry content, the audit-failure rollback, `404` on an unknown id, and `503` on exhausted busy retries.
- Frontend tests for the role-based visibility of `Novi vozač`, the side panel, field errors, `DATABASE_BUSY`, the unknown-outcome text, and the pop-up text.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (`OperatorOrAdministrator` policy and its tests)
- `docs/DESIGN.md` — "Vehicle and driver field limits" and "Vehicle and driver field error messages"
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`DriverCreated`, `EntityKey`)
- `docs/DESIGN.md` — "Vehicle and driver API" (`POST /api/drivers`, `GET /api/drivers/{id}`); "Vehicle and driver error codes"
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (dialogs, unknown outcome)
- `docs/DESIGN.md` — "Application look and navigation": "Side panel for create and edit forms", "Success pop-ups"
- `docs/DESIGN.md` — "Database" (busy retry and `503`)
