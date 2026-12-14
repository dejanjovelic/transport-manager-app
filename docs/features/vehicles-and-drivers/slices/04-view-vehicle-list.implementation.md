# Slice 04 — View the vehicle list: implementation record

## Pass 1 - 2026-12-12 - initial

### Implemented

Slice 04 — View the vehicle list.

- **Opening the list.** Every role with a normal session opens `Vozila` from the side menu: the `Glavni meni` group, after `Vozači`, with a truck icon. The page `/vozila` shows the active vehicles sorted by registration plate in the Serbian alphabet, 25 per page, with the shared pager line `Prikazano {N} od {ukupno}`.
- **Table on wide screens.** The columns are:
  - plate;
  - make and model;
  - operational status (`Slobodno`, `Na servisu`, `Na turi`);
  - estimated mileage (`125.000 km (procena)`);
  - consumption norm (`32,5 l/100 km`);
  - registration expiration date and next inspection date, each with its `Uskoro ističe` or `Isteklo` badge;
  - the `Aktivno` state.
- **Cards at 860 px or less.** Each card has the plate as its heading and the same values as labelled lines. Cards have no state pill and no actions.
- **Production seed.** It adds each missing vehicle status code (`AVAILABLE`, `IN_SERVICE`, `ON_TRIP`) and never changes or removes an existing row.
- **API.** `GET /api/vehicles` returns the agreed vehicle shape without `currentDriver`. `estimatedMileage` equals `startingMileage`. The server calculates both warnings from its local calendar date.

### Decisions

