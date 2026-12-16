# Slice 08 — Assign or remove a vehicle's driver: review record

## Review 1 - 2026-12-16 - ACCEPT

Base commit `0c99bb86d7d30a7b7d85af2afd4cf875f635cc95` (`master`); HEAD the same commit (nothing committed). Reviewed: implementation record, Pass 1 (2026-12-16, initial). The working tree has 45 modified and 11 untracked files (10 slice files plus the implementation record). The user reports that all 25 steps of the manual test script behaved as expected.

### Verdict

**ACCEPT.** Every acceptance criterion passes. The backend and frontend builds, all 961 backend tests, all 850 frontend tests, and lint pass when rerun independently on the final code. My own mutations of the four highest-risk rules were each caught. The user's manual run covers the real-browser parts (the columns, the `Još` menu on a row and a card, the pop-ups, the 1536 px fit).

`dotnet format --verify-no-changes` fails, but not because of this slice. The committed `master` already fails it. The slice's own code is format-clean: with the one pre-existing complaint neutralized, format passes. The cause is explained under the open decision below. It needs a separate project decision and does not block this slice.

### Findings

**Required:** None.

**Open decisions:**

1. **`dotnet format --verify-no-changes` fails on the committed code of `master` (pre-existing, not caused by this slice).**
   - Observed: on any clean export of `master` (`git archive`), format exits 2 with two complaints in `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs`. They are at the end of the `.ForCtorParam(nameof(VehicleDto.Plate), …)` line and at the end of the comment line `// Until trips exist, the estimate equals the starting mileage.`. In both places the formatter wants to replace an LF line break with CRLF.
   - Real cause, reproduced in isolated copies:
     - The repository stores every file with LF line breaks (`.gitattributes`: `* text=auto eol=lf`, since 2026-10-12). The repository has no `.editorconfig` (a file that tells formatters which style rules apply). Without an `end_of_line` rule, `dotnet format` on Windows assumes CRLF line breaks.
     - The formatter only rewrites line breaks inside code it reformats. Here that is the line break next to a comment inside a method chain. `VehicleMappingProfile.cs` is the only file of 198 with that pattern. So only this file is reported, and only these two lines.
     - The same `master` code with this one file in CRLF: exit 0. The same LF file plus an `.editorconfig` with `[*.cs] end_of_line = lf`: exit 0. A build before the format check makes no difference.
   - Why the Slice 07 review passed this morning: its transcript shows that it copied the working-tree files byte for byte (`cp`). At that time the working-tree copy of this file still had CRLF line breaks from when it was first written on 2026-12-14. Git converts line breaks to LF only in what it stores, not in the files on disk. So that format run checked a CRLF file and passed. It never checked the LF content that is committed.
   - Why it now fails in the working tree: at 10:28:39 the Slice 08 implementation edited this file and `DriverMappingProfile.cs` with a Python helper. The helper reads in text mode, which turns CRLF into LF, and writes with `newline=''`, which keeps LF. That silently converted the whole working-tree file to LF, so it now matches what Git stores. The file time (10:28:39) matches that script call. The SDK (11.0.101, installed 2026-12-12) and the format tool (built 2026-11-19) did not change between the two runs.
   - Consequence: anyone who runs the format check on a fresh Windows checkout gets a failure, and every slice whose verification lists `dotnet format` reports it, until this is fixed. A working-tree file that still has CRLF on disk can hide the problem, as it did in Slice 07.
   - Decision needed: whether to add a root `.editorconfig` with `[*.cs]` `end_of_line = lf`, which makes the formatter agree with `.gitattributes`, as a separate change outside this slice. I verified that this makes the check pass on `master`. After adding it, rerun the format check once. A file that still has CRLF on disk (currently only `Infrastructure/Migrations/AppDbContextModelSnapshot.cs`) could then be reported until Git rewrites it with LF.

**Optional improvements:** None.

### Acceptance criteria

1. Operator and Administrator assign, replace, and remove; each raises the version by 1 and writes one entry; a Viewer gets `403`: **PASS**.
   - Code: `VehicleService.AssignDriverOnceAsync` increments `Version` and adds one `VehicleDriverChanged` entry per real change. `VehiclesController.AssignVehicleDriver` has `[Authorize(Policy = OperatorOrAdministrator)]` and `[ValidateAntiForgeryToken]`.
   - Tests: `Operator_and_administrator_assign_replace_and_remove_a_driver` (both roles) checks versions 5, 6, 7, the stored row, a fresh read, and the exact three entries. Viewer, restricted-session, anonymous and anti-forgery tests check that nothing changes.
2. A driver on `BG 253-KL` assigned elsewhere: `400` `DRIVER_ALREADY_ASSIGNED` — `Vozač je već dodeljen vozilu BG 253-KL.`, nothing changes, no automatic move: **PASS**.
   - The holder check (`FindByCurrentDriverAsync`) runs before any write. The chosen driver is read without change tracking, so EF Core cannot take the driver off the other vehicle on its own.
   - The test checks the code, the message, both vehicles' stored rows, and that no database error was logged. My own mutation (read the driver with tracking) was caught by the index test, which is the path where the driver would otherwise be moved.
