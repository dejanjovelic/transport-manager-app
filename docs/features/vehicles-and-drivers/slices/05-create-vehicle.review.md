# Slice 05 — Create a vehicle: review record

## Review 1 - 2026-12-14 - ACCEPT

- Base commit: `7591bcc` (master). HEAD: `7591bcc79244168bf0e8626a757a933f9fe7b993`; the slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 1 (2026-12-14, initial).
- Supplied with the request: the user ran the manual browser script of the implementation record; all 15 steps passed.

### Verdict

**ACCEPT.** Every acceptance criterion is implemented and backed by tests that assert stored data and observable responses. I reran all required checks on an isolated copy and they pass, apart from one pre-existing format failure in a file this slice does not touch. Two mutations of my own (race handler disabled, transaction removed) were caught. The real-browser part of the button and pop-up criteria rests on the user's manual run, which is reported, not reproduced by me.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

1. `normalizeWhitespace` and `atMost` now live in `TransportManager-fe/src/utils/userForm.ts` and are used by the vehicle and driver forms. The file name says "user" while the helpers are general form helpers. No behaviour impact; a rename to a general form-helper module could be done later if more forms share it.

Not a slice finding (pre-existing): `dotnet format --verify-no-changes` fails on lines 16 and 17 of `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs` (Slice 04). The file is not in this slice's diff; the implementer reports the same failure on master.

### Acceptance criteria

1. **Operator and Administrator get 201 with normalized plate, AVAILABLE, active, version 1, estimated mileage = starting mileage; Viewer and restricted session 403; anonymous 401 — PASS.** `VehiclesController.CreateVehicle` has `[Authorize(Policy = OperatorOrAdministrator)]` and `[ValidateAntiForgeryToken]`; `VehicleService.CreateOnceAsync` sets `AVAILABLE`, `IsActive = true`, `Version = 1`. Tests: the role theory (`Operator_and_administrator_get_201_...`), `Viewer_gets_an_empty_403...`, `Restricted_session_gets_an_empty_403...`, `Anonymous_request_gets_an_empty_401...`, each also asserting nothing is written.
2. **`bg 253-kl` → `BG 253-KL`, `ča 123-ab` → `ČA 123-AB`, `W-12345A` accepted — PASS.** `VehiclePlate.Normalize` (whitespace normalization, `ToUpper(sr-Latn-RS)`). Test `Plate_is_trimmed_collapsed_uppercased_with_serbian_casing_and_stored_and_returned` checks response and stored row.
3. **Plate of 1 char, >15 chars, only spaces/hyphens, or other characters rejected with the agreed message — PASS.** `VehiclePlate.IsValidNormalized` on the normalized value, explicit letter list. `Plate_format_is_checked_after_normalization` asserts the single `plate` key, the exact message, and nothing written; includes Cyrillic look-alikes, a non-ASCII digit, and a decomposed `Č`.
4. **`bg253kl` and `BG 253 KL` after `BG 253-KL` → 400 `VEHICLE_PLATE_TAKEN` with the agreed message; holds for Serbian letters — PASS.** Key = plate without spaces and hyphens, computed in C# and by the database column `RegistrationPlateKey`. Tests: five spellings, and `Plate_comparison_holds_for_serbian_letters` (also `ČA` ≠ `CA`, `ŠĆ` ≠ `SC`, `ĐA` ≠ `DA`).
5. **Concurrent creates: one 201, one `VEHICLE_PLATE_TAKEN`, not 500 — PASS.** Unique index on the computed key (migration `AddVehiclePlateKey`); `catch (DbUpdateException) when (IsPlateKeyUniqueViolation)` rolls back and names the stored plate. The race test holds both requests at a barrier after the pre-check, so only the index can stop the second. Independently confirmed: with the handler disabled, exactly this test fails.
6. **Mileage 0 and 9.999.999 accepted, −5 and 12.345.678 rejected; norm 32.5 accepted, 0, 32.55, 150 rejected; past date accepted — PASS.** `[Range]` and `ConsumptionNormAttribute`; `Field_limits_hold_at_their_exact_boundaries`, `Past_dates_are_accepted_...`; frontend parsing tests for the same values.
7. **Exactly one `VehicleCreated` with the agreed content; an audit failure saves nothing — PASS.** Audit built in the same transaction with the ten fields named in `docs/DESIGN.md` ("Vehicle and driver audit entries"). `Successful_create_adds_exactly_one_vehicle_created_audit_entry...` checks field order, `Old: null`, each `New` value, dates `yyyy-MM-dd`, norm `32.5`, `EntityKey`. `Failed_audit_write_after_the_vehicle_insert_saves_no_vehicle` uses a trigger that fires only after the vehicle row exists. Independently confirmed: with the transaction removed, this test fails.
8. **`GET /api/vehicles/{id}` unknown id → 404 `VEHICLE_NOT_FOUND` — `Vozilo nije pronađeno.` — PASS.** `VehicleService.GetVehicleAsync`; `Unknown_identifier_returns_vehicle_not_found`.
9. **`Novo vozilo` hidden for a Viewer, opens the side panel for Operator and Administrator — PASS.** `VehiclesPage` renders the button only for those two roles; `CreateVehicleDialog` uses the `panel` variant. Tests: `shows Novo vozilo to an %s` (both roles), `hides Novo vozilo from a Viewer`, and the panel test (class `dialog--panel`, title, fields, focus). Real browser: user-reported manual steps 5–7 and 12 passed (not reproduced by the reviewer).
10. **Pop-up `Vozilo {plate} je dodato.` once with the normalized plate; failed save shows none — PASS.** Pop-up uses `created.plate` from the reply. Tests: the success test (pop-up once, plate from the reply, list read again) and the failure tests (no pop-up). Real browser: user-reported manual steps 8–11 passed.

