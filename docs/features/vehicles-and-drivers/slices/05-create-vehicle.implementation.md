# Slice 05 — Create a vehicle: implementation record

## Pass 1 - 2026-12-14 - initial

### Implemented

Slice 05 — Create a vehicle.

- **API.** `POST /api/vehicles` creates a vehicle for an Operator or an Administrator.
  - It requires the `OperatorOrAdministrator` policy and the anti-forgery header.
  - The new vehicle is active, has the status `AVAILABLE`, no driver, and version 1.
  - The reply is `201` with the vehicle and a `Location` header pointing to the new `GET /api/vehicles/{id}`. That endpoint is open to every role with a normal session and returns `404` `VEHICLE_NOT_FOUND` for an unknown id.
- **Plate.**
  - Normalization: trimmed, inner whitespace collapsed to one space, uppercased with `sr-Latn-RS` casing (`ča 123-ab` → `ČA 123-AB`).
  - Validation: on the normalized value, 2–15 characters, only `A`–`Z`, `Č`, `Ć`, `Đ`, `Š`, `Ž`, the digits 0–9, spaces and hyphens, with at least one letter or digit.
  - Duplicates: a plate that matches an existing plate once spaces and hyphens are removed is refused with `400` `VEHICLE_PLATE_TAKEN`. The message names the existing vehicle's stored plate.
    - The service checks this before the transaction.
    - The database enforces it with a unique index on a computed key column. A race past the check is caught at the index and reported with the same code and message.
- **Other fields:**
  - make and model: required, whitespace normalized, at most 50 characters;
  - starting mileage: 0–9.999.999;
  - consumption norm: optional, above 0, at most 100, at most one decimal; stored, returned and audited as `32.5` even when sent as `32.50`;
  - dates: optional, any valid date.
- **Audit.** One `VehicleCreated` entry, written in the same transaction as the vehicle and inside the SQLite busy-retry policy:
  - every agreed field as `{ Old: null, New }`;
  - dates as `yyyy-MM-dd`, the norm as a number;
  - `Status` is `AVAILABLE`, `CurrentDriver` is `null`, `IsActive` is `true`;
  - `EntityKey` is the normalized plate.
- **Frontend:**
  - `Novo vozilo` in the `/vozila` page header, hidden for a Viewer. It opens the side panel `Novo vozilo` with seven fields.
  - The panel repeats the server's limits. It accepts a decimal comma for the norm, and dots only as thousands separators in the starting mileage.
  - `VEHICLE_PLATE_TAKEN` appears under the plate field.
  - The shared vehicle and driver write-failure handling applies with the vehicle wording, including the remembered-outcome hint.
  - After success the panel closes, the pop-up `Vozilo {plate} je dodato.` shows the plate from the reply, and the list is read again.

### Decisions

1. **How the database stores the plate-uniqueness rule.** The design required a database unique constraint but did not say on what.
   - Options offered:
     - (A) a database-computed column `RegistrationPlateKey` with a unique index;
     - (B) a unique index on an expression, written as raw SQL in the migration;
     - (C) an ordinary column written by the application.
   - Recommended: (A). The application can never forget to fill it, and Entity Framework Core knows the column and index, so later table rebuilds keep them. (B) could be dropped silently by a later rebuild; (C) could fall out of step with the plate.
   - The user chose (A).
     - Condition: before creating the index, check the existing data for plates that would collide under the key, and stop and show them instead of changing data.
     - Check result: no collision. In the morning the development database had 6 vehicles with 6 distinct keys. Before the migration was generated, Dejan had replaced it with an older copy that has no vehicle table, so it cannot collide (see Remaining issues).
   - Recorded in `docs/DESIGN.md`, "Vehicles, drivers, and mileage", as a sub-bullet "Storage of the uniqueness rule" under the plate-uniqueness comparison.
2. **Clarifications given with the preview approval:**
   - Starting mileage accepts dots only between groups of exactly three digits (`125.000`, `1.250`, `9.999.999`); `12.5` and `1.25` get the starting-mileage message. Both are covered by boundary tests.
   - On a race, `VEHICLE_PLATE_TAKEN` names the existing plate exactly as the normal check does, confirmed in the race test.

