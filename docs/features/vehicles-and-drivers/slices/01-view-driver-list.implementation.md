# Slice 01 — View the driver list: implementation record

## Pass 1 - 2026-11-20 - initial

### Implemented

Slice `01-view-driver-list` ("View the driver list"). Every signed-in user with a normal session (Administrator, Operator, Viewer) can open `/vozaci` from the new `Vozači` link on the home page. The page shows the active drivers from `GET /api/drivers`, sorted by last name, first name, and internal identifier in the Serbian alphabet, 25 per page, with the columns `Prezime i ime`, `Broj telefona`, and `Status`. The driver record, its table, and its migration exist; no driver data is seeded. Drivers are mapped to the API response with AutoMapper.

### Decisions

1. **Format of `deactivatedAt` in the driver's `deactivation` data.** The design named the field but not its format, and no endpoint sent a timestamp before.
   - Alternatives: (a) a UTC instant such as `2026-11-15T13:30:00Z`, stored in UTC like the audit entries, converted to the local date by the browser; (b) the server-local calendar date only, such as `2026-11-15`.
   - Recommendation: (a), because it keeps the exact time available for later history views.
   - User's choice: (a), UTC instant.
   - Recorded in `docs/DESIGN.md`, "Vehicles, drivers, and mileage" → "Vehicle and driver API" (driver and vehicle shapes).
2. **Adding AutoMapper.** The first preview kept the existing hand-written mapping convention. The user pointed out that `AGENTS.md` §3 (backend technology stack) and §10 (mapping) require AutoMapper for ordinary Domain → DTO mapping, and that existing code does not overrule that rule. The user confirmed adding AutoMapper (current version, Community license) and using it for the driver mapping in this slice, without converting existing manual mappings.
   - Version: `17.0.0`, the current release on NuGet (published 2026-11-12), targeting .NET 10. It adds `Microsoft.IdentityModel.JsonWebTokens` 8.14.0 and its companion `Microsoft.IdentityModel.*` 8.14.0 packages; all resolve to the same version, which AutoMapper's license check requires.
   - Recorded in `docs/DESIGN.md`, "Architecture and source code structure" → "Object mapping and the AutoMapper license key".
3. **Where the AutoMapper license key is stored.**
   - Alternatives: (a) app configuration `AutoMapper:LicenseKey` (user secrets in development; server configuration outside the publish files, or the environment variable `AutoMapper__LicenseKey`, in production); (b) only AutoMapper's own environment variable `AUTOMAPPER_LICENSE_KEY`; (c) committed in `appsettings.json`.
   - Recommendation: (a), so the key is visible in the app's configuration and never in Git.
   - User's choice: (a).
   - Recorded in the same `docs/DESIGN.md` subsection as decision 2.

Wording that the design did not fix, approved with the preview: heading `Vozači`; columns `Prezime i ime` (shown as `Prezime Ime`), `Broj telefona`, `Status` with `Aktivan`; an empty phone number is an empty cell; empty list `Nema vozača za prikaz.`; loading `Učitavanje vozača...`; failure `Lista vozača trenutno nije dostupna.`