3. Two concurrent assignments: one succeeds, the other gets `DRIVER_ALREADY_ASSIGNED`, not `500`: **PASS**.
   - The barrier test holds both requests before their transactions begin. It checks one `200` and one `400` naming the winner's plate, exactly one holder, one audit entry, and no logged unexpected error.
   - `VehicleDriverAssignmentIndexTests` makes the holder check miss once, so only the unique index can stop the save, and checks the same reply.
   - My own mutation (do not convert the unique-index error) was caught by the index test.
4. Unknown vehicle `404`, unknown driver `404`, stale version `409` also for a would-be no-op: **PASS**. The code checks in the agreed order. Tests cover each code, a stale version before the driver checks and before the no-op rule, and an unknown vehicle before everything else.
5. Both no-op cases: `200`, same version, no entry; no pop-up in the UI: **PASS**.
   - The explicit comparison `vehicle.CurrentDriverId == newDriverId` runs after all checks and commits nothing.
   - My own backend mutation (remove the comparison) failed all three no-op tests: current driver, `null`, and absent `driverId`.
   - My own frontend mutation (show the pop-up on every success) failed both no-op dialog tests.
6. The audit reference keeps the name as it was: **PASS**. The names are serialized into the entry when it is written. `Audit_reference_keeps_the_driver_name_as_it_was` renames the driver afterwards and checks the entry.
7. The assignable list with `vehicleId`: free drivers plus the vehicle's own driver, in the agreed order, without drivers on other vehicles; unknown `vehicleId` `404`: **PASS**. `DriverService.GetAssignableDriversAsync` filters and sorts by last name, first name and identifier with the Serbian comparer. `AssignableDriversTests` covers the order (`Cvetković`, `Čolić`, `Ćirić`, equal names by identifier), inclusion, exclusion, the exact fields, and `404`.
8. Both lists show the assignment in the table and on cards; the driver list shows the new plate once read again: **PASS**. Page tests, the API test `Driver_list_shows_the_new_plate_after_an_assignment`, and manual steps 12, 15, 19, 21 and 22 (user report).
9. `Dodeli vozača` in the `Još` menu on a row and a card: **PASS**. Page and dialog tests (card path), plus manual steps 9 and 22 (user report).
10. Pop-ups after an assignment or replacement and after a removal: **PASS**. Dialog tests check both texts, and manual steps 12, 17 and 21 (user report) confirm them in a real browser.

The 1536 px fit with the new `Vozač` column (not a criterion, listed by the implementer) is covered by manual step 8 (user report).

### Tests and verification