Behaviour choices approved in the preview (no design record needed):
- the plate is not uppercased while typing;
- starting mileage is a text field with a number keypad, with dot grouping;
- the norm is a text field with a decimal keypad, accepting a comma or a point;
- the dates use the browser's date picker;
- field order and labels: `Registarska oznaka`, `Marka`, `Model`, `Početna kilometraža (km)`, `Normativ potrošnje (l/100 km)`, `Registracija ističe`, `Tehnički pregled`;
- errors appear on Sačuvaj and update as the field changes;
- `VEHICLE_PLATE_TAKEN` appears under the plate field;
- a plus icon on the button.

### Changed files

Backend:

- `TransportManager-be/TransportManager.Api/Domain/Vehicle.cs`: `RegistrationPlateKey` with a private setter; only the database fills it.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: `AuditOperations.VehicleCreated` and `AuditEntityTypes.Vehicle`.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs`: `FindAsync` (with the status, for the single read), `FindByPlateKeyAsync` (duplicate check and naming the race winner), `Add`.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleStatusRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleStatusRepository.cs`: `FindByCodeAsync`, tracked, so that the new vehicle can reference `AVAILABLE` without inserting the status again.
- `TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs`: the computed column `replace(replace("RegistrationPlate", ' ', ''), '-', '')` (virtual) and its unique index.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261214164055_AddVehiclePlateKey.cs`, `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261214164055_AddVehiclePlateKey.Designer.cs` (generated) and `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs` (generated): add the column and the index.
- `TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs` (new): vehicle field messages and limits; `VehiclePlate` (normalization, validity, comparison key); the `VehiclePlate` and `ConsumptionNorm` validation attributes.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/CreateVehicleRequestDto.cs` (new): the request body with its validation attributes.
- `TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs` and `TransportManager-be/TransportManager.Api/Services/VehicleService.cs`: `GetVehicleAsync` and `CreateVehicleAsync`.
  - The create checks the plate before the transaction.
  - In one transaction it inserts the vehicle, then the audit entry, then commits.
  - It catches a violation of the plate-key index, rolls back, reads the winner's plate and throws `VEHICLE_PLATE_TAKEN`.
  - It logs `Vehicle {VehicleId} created by user {ActorUserId}`.
- `TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs`: `GET /api/vehicles/{id:int}` and `POST /api/vehicles`.

Frontend:

- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`): the new endpoints and `CreateVehicleRequestDto`.
- `TransportManager-fe/src/api/vehicles.ts`: `createVehicle` and the `CreateVehicleRequest` type.
- `TransportManager-fe/src/utils/vehicleForm.ts` (new): form type, messages, plate rule, starting-mileage and norm parsing, and conversion to the request.
- `TransportManager-fe/src/components/CreateVehicleDialog.tsx` (new): the side panel.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `Novo vozilo` button for an Operator and an Administrator, and the panel.
- `TransportManager-fe/src/utils/userForm.ts` and `TransportManager-fe/src/components/DriverFormFields.tsx`: `normalizeWhitespace` and `atMost` moved from the driver form fields to the shared form helpers so the vehicle panel reuses them instead of copying them. No behaviour change; the driver panel tests pass unchanged.

Design record: `docs/DESIGN.md`, decision 1 above.

Implementation record: `docs/features/vehicles-and-drivers/slices/05-create-vehicle.implementation.md` (this file).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/VehicleCreateTests.cs` (new, 75 tests):
  - Access:
    - `201` for an Operator and an Administrator, with the full response shape, a `Location` that resolves to the same body, the stored values, and the database-computed key equal to the service's key;
    - a Viewer can read by id;
    - `404` `VEHICLE_NOT_FOUND` for an unknown id, and an empty `404` for a non-numeric id;
    - `403` for a Viewer and for a restricted session, `401` anonymous, `400` without a valid anti-forgery token; nothing is written in any of these.
  - Plate:
    - normalization: `bg 253-kl`, `ča 123-ab`, `W-12345A`, whitespace, every Serbian letter;
    - format boundaries: 1/2 and 15/16 characters, a 16-character input that is 15 after collapsing, only spaces and hyphens, other characters, Cyrillic look-alikes, a non-ASCII digit, a decomposed `Č`;
    - duplicates by key in five spellings;
    - Serbian letters compared as distinct letters (`ČA` ≠ `CA`, `ŠĆ` ≠ `SC`, `ĐA` ≠ `DA`) and matching across case (`ča123ab` = `ČA 123-AB`).
  - The race, where both requests are held until both have passed the check:
    - one `201`, one `VEHICLE_PLATE_TAKEN`;
    - the message names the winner's stored plate, although the two requests spell the plate differently;
    - a later ordinary duplicate gets the identical message;
    - one audit entry, no error logged.
  - Fields:
    - all field errors at once, each under its own key with its Serbian message;
    - missing required fields;
    - boundaries for mileage (0, 9 999 999, −1, −5, 10 000 000, 12 345 678), norm (0.1, 32.5, 100, 100.0, 0, −1, 32.55, 0.05, 100.1, 150, absent) and make/model (50/51, normalized);
    - a mileage that is not a whole number;
    - whitespace normalization;
    - the norm stored as `32.5`;
    - past and absent dates.
  - Audit: the full `VehicleCreated` content, and absent optional values recorded as `null`.
  - Rollback: a trigger fails the audit insert after the vehicle row exists in the same transaction; nothing is saved.
  - Busy database: `503` `DATABASE_BUSY` once the retries are used up.