Derived contract (each element from `docs/DESIGN.md` "Vehicle and driver API"): page shape `items`, `page`, `pageSize` (`25`), `totalCount`, `totalPages`; driver shape without `currentVehicle` (Slice 08); integer `id` (from the design's audit example `{ "Id": 7, … }`); `phoneNumber` and `note` nullable (blank stored as null); `deactivation` null for an active driver; `400` page message reused from the user list.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/TransportManager.Api.csproj` — adds the `AutoMapper` 17.0.0 package reference and a `UserSecretsId` so the license key can be kept in user secrets.
- `TransportManager-be/TransportManager.Api/Domain/Driver.cs` (new) — the driver entity: names, phone, note, `IsActive`, stored deactivation (reason, UTC time, administrator ID and full name), integer `Version`.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IDriverRepository.cs` (new) — reads every driver.
- `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/DriverRepository.cs` (new) — untracked read of the `Drivers` table.
- `TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs` — `Drivers` set, column lengths, `Version` as the concurrency token; the administrator ID is a plain column without a relationship, like `AuditEntry.ActorUserId`.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261120115904_AddDrivers.cs` and `.Designer.cs` (generated) — create the `Drivers` table.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs` (generated) — model snapshot with `Driver`.
- `TransportManager-be/TransportManager.Api/Services/Dtos/DeactivationDto.cs` (new) — `{ reason, deactivatedAt, deactivatedByName }`, shared with vehicles later.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverDto.cs`, `DriverListDto.cs` (new) — the agreed driver and page shapes.
- `TransportManager-be/TransportManager.Api/Services/Mappings/DriverMappingProfile.cs` (new) — AutoMapper profile `Driver` → `DriverDto`; `deactivation` is null for an active driver, and the stored time is marked UTC so it serializes with `Z`.
- `TransportManager-be/TransportManager.Api/Services/ListPaging.cs` (new) — 25-row paging with overflow-safe offset; the user list is unchanged.
- `TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs`, `Services/DriverService.cs` (new) — active filter, Serbian-collation sort with identifier tie-breaker, paging, mapping; the read runs in the busy-retry policy and returns `503 DATABASE_BUSY` when retries run out, as the user list does.
- `TransportManager-be/TransportManager.Api/Controllers/DriversController.cs` (new) — `GET /api/drivers?page=`, fallback normal-session policy, page below 1 is a `400`.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs` — registers the driver repository and service, and AutoMapper with the license key from `AutoMapper:LicenseKey`.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`) — driver, page, and deactivation types and the `/api/drivers` path.
- `TransportManager-fe/src/api/drivers.ts` (new) — `getDrivers` and query keys on the generated types.
- `TransportManager-fe/src/components/Pagination.tsx` (new) — the page navigation, extracted because two lists now use it.
- `TransportManager-fe/src/pages/UsersPage.tsx` — uses `Pagination` instead of its inline copy; same markup and behavior.
- `TransportManager-fe/src/pages/DriversPage.tsx` (new) — the `/vozaci` page; reuses the existing list and table styles, so no SCSS changed.
- `TransportManager-fe/src/App.tsx` — `/vozaci` route inside `NormalSessionRoute`, without a role restriction.
- `TransportManager-fe/src/pages/PrivateHomePage.tsx` — `Vozači` link for every role.

Tests:
- `Tests/TransportManager.Api.Tests/Controllers/DriverListTests.cs` (new)
- `Tests/TransportManager.Api.Tests/Services/DriverServiceTests.cs` (new)
- `Tests/TransportManager.Api.Tests/Services/DriverMappingProfileTests.cs` (new)
- `Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs` — `DriversMigration` constant; comment no longer says "one migration behind".
- `Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs`, `StartupMigrationTests.cs` — expected migration lists include the new migration; the up-to-date case migrates to the new latest migration; the fresh-database case also checks the `Drivers` table.
- `TransportManager-fe/src/pages/DriversPage.test.tsx` (new)

Design record: `docs/DESIGN.md` — decisions 1–3 above.

Implementation record: `docs/features/vehicles-and-drivers/slices/01-view-driver-list.implementation.md` (this file).

### Tests added or changed

- `DriverListTests` (API, real host and SQLite):
  - Administrator, Operator, and Viewer each get `200`.
  - Anonymous gets an empty `401`; a restricted session gets an empty `403`; both carry `no-store`.
  - Only active drivers appear; last names that sort differently in Serbian than by character code (`Lukić`/`Ljubić`, `Novak`/`Njegoš`, `Dzinić`/`Džajić`, `Čolić`/`Ćirić`, caron letters after Z ordinally) and a first-name tie (`Čedomir` before `Ćamil`) are in Serbian order.
  - 30 drivers with the same name come back in identifier order across both pages, without overlap, and page 1 is the same on a second read.
  - 25/26-row page boundary, a page beyond the last, `int.MaxValue`, and an offset that would overflow an `int`; an empty list has `totalPages` `0`.
  - Pages `0` and `-1` return `400` `ValidationProblemDetails` with only the `page` error.
  - Exact page and item field names and values, nullable phone and note, `deactivation` null, the stored `version`.
  - `no-store` on every `200`.
- `DriverServiceTests`: with a repository that returns same-name drivers in reverse identifier order, the service still orders by identifier (SQLite always returns identifier order, so only this test can detect a missing tie-breaker).
- `DriverMappingProfileTests`: AutoMapper configuration is valid; an active driver maps every field with `deactivation` null; an inactive driver maps its deactivation, and the time serializes as `2026-11-15T13:30:00Z` (no endpoint can produce an inactive driver yet).
- Migration tests: updated expectations as listed above; behavior assertions unchanged.
- `DriversPage.test.tsx` (`renderApp`): the page shows the list for each role; the home link exists and opens the page for each role; column headings and cell text (`Prezime Ime`, phone, `Aktivan`, note not shown); the first request sends `page: 1`; page navigation requests page 2 and disables the buttons at the ends; no navigation for one page; empty-list text without a table; server failure alert.