- **What the tests prove:** authorization; each check and its order; the ordinary refusal and the race, including the unique-index path on its own; both no-op cases with an unchanged version and no entry; the exact audit content and that it is frozen; rollback when the audit insert fails; `503` after exhausted busy retries; the picker's content, order and `404`; both new response fields.
- **Frontend tests** cover the columns and card lines, the menu item, the picker and hint, `— bez vozača —`, the reload after `DRIVER_ALREADY_ASSIGNED` with the fallback choice, the `409` reload, cross-list staleness in both directions, both pop-up texts, and no pop-up for both no-op cases.
- **Not provable in jsdom** (a simulated browser without real layout or focus handling): layout, real focus moves, and window-focus refetching. The user's manual run covers them.
- **Independently reproduced** on the final code, in an isolated byte copy of the working tree (tracked and untracked files) in `C:\Users\Dejan\AppData\Local\Temp\claude\s\742478945335\scratchpad\rev08`:
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet test TransportManager.sln`: 961 passed, 0 failed (5 min 27 s).
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 2, only the two `VehicleMappingProfile.cs` complaints above. With only that file switched to CRLF: exit 0.
  - `npm ci`, `npm run lint`: pass. `npm run build` (includes `check:api`, so the generated types match the backend): pass.
  - `npm test` (run alone): 45 files, 850 tests passed, 131 s.
  - Own mutations, each restored and compared byte for byte with the repository:
    - no-op comparison removed: 3 no-op tests failed;
    - chosen driver read with tracking: the index test failed;
    - unique-index error not converted: the index test failed;
    - pop-up after a no-op: 2 dialog tests failed.
- **Format root cause**, reproduced on clean `master` exports (`git archive`) in the same scratch folder:
  - LF: exit 2, also after a build.
  - This file in CRLF: exit 0.
  - LF plus `.editorconfig` `end_of_line = lf`: exit 0.
  - The Slice 07 review's copy method and the Slice 08 Python helper were read from the local Claude Code session transcripts.
- **Implementer-reported, not independently confirmed:** the 10 repeated runs of the concurrency tests, and the other mutations in their list. My own mutations cover the highest-risk rules.
- **Artifacts:** builds, `npm ci`, the frontend build output and test databases were created only inside the copies. All copies and backup files were deleted. The repository working tree was not touched: the same 56 entries before and after, and no command ran in the repository except read-only Git commands. The only file written in the repository is this review record.

### Scope assessment

The work stays within the slice. Supporting changes:
- the existing tests and test data updated for the new fields and migration;
- the driver-edit staleness of the vehicle list, which the slice requires.

The user-approved additions:
- the assignable list without `vehicleId`, moved from Slice 09 with the matching update of that slice and `docs/DESIGN.md`;
- the plain-list reply shape, recorded in `docs/DESIGN.md`;
- the rollback test.

The vehicle list is marked stale after every driver edit, not only after a name change. That is a small, disclosed superset of the design rule, because the edit reply does not say what changed. It is not scope creep.

Out-of-scope items were left out, as the slice says: inactive vehicles and drivers, creation with a driver, search and filters, and any action on the driver list.

### Completion-report assessment

- **Accurate:**
  - the changed files (45 modified, 10 new, plus the record);
  - the test counts (961 and 850);
  - the build, lint and test results;
  - the Git state;
  - the decisions and the reported deviations.
- **Accurate but incomplete:** the format failure. The claim that a clean `master` export fails the same way is true, and I reproduced it. The explanation ("local setup") is incomplete, for two reasons:
  - It is not specific to one machine: any Windows checkout fails.
  - The report does not explain why the same check passed in the Slice 07 review. The implementation's own Python edit helper converted the file's working-tree line breaks from CRLF to LF, and that is what exposed the problem.
- **Superseded:** "the manual script has not been run". The user has since run all 25 steps with the expected results.

### Handoff

Ready to accept and proceed. Separately from this slice, decide whether to add the `.editorconfig` line-ending rule (open decision 1).

#### Commit proposal — Slice 08, Review 1

Include (from `git status --untracked-files=all`):

```
Tests/TransportManager.Api.Tests/Controllers/AssignableDriversTests.cs
Tests/TransportManager.Api.Tests/Controllers/DriverCreateTests.cs
Tests/TransportManager.Api.Tests/Controllers/DriverListTests.cs
Tests/TransportManager.Api.Tests/Controllers/DriverUpdateTests.cs
Tests/TransportManager.Api.Tests/Controllers/VehicleCreateTests.cs
Tests/TransportManager.Api.Tests/Controllers/VehicleDriverAssignmentTests.cs
Tests/TransportManager.Api.Tests/Controllers/VehicleListTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
Tests/TransportManager.Api.Tests/Services/DriverMappingProfileTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleDriverAssignmentIndexTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleUpdatePlateIndexTests.cs
TransportManager-be/TransportManager.Api/Controllers/DriversController.cs
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/Driver.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IDriverRepository.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs
TransportManager-be/TransportManager.Api/Domain/Vehicle.cs
TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261216092816_AddVehicleCurrentDriver.Designer.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261216092816_AddVehicleCurrentDriver.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/DriverRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs
TransportManager-be/TransportManager.Api/Services/DriverService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverCurrentVehicleDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/AssignVehicleDriverRequestDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleCurrentDriverDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Mappings/DriverMappingProfile.cs
TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/drivers.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/AssignVehicleDriverDialog.test.tsx
TransportManager-fe/src/components/AssignVehicleDriverDialog.tsx
TransportManager-fe/src/components/ChangeVehicleStatusDialog.test.tsx
TransportManager-fe/src/components/CreateDriverDialog.test.tsx
TransportManager-fe/src/components/CreateVehicleDialog.test.tsx
TransportManager-fe/src/components/EditDriverDialog.test.tsx
TransportManager-fe/src/components/EditDriverDialog.tsx
TransportManager-fe/src/components/EditVehicleDialog.test.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/08-assign-or-remove-vehicle-driver.implementation.md
docs/features/vehicles-and-drivers/slices/08-assign-or-remove-vehicle-driver.review.md
docs/features/vehicles-and-drivers/slices/09-choose-driver-when-creating-vehicle.md
```

Exclude: nothing. Every entry in the working tree belongs to the slice. Ignored build outputs (`bin/`, `obj/`, `openapi/`, `wwwroot/`) and test logs are not tracked.

Unexpected:
- `AppDbContextModelSnapshot.cs` has CRLF line breaks on disk (EF Core wrote it so). Git warns and stores it with LF when it is added. This is harmless and expected.
- The LF line breaks of `VehicleMappingProfile.cs` and `DriverMappingProfile.cs` on disk do not appear in the diff, because Git already stores LF.

Suggested commit message:

```
feat(vehicles-and-drivers): assign or remove a vehicle's driver

Add PUT /api/vehicles/{id}/driver for Operators and Administrators. A
vehicle stores its current driver; a unique index keeps a driver on at
most one vehicle, also when two saves race. A driver on another vehicle
is refused with DRIVER_ALREADY_ASSIGNED and never moved. Each change
raises the version and writes a VehicleDriverChanged audit entry in the
same transaction; choosing the current driver changes nothing.

Add GET /api/drivers/assignable, a plain list of drivers without a
vehicle plus the given vehicle's own driver, in Serbian name order.

The vehicle shape gains currentDriver and the driver shape gains
currentVehicle. The vehicle list gets the Vozač column and the Dodeli
vozača dialog in the Još menu; the driver list gets the Vozilo column.
Assignments mark the driver list stale, and driver edits mark the
vehicle list stale.
```