- `Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs`: the fake repository implements the three new members (they are not used there).
- `Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs`, `Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs` and `Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs`: the new migration name in the expected lists, and "up to date" now means migrated to it.
- `TransportManager-fe/src/utils/vehicleForm.test.ts` (new):
  - starting-mileage parsing: accepted `0`, `125000`, `9999999`, `125.000`, `1.250`, `9.999.999`, `1.000.000`; rejected `12.5`, `1.25`, `125.00`, `1.2345`, `12.34.567`, `0.125`, `.125`, `125.`, `125,000`, `12 500`, `-5`, `10000000`, `10.000.000`, `12.345.678`, blank, text;
  - norm parsing with a comma or a point, and its boundaries;
  - plate normalization and rule;
  - request conversion.
- `TransportManager-fe/src/components/CreateVehicleDialog.test.tsx` (new, 26 tests):
  - button visibility per role, and the panel's fields, focus and buttons;
  - Otkaži discards the input;
  - the sent body with the converted values and the anti-forgery header;
  - the pop-up shows the plate from the reply, once, and the list is read again;
  - absent values are sent as null;
  - `VEHICLE_PLATE_TAKEN` under the plate, plus the remembered-outcome hint after an unknown outcome;
  - server field errors under their fields; a date error as the general error;
  - client checks and mileage rejections without sending, and values at their limits;
  - `DATABASE_BUSY`, five unknown-outcome replies, other rejections, and no closing while saving.

### Verification performed

All on the final code, in the working tree of `C:\Projekti\TransportManager`. Frontend tests ran from the uppercase path.

- `dotnet build TransportManager.sln`: PASS (0 warnings, 0 errors).
- `dotnet test Tests/TransportManager.Api.Tests`, full suite, 10 runs on one build: PASS, 848/848 in every run, 77–94 s per run. Result files are in the session scratchpad.
- `dotnet format TransportManager.sln --verify-no-changes`: **FAIL, not caused by this slice.**
  - The only findings are two lines in `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs` (lines 16 and 17), a file this slice does not change.
  - The same check on an exported copy of `master` (7591bcc) reports the same two lines.
  - The formatter wants a Windows line break before a comment line inside a multi-line expression.
  - This slice's own code had the same pattern in `VehicleService.cs`; it was fixed by moving the comment.
- `npm run generate:api`: PASS (generated file updated).
- `npm run build` (includes `check:api`): PASS.
- `npm run lint`: PASS.
- `npm test`, full frontend suite: PASS, 791/791 in 42 files, 63 s, run after the backend runs had finished.
- Probe before the preview, on a copy of the project and of the development database in the scratchpad: the generated migration adds the computed column and unique index; keys were computed correctly including `Č`; duplicates `BG100AA` and `ČA 200 BB` were refused with "UNIQUE constraint failed: Vehicles.RegistrationPlateKey".
- Backend mutations. Each was applied to a copy, the targeted tests were run, and the file was restored and compared byte for byte with the original:
  1. Pre-check disabled: survived. The unique index refuses the same duplicates with an identical response, so the check only saves a failed insert and cannot be told apart from outside.
  2. Race catch disabled: caught by the race test (`500`).
  3. Key keeping hyphens: caught by 4 duplicate tests.
  4. ASCII-only uppercasing: caught by 2 normalization tests. Invariant uppercasing was not used as a mutation: for the allowed letters it gives the same results as `sr-Latn-RS`.
  5. The race error naming the new request's plate: caught by the race test.
  6. Any Unicode digit allowed: caught by the plate-format test (`BG ٣٥`).
  7. Norm decimals not checked: caught by the `32.55` and `0.05` boundaries.
  8. No transaction around the two saves: caught by the rollback test.