1. **How a vehicle points to its status.** The design said only "the status table holds only the stable code, unique".
   - Options offered: (a) an integer `Id` plus a unique `Code`, with the vehicle storing `StatusId`; (b) `Code` as the only column and key, with the vehicle storing the code.
   - In both options a status in use cannot be deleted (restrict instead of EF Core's default cascade).
   - Recommended (a): it matches the integer keys of the other tables, and "the seed keeps an existing row" becomes testable.
   - The user chose (a). It is recorded in `docs/DESIGN.md`, "Goal and scope of the first version", in a sub-bullet "Key shape" under the vehicle-status bullet.
2. **How the response is built.** The preview proposed building `VehicleDto` by hand in the service. The user approved the preview with one change:
   - AutoMapper maps the plain fields in a new `VehicleMappingProfile`, including `status` from `Status.Code` and `estimatedMileage` from `startingMileage`.
   - The service sets the two expiry warnings after mapping, so the rule stays out of the profile.
   - The shared deactivation helper stays.
   - Implementation: the profile fills both warning parameters with `none` (the profile's comment says the service sets them). The service replaces them with a record `with` expression.

Wording and display approved in the preview (no design record needed, the slice asked for them in the preview):

- **Column headings:** `Registarska oznaka`, `Marka i model`, `Status`, `Kilometraža`, `Normativ potrošnje`, `Registracija ističe`, `Tehnički pregled`, `Stanje`.
- **Values:**
  - norm `32,5 l/100 km`, or `30 l/100 km` for a whole number;
  - dates `20.12.2026.`, built from the date text so that no time zone can shift the day;
  - `—` for an absent date, norm, or unknown status code.
- **Badges:** amber `Uskoro ističe` and red `Isteklo`, right after the date in the same cell.
- **Card:** make and model on the first line, then a labelled list (`Status`, `Kilometraža`, `Normativ potrošnje`, `Registracija ističe`, `Tehnički pregled`).
- **Texts:** empty `Nema vozila za prikaz.`, loading `Učitavanje vozila...`, failure `Lista vozila trenutno nije dostupna.`
- **No `Radnje` column** yet.

### Changed files

Backend:

- `TransportManager-be/TransportManager.Api/Domain/VehicleStatus.cs` (new): the `VehicleStatus` entity (`Id`, `Code`) and `VehicleStatusCodes` with the three codes.
- `TransportManager-be/TransportManager.Api/Domain/Vehicle.cs` (new): the vehicle record as described in `docs/DESIGN.md`:
  - `RegistrationPlate`, `Make`, `Model`, `StartingMileage`;
  - the optional `DateOnly` dates and the optional `decimal` norm;
  - `StatusId` and `Status`;
  - the active state and the deactivation reason, time, and actor;
  - `Version`.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs` (new): `ListAllAsync`, which reads without change tracking and loads each vehicle's status.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleStatusRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleStatusRepository.cs` (new): `ListCodesAsync` and `Add`, used only by the seed. The seed may not use `AppDbContext` directly (project rule: only repositories, `UnitOfWork`, and `DatabaseMigrator` do).
- `TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs`: the two sets and their configuration:
  - a unique index on `Code`;
  - lengths as for drivers, plate 15, make and model 50;
  - norm precision (4,1);
  - a restrict foreign key to the status;
  - `Version` as the concurrency token.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261212201735_AddVehicles.cs`, `...AddVehicles.Designer.cs` (new, generated by `dotnet ef migrations add`) and `.../AppDbContextModelSnapshot.cs` (generated): the `VehicleStatuses` and `Vehicles` tables.
- `TransportManager-be/TransportManager.Api/Infrastructure/ProductionSeed.cs`: in the same transaction as the roles, adds each missing status code and logs `Production seed created vehicle statuses {VehicleStatuses}` when any was created.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleDto.cs`, `VehicleListDto.cs`, `ExpiryWarning.cs` (new): the agreed shapes. `ExpiryWarning` is serialized as `none`, `expiringSoon`, `expired`, as the user-list enums are.
- `TransportManager-be/TransportManager.Api/Services/ExpiryWarnings.cs` (new): the warning rule.
- `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs` (new): the plain fields, as decided above.
- `TransportManager-be/TransportManager.Api/Services/Mappings/DeactivationMapping.cs` (new) and `TransportManager-be/TransportManager.Api/Services/Mappings/DriverMappingProfile.cs`: the conversion from an inactive record to its deactivation details, moved out of the driver profile so that both profiles use it. Driver behavior is unchanged, and the driver tests pass.
- `TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs` and `TransportManager-be/TransportManager.Api/Services/VehicleService.cs` (new): `GetVehiclesAsync`.
  - The read runs inside the busy retry policy.
  - Active vehicles only, sorted by plate with the `sr-Latn-RS` comparer, then by identifier.
  - Paging uses `ListPaging`.
  - One local date (`TimeProvider.GetLocalNow()`) is used for the whole response.
- `TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs` (new): `GET /api/vehicles` with `page` validated as in the driver list. It uses the fallback normal-session policy.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`: registrations of the two repositories and the service.

Frontend:

- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`): the vehicle schemas and `GET /api/vehicles`.
- `TransportManager-fe/src/api/vehicles.ts` (new): types, query keys, `getVehicles`.
- `TransportManager-fe/src/utils/vehicleDisplay.ts` (new): the status labels and the date, mileage, and norm formats.
- `TransportManager-fe/src/components/ExpiryDate.tsx` (new): a date with its badge, used by the table and the card.
- `TransportManager-fe/src/components/StatusPill.tsx`: optional labels, so a vehicle shows `Aktivno`/`Neaktivno`. The default stays `Aktivan`/`Neaktivan`.
- `TransportManager-fe/src/pages/VehiclesPage.tsx` (new): the page.
- `TransportManager-fe/src/App.tsx`: the `/vozila` route inside `NormalSessionRoute` and the shared layout.
- `TransportManager-fe/src/layouts/menuEntries.ts`: the `Vozila` entry.
- `TransportManager-fe/src/styles/_lists.scss`: the badge styles (existing warn and danger colours) and the card's labelled list.

Tests:

- `Tests/TransportManager.Api.Tests/Controllers/VehicleListTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Infrastructure/ProductionSeedTests.cs`: three status tests.
- `Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs`: the `VehiclesMigration` name and helpers that insert and read status rows.
- `Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs` and `Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs`: the expected migration lists gain `AddVehicles`, and the "up-to-date database" test migrates to it. These tests list every migration by name, as the driver slice also extended them.
- `Tests/TransportManager.Api.Tests/Infrastructure/MutableTimeProvider.cs`: an optional local time zone (null keeps the machine's own), so a test can fix the server's local date. Existing callers are unchanged.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx` (new).
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`: the side-menu tests list the exact entries and the Tab order, so they gain `Vozila`. The layout's test server now answers `GET /vehicles`, and the navigation test also opens `Vozila`.

Design record: `docs/DESIGN.md` (the key-shape decision above). Implementation record: `docs/features/vehicles-and-drivers/slices/04-view-vehicle-list.implementation.md` (this file).

### Tests added or changed

- `VehicleListTests` (HTTP, temporary SQLite database with the production seed):
  - `200` for each role;
  - anonymous empty `401` and restricted-session empty `403`;
  - only active vehicles in Serbian plate order (`LZ` < `LJ`, `NZ` < `NJ`, `DZ` < `DŽ` < `Đ`, `C` < `Č` < `Ć`, `S` < `Š`, `Z` < `Ž`), seeded in an unrelated order;
  - 25/26-row page boundary, a page past the end, and `int.MaxValue`;
  - empty list with zero pages;
  - pages `0` and `-1` give `400` with the agreed message;
  - the exact field list and order, without `currentDriver`, with values (dates as `yyyy-MM-dd`, the norm as the number `32.5`, the status code, `estimatedMileage` equal to `startingMileage`, null optional fields, the stored version);
  - each status returned as its code;
  - `no-store` and `no-cache` on every response.
- `VehicleServiceTests` (fixed repository and `MutableTimeProvider` with a fixed zone):
  - the design's example around 20.12.2026: 19.11 `none`; 20.11, 19.12, and 20.12 `expiringSoon`; 21.12 and later `expired`;
  - each date judged on its own, and an absent date gives `none`;
  - local versus UTC date in both directions;
  - the plain field mapping, including `estimatedMileage`.
- `ProductionSeedTests`:
  - an empty database gets exactly the three statuses, with one Information log entry;
  - seeding twice leaves the rows identical and logs once;
  - an existing `IN_SERVICE` with Id 42 and an unknown `LEGACY` row are kept, and only the missing codes are added.
- `VehiclesPage.test.tsx`:
  - the list for each role;
  - the side-menu link for each role, which opens `/vozila` highlighted;
  - the exact headings and cell texts for the three statuses, both badges, a date without a badge, absent values, and a whole and a decimal norm;
  - no actions column and no `Novo vozilo`;
  - the badge follows the server's warning, not the date: a year-2000 date marked `none` has no badge, a year-2999 date marked `expired` shows `Isteklo`;
  - the pager line, the next page, the empty text, and the failure text;
  - narrow screen: cards, no table, plate headings, the labelled values, no `Aktivno`/`Neaktivno`, no pill, no actions.
- `AppLayout.test.tsx`: as listed under changed files.

### Verification performed

All on the final working tree of `claude/vehicles-and-drivers-view-vehicle-list`, after the last change. The last change restored LF line endings on 12 edited files after the first final run, and every check below was rerun after it.

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS. The first run found two whitespace issues in `VehicleMappingProfile.cs`; `dotnet format` fixed them.
- `dotnet test TransportManager.sln`: PASS, 773 of 773 (4 min 20 s).
  - The first full run had 5 failures, all caused by this slice: the migration tests' expected migration lists. They were fixed as described above.
- `npm run generate:api`: run after the backend changes. The generated file is part of the diff. `npm run build` runs `check:api`, which passed.
- `npm run build`: PASS.
- `npm run lint`: PASS.
- `npm test`, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive): one failure in two of four full runs, PASS in the final one. The machine was idle for every run, which ran one after another.
  - Run 1 (before the line-ending change): 1 failed, 707 passed, 237 s. Timeout (5000 ms) in `UsersPage.test.tsx` › "shows every column, the role and status labels, the flags and the invalid-role marker".
  - Run 2: 708 of 708 passed, 199 s.
  - Run 3 (after the line-ending change): 1 failed, 707 passed, 144 s. Timeout (5000 ms) in `UsersPage.test.tsx` › "sends a normal Operator session to the home page without a message".
  - Run 4: 708 of 708 passed, 94 s.
  - `UsersPage.test.tsx` alone: 95 of 95 passed, 39 s.
  - Both failures were timeouts in user-list tests that do not use the vehicle code. The only shared code this slice touched on that page is `StatusPill`, whose default labels are unchanged. The cause of the two slow runs (up to four times the usual minute) was not found, so the timeouts are not explained.
- Focused runs during the work: the vehicle, service, and seed backend tests (32 of 32), and `VehiclesPage.test.tsx` with `AppLayout.test.tsx` (49 of 49).
- Mutation evidence. Each mutation was applied to a copy, only the targeted tests were run, and the file was restored from a byte copy. The full suites above then passed on the restored code. Backend mutations and the tests that caught them:
  1. `expired` already on the date itself: caught by the 20.12 boundary case.
  2. The warning window starting one day late: caught by the 20.11 boundary and the local-date case.
  3. The UTC date used instead of the server's local date: caught by both local-date cases.
  4. Ordinal plate order: caught by the Serbian-order test.
  5. Inactive vehicles not filtered out: caught by three list tests.
  6. The inspection warning computed from the registration date: caught by the "each date has its own warning" test and the field test.
  7. The seed adding codes that already exist: caught by 15 tests (unique-index failure).
  8. `estimatedMileage` different from `startingMileage`: caught by the mapping test and the field test.

  Frontend mutations:
  1. No `Isteklo` badge: 3 tests failed.
  2. A wrong status label: 2 tests failed.
  3. No `(procena)` label: 2 tests failed.
  4. The `Vozila` entry visible only to administrators: 4 tests failed.
  5. A state pill on the card: 1 test failed.

  None survived.
- Repeated runs: not required. The only change to shared test infrastructure is an optional parameter that is off by default.
- Artifacts:
  - build outputs and `TransportManager-be/TransportManager.Api/openapi/` (ignored);
  - the frontend build in `TransportManager-be/TransportManager.Api/wwwroot/` (ignored);
  - temporary test databases, deleted by the fixtures;
  - backup copies and test output logs in the system temp folder.

  The development database `transport-manager.db` was not touched.

### Acceptance criteria status

- Two starts leave exactly the three statuses, and an existing status row is not changed: PASS (`ProductionSeedTests`, three status tests, mutation-checked; the existing start-up seed tests pass).
- `GET /api/vehicles` gives `200` to every role with a normal session, an empty `401` to anonymous, and an empty `403` to a restricted session: PASS (`VehicleListTests`).
- Only active vehicles, Serbian plate order, at most 25 per page, a page past the end empty with the total, a page below 1 `400`: PASS (`VehicleListTests`, mutation-checked).
- The agreed fields except `currentDriver`, and `estimatedMileage` = `startingMileage`: PASS (`VehicleListTests` field test, `VehicleServiceTests` mapping test, mutation-checked).
- Warning boundaries (19.11 `none`, 20.11 and 20.12 `expiringSoon`, 21.12 `expired`), absent date `none`, browser date never used: PASS. Evidence: `VehicleServiceTests` with mutations 1–3 and 6, and the frontend test showing the server's verdict against the date.
- `no-store`: PASS (`VehicleListTests`, on every response).
- The side menu shows `Vozila` to an `Administrator`, an `Operator`, and a `Viewer`, and opens `/vozila` with the entry highlighted: PASS in jsdom (`VehiclesPage.test.tsx`, `AppLayout.test.tsx`).
- `/vozila` shows the columns with the status labels, the estimate label, both badges, and `Aktivno`: PASS in jsdom (`VehiclesPage.test.tsx`).
- Narrow screen stubbed: cards shown, no table in the DOM, the plate as heading, the listed values in the middle, no `Aktivno`/`Neaktivno` pill: PASS in jsdom (`VehiclesPage.test.tsx`).

Every criterion is defined at the DOM or API level and is verified there. The look in a real browser (badge colours, card layout, table width) is not part of the criteria. The optional script below shows it.

#### Optional manual check (real browser)

The script adds vehicles directly to the database, because no screen can create one yet. It therefore starts with a backup and ends with a restore.

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. Copy `transport-manager.db` from `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api` into a new folder, for example `C:\Temp\tm-backup-slice04`. Also copy `transport-manager.db-wal` and `transport-manager.db-shm` if they exist.
   Expected: the copies exist.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: a pre-migration backup is logged, then a line starting `Production seed created vehicle statuses` that names `AVAILABLE`, `IN_SERVICE`, and `ON_TRIP`, then listening on `https://localhost:7155`. No Error.
4. In PowerShell, run the following. The app may keep running: the script commits and closes its connection.
   ```powershell
   $OutputEncoding = [System.Text.UTF8Encoding]::new()
   @'
   import sqlite3, datetime
   db = r"C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db"
   t = datetime.date.today()
   d = lambda days: (t + datetime.timedelta(days=days)).isoformat()
   rows = [  # plate, make, model, mileage, registration, inspection, norm, status, active
       ("BG 100-AA", "Volvo", "FH16", 125000, d(10), d(-1), "32.5", "AVAILABLE", 1),
       ("ČA 200-BB", "Iveco", "Daily", 0, d(30), d(31), "30.0", "IN_SERVICE", 1),
       ("LJ 300-CC", "Mercedes", "Actros", 54321, d(0), None, "28.4", "AVAILABLE", 1),
       ("LZ 400-DD", "MAN", "TGX", 9999999, None, None, None, "ON_TRIP", 1),
       ("NS 500-EE", "Scania", "R450", 1000, d(60), None, None, "IN_SERVICE", 1),
       ("AA 001-ZZ", "Neaktivno", "Vozilo", 1, None, None, None, "AVAILABLE", 0)]
   con = sqlite3.connect(db)
   for r in rows:
       con.execute("INSERT INTO Vehicles (RegistrationPlate, Make, Model, StartingMileage, RegistrationExpiresOn, NextInspectionOn, ConsumptionNorm, StatusId, IsActive, Version) VALUES (?, ?, ?, ?, ?, ?, ?, (SELECT Id FROM VehicleStatuses WHERE Code = ?), ?, 1)", r)
   con.commit(); con.close()
   f = lambda days: (t + datetime.timedelta(days=days)).strftime("%d.%m.%Y.")
   print("today+10", f(10), "today-1", f(-1), "today+30", f(30), "today+31", f(31), "today", f(0), "today+60", f(60))
   '@ | python -
   ```
   Expected: one line with the six dates as the page will show them. Keep it for the next steps.
5. In `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`. Open `https://localhost:5173` in a browser window at least 1280 px wide (maximized on a normal monitor), with zoom at 100%.
   Expected: the `Prijava` screen.
6. Sign in as your administrator.
   Expected: the home page, and the side menu shows `Početna`, `Vozači`, `Vozila` under `Glavni meni`.
7. Click `Vozila` in the side menu.
   Expected: heading `Vozila`, `Vozila` highlighted in the menu, and the columns `Registarska oznaka`, `Marka i model`, `Status`, `Kilometraža`, `Normativ potrošnje`, `Registracija ističe`, `Tehnički pregled`, `Stanje`. The rows, in this order:
   - `BG 100-AA`: `Volvo FH16`, `Slobodno`, `125.000 km (procena)`, `32,5 l/100 km`; registration (today+10) with an amber `Uskoro ističe`; inspection (today−1) with a red `Isteklo`; `Aktivno`.
   - `ČA 200-BB`: `Iveco Daily`, `Na servisu`, `0 km (procena)`, `30 l/100 km`; registration (today+30) with `Uskoro ističe`; inspection (today+31) without a badge; `Aktivno`.
   - `LZ 400-DD`: `MAN TGX`, `Na turi`, `9.999.999 km (procena)`, `—`, `—`, `—`, `Aktivno`.
   - `LJ 300-CC`: `Mercedes Actros`, `Slobodno`, `54.321 km (procena)`, `28,4 l/100 km`; registration (today) with `Uskoro ističe`; inspection `—`; `Aktivno`.
   - `NS 500-EE`: `Scania R450`, `Na servisu`, `1.000 km (procena)`, `—`; registration (today+60) without a badge; inspection `—`; `Aktivno`.

   `AA 001-ZZ` does not appear. Below the table: `Prikazano 5 od 5`.
8. Open the browser's developer tools device toolbar (Ctrl+Shift+M in Chrome or Edge) and choose a width of 390 px. Do not reload.
   Expected: no table; five cards with the plates as headings in the same order. Each card shows make and model, then `Status:`, `Kilometraža:`, `Normativ potrošnje:`, `Registracija ističe:`, `Tehnički pregled:` with the same values and badges as in step 7. No `Aktivno` pill and no buttons on any card.
9. Set the device toolbar width to 1280 px.
   Expected: the table from step 7 again.

Restore:

10. Stop the frontend dev server and the backend (Ctrl+C in each terminal).
    Expected: both processes end.
11. Copy the files from `C:\Temp\tm-backup-slice04` back over `transport-manager.db` (and its `-wal`/`-shm`). Delete any `transport-manager.db-wal` or `transport-manager.db-shm` in `TransportManager-be\TransportManager.Api` that was not part of the backup.
    Expected: the database is as before step 3. The next backend start applies the migration again with a new pre-migration backup.

### Scope check

The change stayed inside the slice. Not included:

- the current-driver column and `currentDriver` (Slice 08);
- filters, search, and other sort orders (Slice 11);
- all write actions and `Novo vozilo` (Slices 05–07, 10, 12);
- the plate uniqueness constraint (Slice 05);
- the inactive tooltip and the card's state pill (Slice 10).

Two supporting changes outside the vehicle files, both approved in the preview:

- the shared deactivation helper, now also used by the driver profile;
- the optional time zone on `MutableTimeProvider`.

The approved deviation is AutoMapper for the plain fields (decision 2 above).

### Remaining issues

- In two of the four full frontend runs, one user-list test (a different one each time) timed out at 5 s while the whole run took 144–237 s instead of about 1 minute. The other two runs passed, and the file passes alone. The machine was idle, so the cause is not known and the timeouts are not explained.
- The EF Core tools (10.0.10) are older than the runtime (10.0.16). `dotnet ef` printed a warning; the generated migration is correct. This is a pre-existing environment matter.

### Git state

- Branch `claude/vehicles-and-drivers-view-vehicle-list`, created from `master` at `310c128` (feat(vehicles-and-drivers): edit a driver). HEAD is still `310c128`.
- The working tree contains only the slice changes listed above, uncommitted. No commit, push, or merge was done.

### Handoff

Ready for review-slice.

## Pass 2 - 2026-12-14 - correction

### Implemented

Slice 04 — View the vehicle list. Further display changes the user asked for before the commit (no review existed yet). Display only, no API change:

1. **Operational status as a coloured pill**, by extending the existing `StatusPill` with an optional colour prop (`green`, `grey`, `blue`). Without the prop it behaves exactly as before. `Slobodno` is green, `Na servisu` grey, `Na turi` blue. An unknown code stays a `—` without a pill.
2. **Make and model on two lines**: the make in the normal text colour, weight 600; the model below it, smaller and muted.
3. **Mileage and norm** right-aligned (headings too) with tabular numbers. The number is in the normal text colour, the unit (`km`, `l/100 km`) smaller and muted, and `procena` a small muted line under the mileage. The number formats are unchanged (`125.000`, `32,5`, `30`).
4. **One `Rokovi` column** in place of the two date columns: `Reg. {date}` above `Teh. {date}`, each badge right after its date, `—` for an absent date. The `Reg.`/`Teh.` prefixes are muted.
5. **Empty values (`—`) muted** everywhere on the page.

The cards use the same value styling (status pill, make over model, number and unit, `procena` line, muted `—`). As the user decided, they keep the labelled date lines `Registracija ističe:` and `Tehnički pregled:`, without the `Reg.`/`Teh.` prefix.

The shared table look (header size, borders, pager) is unchanged.

The user also reported that every step of the Pass 1 manual browser check passed in the browser. The one problem was in step 4: piping the script with `| python -` in Windows PowerShell turned `Č` into `?` in the plate. As the user asked, step 4 of Pass 1 now sets `$OutputEncoding = [System.Text.UTF8Encoding]::new()` before the script. This is the only edit to an earlier entry, and it was made at the user's request.

### Decisions

- **Pill colours (user, 2026-12-14).** The preview proposed a separate pill component. The user chose instead to extend `StatusPill` with an optional colour prop, keeping its behaviour when the prop is absent. With `colour`, the pill shows the label of the given state in that colour. The vehicle page passes the status label as both labels and `isActive`.
- **Cards (user, 2026-12-14).** The cards keep their labelled date lines; only the table gets `Rokovi`.
- **Column change (user, 2026-12-14).** Recorded in `docs/DESIGN.md`, section "Vehicles, drivers, and mileage", bullet "Vehicle list": the `Rokovi` column, the `procena` line under the mileage, and that the cards keep separate date lines.

Approved display choices that no document fixes: numeric headings are right-aligned like their numbers; the `Reg.`/`Teh.` prefixes are muted while the date is in the normal colour; an unknown status code is a muted `—` without a pill.

### Changed files

- `TransportManager-fe/src/components/StatusPill.tsx`: the optional `colour` prop and the exported `StatusPillColour` type.
- `TransportManager-fe/src/utils/vehicleDisplay.ts`: `vehicleStatusDisplay` (label and colour) in place of `vehicleStatusLabel`; `formatMileage` and `formatConsumptionNorm` now return only the number, and the page adds the unit and `procena`.
- `TransportManager-fe/src/components/ExpiryDate.tsx`: the optional prefix, the muted `—` (`EmptyValue`, also used by the page), and spaces between the parts so a screen reader reads them apart.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `Rokovi` column, and small components for make and model, the status pill, the number with its unit, and the mileage with `procena`, used by both the row and the card.
- `TransportManager-fe/src/styles/_lists.scss`: the `green`/`grey`/`blue` pill modifiers (green and grey share the active and inactive rules, and blue uses the existing primary colours), right alignment and tabular numbers for `data-table__number`, and the styles for `empty-value`, `vehicle-name`, `quantity`, `deadlines`, and the date prefix.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: see below.
- `docs/DESIGN.md`: the vehicle-list columns, as above.
- `docs/features/vehicles-and-drivers/slices/04-view-vehicle-list.implementation.md`: this entry, and the `$OutputEncoding` line in step 4 of the Pass 1 script.

### Tests added or changed

- `VehiclesPage.test.tsx`:
  - The column test now expects seven headings with `Rokovi`, and row texts such as `125.000 km procena` and `Reg. 20.12.2026. Uskoro ističe Teh. 02.11.2026. Isteklo`.
  - New test "styles the values":
    - each status pill's colour class, and that no status pill uses the state colours;
    - the make and model classes;
    - right-aligned number headings and cells;
    - number, unit, and `procena` classes;
    - the `Reg.`/`Teh.` prefixes;
    - all eight `—` muted, including an unknown status code shown as `—`.
  - The server-warning test reads the `Rokovi` cell.
  - The narrow-screen test now expects:
    - card values with the new texts;
    - the coloured pills, the make and model classes, and the unit and `procena` classes;
    - a muted `—`.

    It also now checks for no *state* pill (`status-pill--active`/`--inactive`) instead of no pill at all, because the card now shows the status pill. The criterion is about the `Aktivno`/`Neaktivno` pill.

### Verification performed

All on the final working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive).

