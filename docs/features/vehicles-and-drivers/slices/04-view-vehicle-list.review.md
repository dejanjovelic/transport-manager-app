# Slice 04 — View the vehicle list: review record

## Review 1 - 2026-12-14 - ACCEPT

- Base commit: `310c128` (feat(vehicles-and-drivers): edit a driver), as the implementation record reports. HEAD reviewed: `767f148` (the user's own commit that changes only `AGENTS.md`). The diff was read against `767f148`, plus every untracked file.
- Implementation-record passes reviewed: Pass 1 (initial), Pass 2 and Pass 3 (display corrections requested by the user), all dated 2026-12-12 to 2026-12-14.
- User-supplied evidence: the user reports that every step of the manual browser checks in Pass 1, Pass 2, and Pass 3 passed.

### Verdict

**ACCEPT.** Every acceptance criterion is met. The backend tests and the frontend tests were rerun independently in an isolated copy and passed. Six mutations of my own (deliberate bugs) were each caught by a test. The real-browser look (colours, alignment, card layout at 390 px) cannot be checked by the automated tests; the user reports that the manual browser checks of all three passes passed.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None that need action now. Two notes for later slices, already recorded by the implementer:

- Slice 10 (deactivate vehicle) should check the look of an inactive row. The make, numbers, dates, and bold plate now set their own colours, so the existing muted look of inactive rows (`users-table__row--inactive`) may not mute them.
- Until Slice 11 (filters, search, sort), `GET /api/vehicles` ignores unknown query parameters such as `?status=inactive` and returns the default view. This matches the slice ("default view only"); Slice 11 adds the `400` for unknown values that `docs/DESIGN.md` requires.

### Acceptance criteria

1. **Two server starts leave exactly the three statuses; an existing status row is not changed — PASS.**
   `ProductionSeed.cs` adds only the codes that are missing, compared by exact code, in the same transaction as the roles. Tests in `ProductionSeedTests`: an empty database gets the three codes; seeding twice leaves the rows identical (Id and code); an existing `IN_SERVICE` row with Id 42 and an unknown `LEGACY` row are kept. Own mutation (statuses never saved): 3 tests failed.
2. **`GET /api/vehicles`: `200` for every normal-session role, empty `401` anonymous, empty `403` restricted — PASS.**
   The controller has no attribute, so the fallback normal-session policy applies. `VehicleListTests` covers all three roles and checks both rejections have an empty body.
3. **Active only, Serbian plate order, at most 25 per page, page past the end empty with the total, page below 1 `400` — PASS.**
   `VehicleService` filters active vehicles and sorts with the `sr-Latn-RS` comparer, the same pattern as the driver list. Tests cover 15 plates with Serbian letter pairs (`LZ` before `LJ`, `DZ` before `DŽ` before `Đ`, and so on), 25 and 26 rows, pages 2, 3, and `int.MaxValue`, and pages `0` and `-1` with the Serbian message. Own mutation (page 0 allowed by the controller): caught.
4. **Agreed vehicle fields except `currentDriver`; `estimatedMileage` equals `startingMileage` — PASS.**
   `VehicleDto` has the fields of `docs/DESIGN.md` ("Vehicle and driver API") in order, without `currentDriver`. The field test checks the exact field list and the values, and the service test checks the mapping.
5. **Warning boundaries with server date 19.11 / 20.11 / 20.12 / 21.12.2026 against 20.12.2026; absent date `none`; browser date never used — PASS.**
   `ExpiryWarnings.For` uses the server's local date from `TimeProvider.GetLocalNow()`. `VehicleServiceTests` uses a fixed time zone, tests each boundary day, and tests a local date that differs from the UTC date in both directions. The frontend shows the server's warning and never compares dates: a frontend test gives a past date marked `none` (no badge) and a future date marked `expired` (`Isteklo`). Own mutation (warning starts one day late): 2 tests failed.
6. **`no-store` on the response — PASS.** Every request in `VehicleListTests` checks `no-store` and `no-cache`, including `400`, `401`, and `403` responses.
7. **Side menu shows `Vozila` to all three roles and opens `/vozila` highlighted — PASS (jsdom).**
   `menuEntries.ts` adds `Vozila` with the `Truck` icon after `Vozači`. Tests in `VehiclesPage.test.tsx` and `AppLayout.test.tsx` cover all three roles, the order, the highlight, and the Tab order. The icon itself is not asserted (seen in the manual check).
8. **`/vozila` shows the columns with status labels, estimate label, both badges, and `Aktivno` — PASS (jsdom).**
   The table follows the `Rokovi` column and the `procena` line that the user decided on 2026-12-14 and recorded in `docs/DESIGN.md`. The column test checks every heading and cell text. Own mutations (wrong badge condition; state label `Aktivan`): caught.
9. **Narrow screen: cards, no table, plate as heading, listed values, no `Aktivno`/`Neaktivno` pill — PASS (jsdom).**
   The narrow-screen test checks every card heading, the labelled values, the coloured status pills, and the absence of a state pill, buttons, and the table. Own mutation (card without the consumption norm): caught.

The real look in a browser (colours, right alignment, equal-width digits, the 390 px cards) is not provable in jsdom. The user reports that the manual browser checks of Passes 1–3 passed.

### Tests and verification

What the tests prove: the API contract, authorization, paging, Serbian sorting, the warning rule at its exact boundaries with a controllable server date and time zone, the seed's keep-existing rule, and the page's text, classes, and narrow layout.

What they do not prove: real rendering in a browser (covered by the user's manual checks), and that the `Vozila` menu icon is a truck (seen in the manual check).

Independently reproduced (isolated copy of the working tree in the session scratchpad folder, without `.git`, build outputs, or databases; `node_modules` linked read-only from the project):

- `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: clean.
- `dotnet test TransportManager.sln`: 773 of 773 passed (2 min 26 s).
- `dotnet ef migrations has-pending-model-changes`: no changes, so the migration and snapshot match the model.
- `npm run build` (including the stale-types check `check:api`): passed.
- `npm run lint`: passed.
- `npm test`: 708 of 708 in 40 files, 126 s, one run.
- Own mutations, each applied with a UTF-8-safe edit and restored byte-identical: backend (warning window one day late, page 0 accepted, seed statuses not saved) and frontend (badge condition wrong, state label `Aktivan`, norm missing from the card). All six were caught.

Implementer-reported, not independently confirmed: the mutation runs listed in the record, the four frontend runs with the two unexplained `UsersPage` timeouts in Pass 1 (my single full run passed in 126 s), and the `$OutputEncoding` check.

Repeated runs: not required. The only change to shared test infrastructure is an optional time-zone parameter on `MutableTimeProvider`; when it is absent, the class behaves exactly as before.

Artifacts: all build outputs, the generated OpenAPI document, the frontend build, and the temporary test databases were created inside the copy, which was deleted afterwards (the `node_modules` link was removed first and the real folder checked intact). The project working tree was not changed; `git status` is the same as before the review, plus this record.

### Scope assessment

The change stays within the slice. Supporting changes outside the vehicle files are needed and were approved in the preview: the shared deactivation helper, now used by the driver profile (driver tests pass); the optional time zone on `MutableTimeProvider`; the optional labels and colour on `StatusPill`, with unchanged default behaviour; and the migration-list updates in the migration tests. The `docs/DESIGN.md` edits record two user decisions: how a vehicle refers to its status, and the `Rokovi` column with the `procena` line. No later-slice behaviour was implemented.

### Completion-report assessment

Accurate: the changed-file list matches `git status`; the test descriptions match the test code; the build, format, and test results agree with my reruns; the decisions are recorded with their source.

To note:

- Pass 2 edited an earlier entry (Pass 1, step 4, the `$OutputEncoding` line). Records are normally append-only, but the user asked for this edit, and Pass 2 discloses it.
- Pass 3 openly corrects Pass 2's mutation evidence: a PowerShell edit had damaged Serbian letters. The mutation was rerun correctly and was still caught.
- The Git-state lines are accurate: the base is `310c128`, and HEAD is `767f148`, the user's own documentation commit.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 04, Review 1

Include:

```
Tests/TransportManager.Api.Tests/Controllers/VehicleListTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/MutableTimeProvider.cs
Tests/TransportManager.Api.Tests/Infrastructure/ProductionSeedTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleStatusRepository.cs
TransportManager-be/TransportManager.Api/Domain/Vehicle.cs
TransportManager-be/TransportManager.Api/Domain/VehicleStatus.cs
TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261212201735_AddVehicles.Designer.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261212201735_AddVehicles.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs
TransportManager-be/TransportManager.Api/Infrastructure/ProductionSeed.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleStatusRepository.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/ExpiryWarning.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleListDto.cs
TransportManager-be/TransportManager.Api/Services/ExpiryWarnings.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Mappings/DeactivationMapping.cs
TransportManager-be/TransportManager.Api/Services/Mappings/DriverMappingProfile.cs
TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/ExpiryDate.tsx
TransportManager-fe/src/components/StatusPill.tsx
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/layouts/menuEntries.ts
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/utils/vehicleDisplay.ts
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/04-view-vehicle-list.implementation.md
docs/features/vehicles-and-drivers/slices/04-view-vehicle-list.review.md
```

Exclude: nothing. The working tree contains no other change. Ignored build outputs (`bin/`, `obj/`, `wwwroot/`, `openapi/`) stay out as usual.

Unexpected items: none.

Suggested commit message:

```
feat(vehicles-and-drivers): view the vehicle list

Add the vehicle and vehicle-status tables, seed the three operational
statuses, and serve GET /api/vehicles with the active vehicles in
Serbian plate order, 25 per page, with expiry warnings calculated from
the server's local date. Add the Vozila page with the side-menu entry,
the table with the Rokovi column, and the narrow-screen cards.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