### Tests and verification

What the tests prove: authorization per role including restricted sessions and anti-forgery; normalization and format at exact boundaries; key-based uniqueness including Serbian letters; the race reaching the index; audit content and rollback after a successful earlier write; busy-retry exhaustion returning 503 with nothing committed; frontend role visibility, panel, decimal comma, plate-taken placement, remembered-outcome hint, pop-up and list refresh.

Not proven by automation: real browser rendering and layout of the panel and pop-up (covered by the user's manual run).

Independently reproduced (isolated copy of the working tree in the session scratchpad, without `.git`, databases, build outputs; `node_modules` linked to the project's folder):

- `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
- `dotnet test Tests/TransportManager.Api.Tests`: 848/848 passed, 1 m 13 s (one run).
- `dotnet format TransportManager.sln --verify-no-changes`: fails only on `VehicleMappingProfile.cs` lines 16–17 (pre-existing, not in the diff).
- `npm run build` (includes `check:api`, so the generated types are current): passed.
- `npm run lint`: passed.
- `npm test`: 791/791 in 42 files, about 71 s; run after the backend run finished.
- Mutation A, plate-key violation handler disabled: only the race test failed (1 of 75 `VehicleCreateTests`).
- Mutation B, `BeginTransactionAsync`/`CommitAsync` removed: the rollback test and the race test failed (2 of 75). The file was restored and compared byte for byte with the project's copy after each mutation.

Reported by the implementer, not reproduced: 10 repeated full backend runs; the other implementer mutations; the pre-preview migration probe on a database copy.

Reported by the user, not reproduced: manual browser script, all 15 steps passed. Evidence consistent with it: the project's development database files are byte-identical to `C:\Temp\tm-backup-slice05` (step 14 restore), and `pre-migration-backups/` holds a backup from 2026-12-14 20:14 (step 3).

Artifacts: the reviewer's checks created build outputs, `openapi/`, `wwwroot/` and temporary test databases only inside the scratchpad copy, which was deleted afterwards (the `node_modules` link was removed first; the project's `node_modules` is intact). Nothing in the project folder was changed by the review except this record.

### Scope assessment

Within the slice. Necessary supporting work: the migration-test name lists (they list every migration), the fake repository members in `VehicleServiceTests`, and moving two frontend form helpers to the shared helper file to avoid duplicating them (behaviour unchanged, driver tests pass). No driver choice, edit, status change, or frontend `getVehicle` was added. The `docs/DESIGN.md` addition records the storage decision the user confirmed.

### Completion-report assessment

Accurate: the changed-file list matches `git status`; descriptions of the code and tests match what I read; build, test counts, lint, and the format failure reproduce as stated. The decision record (computed-column key) matches the design addition and the migration. The report correctly marked the browser part of criteria 9 and 10 as not verified at the time; the user's manual run has since covered it.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 05, Review 1

Include:

```
Tests/TransportManager.Api.Tests/Controllers/VehicleCreateTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleStatusRepository.cs
TransportManager-be/TransportManager.Api/Domain/Vehicle.cs
TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261214164055_AddVehiclePlateKey.Designer.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261214164055_AddVehiclePlateKey.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleStatusRepository.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/CreateVehicleRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/CreateVehicleDialog.test.tsx
TransportManager-fe/src/components/CreateVehicleDialog.tsx
TransportManager-fe/src/components/DriverFormFields.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/utils/userForm.ts
TransportManager-fe/src/utils/vehicleForm.test.ts
TransportManager-fe/src/utils/vehicleForm.ts
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/05-create-vehicle.implementation.md
docs/features/vehicles-and-drivers/slices/05-create-vehicle.review.md
```

Do not include (all Git-ignored): build outputs (`bin/`, `obj/`, `openapi/`, `wwwroot/`), the development database files, `pre-migration-backups/`, `.vs/`, `.claude/settings.local.json`, `docs/conversations/`.

Flagged: `pre-migration-backups/transport-manager-20261214-191421Z-20261120115904_AddDrivers.db` was created by step 3 of the manual test; step 15 of the script says it may be deleted. It is ignored and does not affect the commit.

Suggested commit message:

```
feat(vehicles-and-drivers): create a vehicle

Operators and administrators add a vehicle through Novo vozilo.
POST /api/vehicles normalizes the plate (sr-Latn-RS uppercasing) and
refuses a duplicate by its key without spaces and hyphens, enforced by a
unique index on a database-computed column, so a race also returns
VEHICLE_PLATE_TAKEN. The vehicle and its VehicleCreated audit entry are
written in one transaction inside the busy retry policy.
GET /api/vehicles/{id} returns one vehicle or VEHICLE_NOT_FOUND.
```