- `npx vitest run src/pages/VehiclesPage.test.tsx src/layouts/AppLayout.test.tsx`: PASS, 49 of 49. A first run from the lower-case `c:\` path failed in the shared setup before any test ran (the known environment problem), and the rerun from `C:\` passed. A run before that had one failure caused by a wrong expected count of `—` in the new test: 5 instead of 8. The test was corrected; the code was not changed.
- `npm run build` (including `check:api`): PASS.
- `npm run lint`: PASS.
- `npm test`: PASS, 708 of 708 in 40 files, 105 s, idle machine, one run.
- Mutations (applied to the working tree, targeted test file run, files restored from byte copies and compared by hash):
  1. `Na turi` shown grey: 2 tests failed.
  2. An absent date's `—` not muted: 3 tests failed.

  Neither survived.
- The `$OutputEncoding` fix, in a fresh `powershell.exe -NoProfile` (5.1) with a harmless `print(ascii("ČA 200-BB"))`: without the line the default is `us-ascii` and Python received `?A 200-BB`; with the line it received `\u010cA 200-BB`. No database was touched.
- Backend: NOT RUN, because no backend file changed in this pass. Pass 1's backend results stand.
- Artifacts: the frontend build in `TransportManager-be/TransportManager.Api/wwwroot/` (ignored), and logs and mutation copies in the system temp folder.

### Acceptance criteria status

- Two starts leave exactly the three statuses; an existing row is kept: PASS (Pass 1; no backend change).
- `GET /api/vehicles` authorization (`200` for each role, empty `401` and `403`): PASS (Pass 1; no backend change).
- Active only, Serbian plate order, 25 per page, past the end empty with total, page below 1 `400`: PASS (Pass 1; no backend change).
- Agreed fields except `currentDriver`, `estimatedMileage` = `startingMileage`: PASS (Pass 1; no backend change).
- Warning boundaries, absent date `none`, browser date never used: PASS. Backend from Pass 1; the frontend test showing the server's verdict passes with the `Rokovi` cell.
- `no-store`: PASS (Pass 1; no backend change).
- `Vozila` in the side menu for each role, opens `/vozila` highlighted: PASS in jsdom (`VehiclesPage.test.tsx`, `AppLayout.test.tsx`, this pass).
- `/vozila` shows the columns with the mapped status labels, the estimate label, both badges, and `Aktivno`: PASS in jsdom (`VehiclesPage.test.tsx`). The two date columns are now the one `Rokovi` column decided by the user. The estimate label is now the `procena` line.
- Narrow screen: cards, no table, plate heading, the listed values, no `Aktivno`/`Neaktivno` pill: PASS in jsdom (`VehiclesPage.test.tsx`).
- Requested display changes 1–5 (colours, weights, alignment, muted parts): classes PASS in jsdom; the real look is NOT VERIFIED until the manual check below.

#### Manual check of the new look (real browser)

The script adds vehicles directly to the database, so it starts with a backup and ends with a restore. `today+N` means the date N days after today, as step 4 prints it.

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. Copy `transport-manager.db` from `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api` into a new empty folder `C:\Temp\tm-backup-slice04-pass2`, together with `transport-manager.db-wal` and `transport-manager.db-shm` if they exist.
   Expected: the copies exist.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: listening on `https://localhost:7155`, no Error. If the database had no vehicle tables yet, the migration and the line `Production seed created vehicle statuses` appear first.