### Verification performed

All on the final working tree, branch `claude/vehicles-and-drivers-view-driver-list`.

- `dotnet build TransportManager.sln` — PASS, 0 warnings (rerun after the last change, the removal of a byte-order mark the tooling added to the `.csproj`).
- `dotnet format TransportManager.sln --verify-no-changes` — PASS (rerun after the last change).
- `dotnet test TransportManager.sln` — PASS, 672 of 672. Before the test expectations were updated, the same run showed exactly the five migration-list failures, all on the expected migration names.
- `npm run generate:api` — PASS; then `check:api` — PASS (rerun after the last change).
- `npm run build` — PASS. `npm run lint` — PASS. `npm test` from `C:\Projekti\TransportManager\TransportManager-fe` — PASS, 20 files, 412 tests.
- Mutations (each applied to production code, targeted tests run, file restored and SHA-256 compared — all restored identically):
  - `[AllowAnonymous]` on `DriversController` — caught by the anonymous `401` and restricted `403` tests.
  - Ordinal instead of `sr-Latn-RS` comparer — caught by the Serbian-order test.
  - Active filter removed — caught by the Serbian-order, paging, and empty-list tests.
  - Identifier tie-breaker removed — caught by `DriverServiceTests`.
- AutoMapper license probe (temporary test, deleted): without a key, AutoMapper logs one `Warning` in category `LuckyPennySoftware.AutoMapper.License` on the first mapping, not at start-up or when the mapper is created. Migration tests and local commands never map, and all of them pass.
- Repeated full-suite runs — NOT RUN: only expectation lists in shared fixtures changed, not setup, cleanup, or timing (stated in the approved preview).
- Artifacts: build outputs, `TransportManager-be/TransportManager.Api/openapi/` (ignored), the frontend build in `TransportManager-be/TransportManager.Api/wwwroot/` (ignored), temporary test databases (deleted by the test fixtures), and a NuGet download of AutoMapper 17.0.0 into the session scratchpad for reading its README.

### Acceptance criteria status

- `200` for Administrator, Operator, Viewer with a normal session — PASS (`DriverListTests.Every_role_with_a_normal_session_gets_the_list`).
- Anonymous empty `401`; restricted session empty `403` — PASS (two `DriverListTests`, mutation-checked).
- Default only active, Serbian order with first-name and identifier tie-breakers — PASS (`Default_view_has_only_active_drivers_in_serbian_alphabetical_order`, mutation-checked).
- Same-name drivers keep a stable order across pages — PASS (`Drivers_with_the_same_name_keep_identifier_order_across_pages`, `DriverServiceTests`, mutation-checked).
- At most 25 rows; beyond the last `200` with an empty list and the total; below 1 `400` `ValidationProblemDetails` — PASS (paging and page-below-one tests).
- Item fields `id`, `firstName`, `lastName`, `phoneNumber`, `note`, `isActive`, `deactivation` (null when active), `version` — PASS (`Each_item_has_exactly_the_agreed_driver_fields`, `Item_carries_the_stored_version`).
- `Cache-Control: no-store` and `Pragma: no-cache` — PASS (asserted on every response in `DriverListTests`).
- `/vozaci` shows the list to every role and the home link is visible to every role — PASS in jsdom (`DriversPage.test.tsx`); NOT VERIFIED in a real browser until the manual script below is run.

#### Manual test script (real browser)

Database backup first; the script changes data.

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, copy `transport-manager.db` and, if they exist, `transport-manager.db-wal` and `transport-manager.db-shm` into a new folder, for example `C:\Temp\tm-backup-slice01`.
   Expected: the copies exist.
3. Start the backend: `dotnet run --project TransportManager-be/TransportManager.Api` from `C:\Projekti\TransportManager`.
   Expected: the log shows a pre-migration backup written into `pre-migration-backups` and then the app listening on `https://localhost:7155`; no Error.