- Frontend mutations, applied and restored the same way:
  1. Any dot accepted in the starting mileage: 11 tests fail.
  2. The pop-up showing the typed plate: 2 tests fail.
  3. `VEHICLE_PLATE_TAKEN` shown as a form alert: 2 tests fail.
- Artifacts created or overwritten:
  - ignored build outputs (`bin/`, `obj/`, `openapi/`, the backend `wwwroot/`);
  - temporary test databases, deleted by the tests;
  - scratchpad copies and logs.
  - The development database was not opened for writing.

### Acceptance criteria status

1. An Operator and an Administrator get `201` with the normalized plate, `AVAILABLE`, active, version 1 and estimated mileage equal to the starting mileage; a Viewer and a restricted session get `403`, anonymous `401`: **PASS** (`VehicleCreateTests`: the role theory, the 403/401 tests).
2. `bg 253-kl` → `BG 253-KL`, `ča 123-ab` → `ČA 123-AB`, `W-12345A` accepted: **PASS** (`Plate_is_trimmed_collapsed_uppercased_with_serbian_casing_and_stored_and_returned`).
3. A plate of one character, more than 15 characters, only spaces and hyphens, or other characters gets the plate message: **PASS** (`Plate_format_is_checked_after_normalization`).
4. After `BG 253-KL`, `bg253kl` and `BG 253 KL` get `VEHICLE_PLATE_TAKEN` with the agreed message; this also holds for Serbian letters: **PASS** (`Plate_that_matches_…_is_taken`, `Plate_comparison_holds_for_serbian_letters`).
5. Of two concurrent creates, one gets `201` and the other `VEHICLE_PLATE_TAKEN`, not `500`: **PASS** (the race test, with the check passed by both requests, 10 full runs, and mutations 2 and 5 caught).
6. Mileage `0` and `9.999.999` accepted, `-5` and `12.345.678` rejected; norm `32.5` accepted, `0`, `32.55` and `150` rejected; a past date accepted: **PASS** (`Field_limits_hold_at_their_exact_boundaries`, `Past_dates_are_accepted_…`, plus the frontend parsing tests).
7. Exactly one `VehicleCreated` entry with the agreed content; an audit failure saves nothing: **PASS** (the audit content test and the rollback test, with mutation 8 caught).
8. `GET /api/vehicles/{id}` returns `404` `VEHICLE_NOT_FOUND` with `Vozilo nije pronađeno.`: **PASS** (`Unknown_identifier_returns_vehicle_not_found`).
9. `Novo vozilo` hidden for a Viewer and opens the side panel for an Operator and an Administrator: **PASS** in jsdom (`CreateVehicleDialog.test.tsx`). Real browser rendering: **NOT VERIFIED** until the manual script below is run.
10. After success the pop-up `Vozilo {plate} je dodato.` appears once with the normalized plate; a failed save shows none: **PASS** in jsdom. Real browser: **NOT VERIFIED** until the manual script below is run.

#### Manual test script (real browser)