4. In Windows PowerShell, run the Pass 1 step 4 script, which now begins with `$OutputEncoding = [System.Text.UTF8Encoding]::new()`.
   Expected: one line with the six dates.
5. In `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`. Open `https://localhost:5173` in a window at least 1280 px wide at 100% zoom, and sign in as your administrator.
   Expected: the home page.
6. Click `Vozila` in the side menu.
   Expected: seven column headings, `Registarska oznaka`, `Marka i model`, `Status`, `Kilometraža`, `Normativ potrošnje`, `Rokovi`, `Stanje`, in the same small upper-case style as before. `Kilometraža` and `Normativ potrošnje` are aligned right.
7. Look at the `BG 100-AA` row.
   Expected:
   - `Volvo` in dark bold, with `FH16` below it, smaller and grey;
   - a green `Slobodno` pill with a dot;
   - right-aligned `125.000` in dark, a smaller grey `km`, and a small grey `procena` line under them;
   - right-aligned `32,5` in dark with a smaller grey `l/100 km`;
   - in `Rokovi`, first line grey `Reg.`, the today+10 date, an amber `Uskoro ističe`; second line grey `Teh.`, the today−1 date, a red `Isteklo`;
   - a green `Aktivno` pill.
8. Look at the `ČA 200-BB` and `LZ 400-DD` rows.
   Expected:
   - `ČA 200-BB` has a grey `Na servisu` pill, and in `Rokovi` `Teh.` with the today+31 date and no badge.
   - `LZ 400-DD` has a blue `Na turi` pill, a grey `—` under `Normativ potrošnje`, and `Reg. —` and `Teh. —` with grey dashes.