4. Add test drivers (the app may keep running; the script commits and closes its connection itself). In PowerShell, run:
   ```powershell
   @'
   import sqlite3
   db = r"C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db"
   active = [("Ana", "Lukić", "064 111 2233", None), ("Ana", "Ljubić", None, None),
             ("Ana", "Čolić", None, None), ("Ana", "Ćirić", None, None),
             ("Marko", "Marković", "064/123-4567", "Vozi noću."), ("Marko", "Marković", None, None)]
   active += [("Vozač", f"Test{n:02}", None, None) for n in range(1, 23)]
   con = sqlite3.connect(db)
   con.executemany("INSERT INTO Drivers (FirstName, LastName, PhoneNumber, Note, IsActive, Version) VALUES (?, ?, ?, ?, 1, 1)", active)
   con.execute("INSERT INTO Drivers (FirstName, LastName, IsActive, DeactivationReason, DeactivatedAtUtc, DeactivatedByUserId, DeactivatedByName, Version) VALUES ('Neaktivan', 'Aaković', 0, 'Test', '2026-11-15 13:30:00', 'test', 'Petar Jović', 2)")
   con.commit()
   con.close()
   print("ok")
   '@ | python -
   ```
   Expected: `ok` (28 active drivers and 1 inactive one).
5. Start the frontend: `npm run dev` in `C:\Projekti\TransportManager\TransportManager-fe`, and open `https://localhost:5173` in the browser.
   Expected: the `Prijava` screen.
