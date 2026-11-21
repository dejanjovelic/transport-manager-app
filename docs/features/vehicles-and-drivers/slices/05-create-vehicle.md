# Slice 05 — Create a vehicle

## Goal

An operator or administrator can add a vehicle through `Novo vozilo`; its plate is normalized and can never duplicate another vehicle's plate.

## What to build

**API.** `POST /api/vehicles` with `plate`, `make`, `model`, `startingMileage`, `registrationExpiresOn`, `nextInspectionOn`, and `consumptionNorm`, protected by `OperatorOrAdministrator` and the anti-forgery header. This slice has no `driverId`.

- Plate: trimmed, repeated spaces collapsed, uppercased with `sr-Latn-RS` casing (`ča 123-ab` becomes `ČA 123-AB`), then validated (only `A`–`Z`, `Č`, `Ć`, `Đ`, `Š`, `Ž`, digits, spaces, hyphens; at least one letter or digit; 2–15 characters). The normalized value is stored and returned.
- Uniqueness compares the normalized value with all spaces and hyphens removed (`BG253KL`, `bg 253-kl`, and `BG 253-KL` are the same plate), also for Serbian letters. It is enforced by a database unique constraint so a race between two saves is caught; both the check and a constraint violation return `400` `VEHICLE_PLATE_TAKEN` naming the existing vehicle's normalized plate, never `500`.
- Other fields follow the agreed limits and messages: make and model required, whitespace normalized, at most 50; starting mileage `0`–`9.999.999`; consumption norm optional, `> 0`, `≤ 100`, at most one decimal; dates optional, any valid date.
- The vehicle starts as `Aktivno`, status `AVAILABLE`, no driver, version `1`. One `VehicleCreated` audit entry lists every agreed field as `{ Old: null, New }`, with `CurrentDriver` `null`, dates as `yyyy-MM-dd`, the norm as a number, and `EntityKey` the normalized plate.
- `201` with the vehicle and `Location` to `GET /api/vehicles/{id}`, which this slice adds (`404` `VEHICLE_NOT_FOUND`).
- The write runs inside the busy retry policy.

**Frontend.** `Novo vozilo` in the `/vozila` page head, hidden for a `Viewer`, opens the create form as the side panel (title `Novo vozilo`). The panel repeats the limits and accepts a decimal comma for the norm (`32,5`). `VEHICLE_PLATE_TAKEN` is shown beside the plate field. The shared write-failure handling from Slice 02 applies with the vehicle wording, including the remembered-outcome hint on `VEHICLE_PLATE_TAKEN`. After success the panel closes, the pop-up `Vozilo {plate} je dodato.` appears with the normalized plate from the reply (for example `Vozilo BG 253-KL je dodato.`), and the list is read again.

## Acceptance criteria

- An `Operator` and an `Administrator` get `201` with the normalized plate, status `AVAILABLE`, `isActive` true, `version` 1, and `estimatedMileage` equal to the starting mileage. A `Viewer` and a restricted session get `403`; anonymous `401`.
- `bg 253-kl` is stored as `BG 253-KL`; `ča 123-ab` as `ČA 123-AB`; `W-12345A` is accepted.
- A plate of one character, more than 15 characters, only spaces and hyphens, or with other characters is rejected with the agreed plate message.
- After `BG 253-KL` exists, `bg253kl` and `BG 253 KL` return `400` `VEHICLE_PLATE_TAKEN` — `Vozilo sa registarskom oznakom BG 253-KL već postoji.`; the comparison also holds for `Č`/`č` and other Serbian letters.
- Of two concurrent creates with the same plate, one returns `201` and the other `VEHICLE_PLATE_TAKEN`, not `500`.
- Starting mileage `0` and `9.999.999` are accepted, `-5` and `12.345.678` rejected; norm `32.5` accepted, `0`, `32.55`, and `150` rejected; a past date is accepted.
- Exactly one `VehicleCreated` entry with the agreed content is written; an audit failure saves nothing.
- `GET /api/vehicles/{id}` returns `404` `VEHICLE_NOT_FOUND` — `Vozilo nije pronađeno.` for an unknown id.
- `Novo vozilo` is hidden for a `Viewer` and opens the side panel for an `Operator` and an `Administrator`.
- After success the pop-up `Vozilo {plate} je dodato.` appears once with the normalized plate; a failed save shows no pop-up.

## Affected boundaries

- Persistence (plate uniqueness constraint, audit entry)
- API (create and single-vehicle endpoints, generated frontend types)
- Application services (normalization, validation, creation, audit)
- Frontend (create side panel, pop-up)

This is not an implementation checklist.

## Blocked by

- Slice 02 — Create a driver (the `OperatorOrAdministrator` policy and the shared write-failure handling)
- Slice 04 — View the vehicle list
- UI restyle Slice 07 — Open the user create and edit forms as a side panel
- UI restyle Slice 08 — Confirm successful user-list writes with a pop-up

## Out of scope

- Choosing a driver on creation (Slice 09)
- A plate held by an inactive vehicle (verified in Slice 10, once inactive vehicles exist)
- Editing (Slice 06) and status change (Slice 07)

## Verification

- Integration tests for authorization, normalization, each field rule with its message, the uniqueness variants including Serbian letters, the concurrent-create race, the audit entry and its rollback, and `404`.
- Frontend tests for the button visibility, the side panel, the decimal comma, `VEHICLE_PLATE_TAKEN` at the plate field, and the pop-up text.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": plate uniqueness, normalization, and format; starting mileage; consumption norm; new vehicle defaults
- `docs/DESIGN.md` — "Vehicle and driver field limits" and "Vehicle and driver field error messages"
- `docs/DESIGN.md` — "Vehicle and driver error codes" (`VEHICLE_PLATE_TAKEN`, `VEHICLE_NOT_FOUND`)
- `docs/DESIGN.md` — "Vehicle and driver audit entries" (`VehicleCreated`, value forms)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions"
- `docs/DESIGN.md` — "Application look and navigation": "Side panel for create and edit forms", "Success pop-ups"