9. Look at the `Kilometraža` column from top to bottom.
   Expected: the numbers line up on their right edge, and `0`, `125.000`, `54.321`, `1.000`, `9.999.999` have digits of equal width. The pager line `Prikazano 5 od 5` looks as before.
10. Open the device toolbar (Ctrl+Shift+M in Chrome or Edge) and choose a width of 390 px. Do not reload.
    Expected: five cards. In the `BG 100-AA` card:
    - `Volvo` in bold with `FH16` below it in grey;
    - `Status:` with the green `Slobodno` pill;
    - `Kilometraža:` with `125.000` and a grey `km`, and `procena` below;
    - `Normativ potrošnje:` with `32,5` and a grey `l/100 km`;
    - `Registracija ističe:` and `Tehnički pregled:` as separate lines with their badges, without `Reg.`/`Teh.`.

    The `LZ 400-DD` card shows a blue `Na turi` and grey dashes. No `Aktivno` pill appears on any card.
11. Set the width to 1280 px.
    Expected: the table from steps 6–9 again.

Restore:

12. Stop the frontend dev server and the backend (Ctrl+C in each terminal).
    Expected: both processes end.
13. Copy the files from `C:\Temp\tm-backup-slice04-pass2` back over the database files. Delete any `transport-manager.db-wal` or `transport-manager.db-shm` in `TransportManager-be\TransportManager.Api` that was not part of the backup.
    Expected: the database is as before step 3.