It changes data, so it starts with a backup and ends with a restore. Run it on 14–19 December 2026 for the badge in step 9 to read `Uskoro ističe`. From 21 December it reads `Isteklo`; on 20 December it still reads `Uskoro ističe`.

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: no process listens on https://localhost:7155.
2. In PowerShell, in `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `New-Item -ItemType Directory -Force C:\Temp\tm-backup-slice05; Copy-Item transport-manager.db* C:\Temp\tm-backup-slice05\`.
   Expected: `C:\Temp\tm-backup-slice05` contains `transport-manager.db`, plus `-wal` and `-shm` if they existed.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: it starts. It first saves a backup in `pre-migration-backups/`, then applies `AddVehicles` and `AddVehiclePlateKey`.
4. In a second terminal, in `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`, then open https://localhost:5173 in the browser (window at least 1000 px wide).
   Expected: the sign-in screen.
5. Sign in as `maja@gmail.com` (Viewer), click `Vozila` in the side menu.
   Expected: the `Vozila` page with `Nema vozila za prikaz.` and no `Novo vozilo` button.
6. Click `Odjavi se` at the bottom of the side menu, under your name, and sign in as `dejan.jovelic@gmail.com` (Operator), then click `Vozila`.
   Expected: `Novo vozilo` in the page header, right of the title.
7. Click `Novo vozilo`.
   Expected: the side panel `Novo vozilo` opens on the right, with the cursor in `Registarska oznaka` and seven fields in the order listed under Decisions.
8. Type `bg 253-kl` in `Registarska oznaka`, `Iveco` in `Marka`, `Daily` in `Model`, `12.5` in `Početna kilometraža (km)` and `32,55` in `Normativ potrošnje (l/100 km)`. Click `Sačuvaj`.
   Expected: `Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.` under the mileage and `Normativ potrošnje mora biti veći od 0 i najviše 100 l/100 km, sa najviše jednom decimalom.` under the norm. The panel stays open and no pop-up appears.
9. Replace the mileage with `125.000` and the norm with `32,5`. Choose 20.12.2026 in `Registracija ističe` with the date picker and leave `Tehnički pregled` empty. Click `Sačuvaj`.
   Expected:
   - the panel closes;
   - the pop-up `Vozilo BG 253-KL je dodato.` appears once;
   - the list shows `BG 253-KL`, `Iveco` / `Daily`, `Slobodno`, `125.000 km` with `procena`, `32,5 l/100 km`, `Reg. 20.12.2026.` with `Uskoro ističe`, and `Teh. —`.
10. Click `Novo vozilo`. Type `ča 123-ab`, `Zastava`, `Yugo`, mileage `0`. Click `Sačuvaj`.
    Expected: the pop-up `Vozilo ČA 123-AB je dodato.`; the list shows `BG 253-KL` above `ČA 123-AB`.
11. Click `Novo vozilo`. Type `BG253KL`, `Iveco`, `Daily`, mileage `1`. Click `Sačuvaj`.
    Expected: `Vozilo sa registarskom oznakom BG 253-KL već postoji.` under `Registarska oznaka`; the panel stays open and no pop-up appears. Click `Otkaži`: the panel closes and the list is unchanged.
12. Click `Odjavi se` and sign in as `bojana@gmail.com` (Administrator), then click `Vozila`.
    Expected: `Novo vozilo` is shown, and clicking it opens the same panel. Click `Otkaži`.
13. Stop the dev server and the backend (Ctrl+C in both terminals).
    Expected: both terminals return to the prompt.
14. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `Remove-Item transport-manager.db*; Copy-Item C:\Temp\tm-backup-slice05\* .`.
    Expected: the folder holds exactly the files from the backup. Any `-wal` or `-shm` file that was not in the backup is gone, because the remove ran first.
15. Optional: delete the backup that step 3 added to `pre-migration-backups/` (the newest file, named with today's date). It holds only this test's starting data.

### Scope check

- **Inside the slice.**
  - The only change outside the slice's own boundaries is moving two frontend form helpers to the shared helper file, done to avoid copying them. Behaviour is unchanged.
  - The migration-test name lists are updated because they list every migration.
- **Left out, as the slice says:**
  - choosing a driver on creation (Slice 09);
  - a plate held by an inactive vehicle (verified in Slice 10; the check already covers inactive vehicles because it reads all vehicles);
  - editing and status change;
  - a row-actions column.
- **Not added:** a frontend `getVehicle` function. The read endpoint exists, but no screen of this slice uses it; the edit slice needs it after a `409`.

### Remaining issues

- `dotnet format --verify-no-changes` fails on `master` and on this branch, on two lines of `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs` (Slice 04). That is outside this slice and left unchanged.
- The development database was replaced during the session by Dejan, intentionally, with an older copy (dated Dec 12, at the `AddDrivers` migration, with no `Vehicles` table). This work only opened it read-only, and the probe used a copy. The next start migrates it, with a backup first; with no vehicles in it, the new unique index cannot meet a collision.
- The manual script above has not been run (criteria 9 and 10 in a real browser).

### Git state

- Branch: `claude/vehicles-and-drivers-create-vehicle`.
- Base: `master` at `7591bcc`. HEAD is `7591bcc`; nothing is committed.
- The working tree contains only the changes listed above. No unrelated change was found.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser part of criteria 9 and 10 waits for the manual script, which is a check in the environment, not a known defect.