6. Sign in as your administrator (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected: the home page `Dobro došli, …` with the links `Promeni lozinku`, `Vozači`, and `Korisnici`.
7. Click `Vozači`.
   Expected: heading `Vozači`; columns `Prezime i ime`, `Broj telefona`, `Status`; first rows `Čolić Ana`, `Ćirić Ana`, `Lukić Ana` (`064 111 2233`), `Ljubić Ana`, `Marković Marko` (`064/123-4567`), `Marković Marko` (empty phone), then `Test01 Vozač` … `Test19 Vozač`; every status `Aktivan`; no `Aaković`; `Vozi noću.` does not appear; `Strana 1 od 2`, `Prethodna` disabled.
8. Click `Sledeća`.
   Expected: `Test20 Vozač`, `Test21 Vozač`, `Test22 Vozač`; `Strana 2 od 2`; `Sledeća` disabled.
9. Click `Prethodna`.
   Expected: page 1 as in step 7, the two `Marković Marko` rows in the same order (phone first).
10. Narrow the browser window to phone width (or use the browser's device toolbar).
    Expected: the table scrolls sideways inside its area; the page itself does not scroll sideways.
11. Click the browser's Back button until the home page is shown, then open `Korisnici`.
    Expected: `Aktivnih naloga: N`. Continue only if N is at most 4 (two accounts are created next); otherwise use existing Operator and Viewer accounts in steps 12–17 and skip their creation.
12. Click `Novi korisnik`, fill `Korisničko ime` `slice01op`, `Ime` `Test`, `Prezime` `Operater`, `Uloga` `Operater`, click `Sačuvaj`.
    Expected: the `Privremena lozinka` dialog; note the password and click `Lozinka je kopirana, zatvori`.
13. Repeat step 12 with `slice01pos` and `Uloga` `Posmatrač`.
    Expected: a second temporary password.
14. Click `Odjavi se`, then sign in as `slice01op` with its temporary password.
    Expected: the `Promena lozinke je obavezna` screen.
15. Type `https://localhost:5173/vozaci` in the address bar and press Enter (a typed URL, full reload).
    Expected: still `Promena lozinke je obavezna`; no driver list.
16. Enter a new password in `Nova lozinka` and `Potvrda nove lozinke` (at least 8 characters with upper case, lower case, digit, and symbol) and click `Promeni lozinku`.
    Expected: the home page with `Vozači` (and no `Korisnici`).
17. Click `Vozači`.
    Expected: the same list as in step 7.
18. Click `Odjavi se` and repeat steps 14–17 with `slice01pos`.
    Expected: the same results for the Viewer.
19. Type `https://localhost:5173/vozaci` after `Odjavi se` (signed out).
    Expected: the `Prijava` screen.

Restore:
20. Stop the backend (Ctrl+C) and the frontend dev server (Ctrl+C).
    Expected: both processes end.
21. Copy the backed-up files from `C:\Temp\tm-backup-slice01` back over `transport-manager.db` (and its `-wal`/`-shm`), and delete any `transport-manager.db-wal` or `transport-manager.db-shm` in `TransportManager-be\TransportManager.Api` that was not part of the backup.
    Expected: the database is in its pre-test state, without the `Drivers` table and the two test accounts. The next start applies the migration again and writes another pre-migration backup; the file from step 3 stays in `pre-migration-backups` and may be deleted by hand.

### Scope check

The change stayed inside the slice. Approved additions: AutoMapper and its configuration (user decision), the shared `Pagination` component, and the `ListPaging` helper. Left out as planned: the `Vozilo` column and `currentVehicle` (Slice 08), filters, search, and other sort orders (Slice 14), every write action, the `Neaktivan` tooltip, export and printing.

Candidates for a separate refactor to AutoMapper (not converted here, as the user instructed):
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs` `ReadUsersAsync` — `ApplicationUser` → `UserListItemDto`; also uses the role from `GetRolesAsync` and the current time for `IsLockedOut`.
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs` `ToUserDto` — `ApplicationUser` → `UserDto`; also uses the role passed in.
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs` `ToSession` — user → `CurrentSessionDto`; also uses session lifetime values.
Each combines the entity with other sources, so the refactor should decide per mapping whether it qualifies for the manual-mapping exception in `AGENTS.md` §10.

### Remaining issues

- The real-browser part of the last criterion is NOT VERIFIED until the manual script is run.
- Without a license key, the first driver read logs one AutoMapper license Warning (also into the daily log files). It disappears once the key is stored with `dotnet user-secrets set "AutoMapper:LicenseKey" "<key>"` in `TransportManager-be/TransportManager.Api`. Test hosts run in the Development environment, so a key in your user secrets is also loaded by the test hosts; that does not change test results.

### Git state

- Branch: `claude/vehicles-and-drivers-view-driver-list`, based on `master` at `2dab8ecc185b0e32cead4dd0a381985bedf75798`; HEAD is the same commit (nothing committed).
- The working tree contains only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser check is an environmental limitation reported above, with a manual script; no known defect is hidden behind it.

## Pass 2 - 2026-11-20 - correction of the manual test script

### Contract

User report from the manual test: names with `č`, `ć`, `š`, `đ` were shown as `?` (for example `?iri? Ana`, `?oli? Ana`, `Luki? Ana`), while the page's own Serbian text was correct. The order seen therefore did not verify Serbian sorting. All other steps passed. The defect is in step 4 of the Pass 1 manual script, not in the application: Windows PowerShell 5.1 sends text piped to a native program (`python`) in its output encoding, ASCII by default, which turns every non-ASCII letter into `?` before Python reads the script.

### Fix

Step 4 is replaced by the version below. The script text is pure ASCII: every Serbian letter is a Python `\u` escape (`\u010c` Č, `\u010d` č, `\u0106` Ć, `\u0107` ć), so the console encoding cannot change it. The script reads the inserted active drivers back and prints `ok` only if they equal the intended names; otherwise it prints `NAMES STORED WRONG`. No application code or automated test changed, so no failing automated test was written for this defect.

4. Add test drivers (the app may keep running; the script commits and closes its connection itself). In PowerShell, run:
   ```powershell
   @'
   import sqlite3
   db = r"C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db"
   active = [("Ana", "Luki\u0107", "064 111 2233", None), ("Ana", "Ljubi\u0107", None, None),
             ("Ana", "\u010coli\u0107", None, None), ("Ana", "\u0106iri\u0107", None, None),
             ("Marko", "Markovi\u0107", "064/123-4567", "Vozi no\u0107u."), ("Marko", "Markovi\u0107", None, None)]
   active += [("Voza\u010d", f"Test{n:02}", None, None) for n in range(1, 23)]
   con = sqlite3.connect(db)
   con.executemany("INSERT INTO Drivers (FirstName, LastName, PhoneNumber, Note, IsActive, Version) VALUES (?, ?, ?, ?, 1, 1)", active)
   con.execute("INSERT INTO Drivers (FirstName, LastName, IsActive, DeactivationReason, DeactivatedAtUtc, DeactivatedByUserId, DeactivatedByName, Version) VALUES ('Neaktivan', ?, 0, 'Test', '2026-11-15 13:30:00', 'test', ?, 2)", ("Aakovi\u0107", "Petar Jovi\u0107"))
   con.commit()
   stored = con.execute("SELECT FirstName, LastName, PhoneNumber, Note FROM Drivers WHERE IsActive = 1 ORDER BY Id").fetchall()
   con.close()
   print("ok" if stored == active else "NAMES STORED WRONG")
   '@ | python -
   ```
   Expected: `ok` (28 active drivers and 1 inactive one, names stored with their Serbian letters). The check assumes the `Drivers` table was empty before, which holds after the restore below.

### Steps to rerun

1. Stop the backend and the frontend dev server (Ctrl+C in each terminal).
   Expected: both processes end.
2. Restore the backup as in Pass 1 step 21: copy the files from `C:\Temp\tm-backup-slice01` over `transport-manager.db` (and its `-wal`/`-shm`), and delete any `transport-manager.db-wal` or `transport-manager.db-shm` that was not part of the backup.
   Expected: the drivers with `?` and the accounts `slice01op` and `slice01pos` are gone. Keep the backup folder; it is still the pre-test state, so Pass 1 steps 1–2 are not repeated.
3. Pass 1 step 3 (start the backend).
   Expected: as in Pass 1; the migration is applied again.
4. The corrected step 4 above.
   Expected: `ok`.
5. Pass 1 steps 5–9 (frontend, administrator sign-in, `Vozači`, `Sledeća`, `Prethodna`).
   Expected: as in Pass 1; on page 1 the names read `Čolić Ana`, `Ćirić Ana`, `Lukić Ana`, `Ljubić Ana`, `Marković Marko`, `Marković Marko`, `Test01 Vozač` …, in this order.
6. Pass 1 steps 20–21 (stop both processes, restore the backup).
   Expected: the database is in its pre-test state.

Pass 1 steps 10–19 are not repeated: they check layout, role access, the restricted session, and sign-out, none of which depends on the letters in the names, and they passed.

### Verification performed

- The corrected script ran against a scratch database with the `Drivers` table definition copied read-only from the development database: it printed `ok`, and the stored bytes are UTF-8 Serbian letters (for example `Čolić` stored as `C48C6F6C69C487`), including the note `Vozi noću.` and `Petar Jović`. The scratch database was deleted.
- The original `?` was not reproduced in this session, because the agent's PowerShell host sends UTF-8 to native programs; the fix does not depend on that, because the corrected script contains no non-ASCII character.
- Builds, automated tests, lint, and mutations were not repeated: no code, test, or configuration changed in this pass.

### Acceptance criteria status

- `200` for Administrator, Operator, Viewer with a normal session — PASS (unchanged from Pass 1).
- Anonymous empty `401`; restricted session empty `403` — PASS (unchanged).
- Default only active, Serbian order with first-name and identifier tie-breakers — PASS in automated tests (unchanged); the real-browser display of the Serbian names and order is NOT VERIFIED until the rerun above.
- Same-name drivers keep a stable order across pages — PASS (unchanged).
- At most 25 rows; beyond the last `200` with an empty list and the total; below 1 `400` — PASS (unchanged).
- Item fields — PASS (unchanged).
- `Cache-Control: no-store` and `Pragma: no-cache` — PASS (unchanged).
- `/vozaci` shows the list to every role and the home link is visible to every role — PASS in jsdom and in the real browser (user's manual run of Pass 1 steps 10–19).

Addressed finding: test data with Serbian letters stored as `?` by the manual script — fixed in the script; confirmation pending the user's rerun.

### Changed files

- `docs/features/vehicles-and-drivers/slices/01-view-driver-list.implementation.md` — this entry.

### Git state

- Branch `claude/vehicles-and-drivers-view-driver-list`, HEAD `2dab8ecc185b0e32cead4dd0a381985bedf75798`; nothing committed. The working tree differs from Pass 1 only by this entry.

### Handoff

Ready for review-slice after the rerun; the slice needs a review that includes this pass.

## Pass 2 addendum - 2026-11-20 - manual rerun result

The user reran the steps listed in Pass 2 with the corrected script; every step passed. Serbian letters display correctly, and page 1 shows 25 rows in the order `Čolić`, `Ćirić`, `Lukić`, `Ljubić`, `Marković Marko` twice, then `Test01`–`Test19`. The `?` in the first run came from the test-data insertion, not from the application.

Updated status: the real-browser display of Serbian names and order is now PASS. Every acceptance criterion is PASS; nothing remains NOT VERIFIED.

Handoff: Ready for review-slice.