### Scope check

Only the requested display changes, the design-text update, and the script fix. No API, backend, or data change. The `StatusPill` change is additive: the user and driver lists render the same as before, and their tests pass.

### Remaining issues

- The muted look of inactive rows (`users-table__row--inactive`) does not override the new explicit colours of the make, numbers, and dates. No inactive vehicle can exist in this slice. Slice 10, which first shows inactive vehicles, should check that row's look.
- The look itself is NOT VERIFIED until the manual check above is run.

### Git state

- Branch `claude/vehicles-and-drivers-view-vehicle-list`, base `master`. HEAD `767f148` (the user's commit "docs(agents): map plain fields with AutoMapper and set calculated fields in the service", made after Pass 1 and present on `master` too; it does not touch the slice files).
- The working tree contains only the slice changes of Passes 1 and 2, uncommitted. No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser look is NOT VERIFIED until the manual check above has been run.

## Pass 3 - 2026-12-14 - correction

### Implemented

Slice 04 — View the vehicle list. Two further display changes the user asked for before the commit, display only:

1. The plate in the table is at weight 600 in the normal text colour, like the make, because it identifies the row. The card heading already showed the plate at weight 600.
2. In the cards, the mileage is on one line: `125.000 km` followed by a smaller, muted `(procena)`. The table keeps `procena` as a separate small line under the number.

### Decisions

- Both changes were requested by the user on 2026-12-14. The card's one-line mileage is recorded in `docs/DESIGN.md`, section "Vehicles, drivers, and mileage", bullet "Vehicle list", in the note added in Pass 2.

### Changed files

- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `vehicle-plate` class on the plate cell; `EstimatedMileage` takes `inline` for the card's `(procena)`.
- `TransportManager-fe/src/styles/_lists.scss`: `.vehicle-plate`.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: see below.
- `docs/DESIGN.md`: the card's one-line mileage.
- `docs/features/vehicles-and-drivers/slices/04-view-vehicle-list.implementation.md`: this entry.

### Tests added or changed

- `VehiclesPage.test.tsx`:
  - the "styles the values" test checks the `vehicle-plate` class on all four plates;
  - the narrow-screen test expects `125.000 km (procena)`, the `(procena)` part with the muted unit class, and no separate `procena` line in the card;
  - the table test still expects `125.000 km procena` with the separate line.

### Verification performed

All on the final working tree, from `C:\Projekti\TransportManager\TransportManager-fe`.

- `npx vitest run src/pages/VehiclesPage.test.tsx`: PASS, 13 of 13.
- `npm run build` (including `check:api`): PASS.
- `npm run lint`: PASS.
- `npm test`: PASS, 708 of 708 in 40 files, 105 s, idle machine, one run.
- Mutation: no plate class in the table and the card's mileage back on two lines. Caught by 2 tests ("styles the values" and the narrow-screen test). The file was restored and compared by hash.
- **Correction to Pass 2's mutation evidence.** The Pass 2 mutations were written with Windows PowerShell 5.1 `Get-Content`/`Set-Content`, which read the UTF-8 files as ANSI.
  - In mutation 2 (`—` not muted, in `ExpiryDate.tsx`, which contains `ističe`), this also garbled Serbian letters. One of the "3 failed tests" was caused by that garbling.
  - Rerun with a UTF-8-safe edit: 2 tests failed ("styles the values" and the narrow-screen test), so the mutation is still caught.
  - Mutation 1 edited `vehicleDisplay.ts`, which is plain ASCII, so its result stands.
  - A first try at this pass's mutation had the same artifact and was redone the same way.
- Backend: NOT RUN, because no backend file changed. Pass 1's results stand.

### Acceptance criteria status

Unchanged from Pass 2. Every criterion is PASS (backend from Pass 1, frontend in jsdom in this pass). The real look is NOT VERIFIED until the manual check is run.

#### Manual check: changes to the Pass 2 script

Run the Pass 2 manual check ("Manual check of the new look") with these two steps replaced. Steps 1–6, 8, 9, and 11–13 are unchanged.

7. Look at the `BG 100-AA` row.
   Expected:
   - the plate `BG 100-AA` in dark bold, as bold as `Volvo`;
   - `Volvo` in dark bold, with `FH16` below it, smaller and grey;
   - a green `Slobodno` pill with a dot;
   - right-aligned `125.000` in dark, a smaller grey `km`, and a small grey `procena` line under them;
   - right-aligned `32,5` in dark with a smaller grey `l/100 km`;
   - in `Rokovi`, first line grey `Reg.`, the today+10 date, an amber `Uskoro ističe`; second line grey `Teh.`, the today−1 date, a red `Isteklo`;
   - a green `Aktivno` pill.

   Every plate in the table is bold.
10. Open the device toolbar (Ctrl+Shift+M in Chrome or Edge) and choose a width of 390 px. Do not reload.
    Expected: five cards. In the `BG 100-AA` card:
    - `Volvo` in bold with `FH16` below it in grey;
    - `Status:` with the green `Slobodno` pill;
    - `Kilometraža:` with `125.000` and a grey `km`, followed on the same line by a smaller grey `(procena)`;
    - `Normativ potrošnje:` with `32,5` and a grey `l/100 km`;
    - `Registracija ističe:` and `Tehnički pregled:` as separate lines with their badges, without `Reg.`/`Teh.`.

    The `LZ 400-DD` card shows a blue `Na turi` and grey dashes. No `Aktivno` pill appears on any card.

### Scope check

Only the two requested changes and their design note. No API, backend, or data change.

### Remaining issues

- The inactive-row muting note from Pass 2 also applies to the bold plate (Slice 10).
- The look is NOT VERIFIED until the manual check is run.

### Git state

- Branch `claude/vehicles-and-drivers-view-vehicle-list`, base `master`, HEAD `767f148`.
- The working tree contains only the slice changes of Passes 1–3, uncommitted. No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser look is NOT VERIFIED until the manual check has been run.
