# Slice 08 — Assign or remove a vehicle's driver: implementation record

## Pass 1 - 2026-12-16 - initial

### Implemented

Slice 08 — Assign or remove a vehicle's driver.

- **Data.** The vehicle stores its current driver in the nullable column `Vehicles.CurrentDriverId`, a foreign key to `Drivers` that blocks deleting a driver who is still assigned. A unique index on the column (SQLite treats empty values as different) guarantees that one driver is on at most one vehicle, also when two saves race.
- **API.**
  - `PUT /api/vehicles/{id}/driver` with `driverId` (`null` or missing removes the driver) and `version` (required), protected by `OperatorOrAdministrator` and the anti-forgery check.
  - Checks in order: vehicle exists (`404` `VEHICLE_NOT_FOUND`), version current (`409` `VEHICLE_VERSION_CONFLICT`), driver exists (`404` `DRIVER_NOT_FOUND`), driver not on another vehicle (`400` `DRIVER_ALREADY_ASSIGNED`, `Vozač je već dodeljen vozilu {plate}.`).
  - A unique-index violation from a race is turned into the same `DRIVER_ALREADY_ASSIGNED` reply, naming the vehicle that won.
  - Re-choosing the current driver, or removing from a vehicle without one, returns `200` with the unchanged vehicle: same version, no audit entry. The service compares the old and new driver in code.
  - Otherwise the version rises by 1 and one `VehicleDriverChanged` entry records `{"CurrentDriver":{"Old":…,"New":…}}`. Each side is `{"Id":…,"Name":"Prezime Ime"}` as of that moment, or `null`. The change and the entry are saved in one transaction inside the busy retry policy.
  - The chosen driver is read without change tracking and only the foreign key is set. This keeps the database layer from moving a driver off another vehicle on its own.
  - `GET /api/drivers/assignable?vehicleId=` (normal-session policy) returns a plain JSON list of driver records. It holds drivers without a vehicle plus the given vehicle's own driver, sorted by last name, first name, identifier with Serbian sorting rules. An unknown `vehicleId` returns `404` `VEHICLE_NOT_FOUND`. Without `vehicleId` it returns only drivers without a vehicle.
  - The vehicle record gains `currentDriver` (`{ id, firstName, lastName }` or `null`); the driver record gains `currentVehicle` (`{ id, plate }` or `null`).
- **Vehicle list.** A `Vozač` column after `Status` and a `Vozač` line on the card show `Prezime Ime` or `—`. The `Još` menu on a row and a card holds `Dodeli vozača` after `Promeni status`; a Viewer still sees no `Još`.
- **Dialog `Dodela vozača`.** A centred dialog with the user-cog icon shows `Registarska oznaka`, `Trenutni vozač`, the `Vozač` dropdown (first option `— bez vozača —`, then `Prezime Ime`), and the hint `Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.`
  - While the list loads, `Učitavanje vozača...` shows and the dropdown is disabled. When the list cannot load, `Lista vozača trenutno nije dostupna.` shows.
  - After a real change the row or card updates in place from the reply, the driver list is marked stale, and the pop-up `Vozač vozila {plate} je promenjen.` or `Vozač je uklonjen sa vozila {plate}.` appears once. When the reply keeps the sent version, the dialog closes without a pop-up.
  - On `DRIVER_ALREADY_ASSIGNED` the dialog shows the message, stays open, and reloads the list; if the chosen driver is no longer offered, the choice falls back to the vehicle's current driver.
  - After `409` the dialog reloads the vehicle, resets the choice, and reloads the list. The shared vehicle failure handling applies; an unknown outcome marks both the vehicle and the driver list stale.
- **Driver list.** A `Vozilo` column after `Broj telefona` and a `Vozilo` line on the card show the plate or `—`.
- **Cross-list staleness.** A successful driver edit now marks the vehicle list stale.

### Decisions

1. **Shape of the `GET /api/drivers/assignable` reply.**
   - Question: the design named the endpoint but not whether the reply is a plain list or an object with `items` like the paged lists.
   - Options offered: a plain JSON list of driver records (recommended, because the picker has no paging); an object with `items`.
   - User's choice: plain list.
   - Recorded in `docs/DESIGN.md`, "Driver picker", the "Data comes from…" bullet.
2. **The call without `vehicleId`.**
   - Question: the slice placed the call without `vehicleId` in Slice 09, but the same endpoint must still answer it now, and an unplanned answer would be a public contract.
   - Options offered: build it now, returning only drivers without a vehicle (recommended); reject it until Slice 09.
   - User's choice: build it now. The user also asked to update Slice 09 so it no longer lists that criterion as its own work.
   - Recorded in `docs/DESIGN.md`, "Driver picker", the "Without `vehicleId`…" bullet, and in `docs/features/vehicles-and-drivers/slices/09-choose-driver-when-creating-vehicle.md`.
3. **Addition at approval.** The user approved the preview and asked for a permanent rollback test: the audit insert fails after the driver and version are written; the reply is `500` `UNEXPECTED_ERROR`, the vehicle keeps its old driver and version, and no entry exists. The matching mutation (vehicle saved even when the audit insert fails) was added to the mutation list. Done, see below.

Behaviour choices approved in the preview:
- The dialog's layout, texts, and focus follow the `Promena statusa vozila` dialog. Focus starts on `Otkaži` while the list loads and moves to the dropdown when it has loaded, if focus is still on `Otkaži`.
- The `user-round-cog` icon is on the menu item and in the dialog's icon circle.
- The plate in the driver list is plain text, not a link (there is no vehicle detail page).

Deviations found after the preview, reported here for the review:
- While the list loads, `Sačuvaj` stays enabled (as previewed); the dropdown shows only the vehicle's own driver, so the sent value matches the shown one.
- While walking the manual script, a defect appeared: a background reload of the list when the window regained focus could remove the chosen option, so the shown and sent values could differ. Fix: the picker list does not reload on window focus, the vehicle's own driver is always offered, and the shown and sent values are kept in step. Covered by a test that was checked by mutation.
- The vehicle list is marked stale after every successful driver edit, not only after a name change, because the edit reply does not tell what changed.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Domain/Vehicle.cs`: `CurrentDriverId` and `CurrentDriver`.
- `TransportManager-be/TransportManager.Api/Domain/Driver.cs`: `CurrentVehicle`, the reverse link for the driver list.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: the operation `VehicleDriverChanged`.
- `TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs`: the one-to-one link, the unique index, and the delete restriction.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261216092816_AddVehicleCurrentDriver.cs` and `.Designer.cs` (new, generated by `dotnet ef migrations add`): the column, index, and foreign key.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs` (generated): the updated model.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs`: reads include the current driver; new `FindByCurrentDriverAsync` finds the vehicle that holds a driver.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IDriverRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/DriverRepository.cs`: reads include the current vehicle.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleCurrentDriverDto.cs` (new), `TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverCurrentVehicleDto.cs` (new), `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/AssignVehicleDriverRequestDto.cs` (new): the two nested shapes and the request.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/VehicleDto.cs` and `TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverDto.cs`: the new fields `currentDriver` and `currentVehicle`.
- `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs` and `TransportManager-be/TransportManager.Api/Services/Mappings/DriverMappingProfile.cs`: maps for the nested shapes (`plate` from the registration plate).
- `TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs` and `TransportManager-be/TransportManager.Api/Services/VehicleService.cs`: `AssignDriverAsync` with the check order, the no-op, the audit entry, the index safeguard, and the busy retry.
- `TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs` and `TransportManager-be/TransportManager.Api/Services/DriverService.cs`: `GetAssignableDriversAsync`.
- `TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs`: `PUT /api/vehicles/{id}/driver`.
- `TransportManager-be/TransportManager.Api/Controllers/DriversController.cs`: `GET /api/drivers/assignable`.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`): the new endpoints and fields.
- `TransportManager-fe/src/api/vehicles.ts`: `assignVehicleDriver` and its request type.
- `TransportManager-fe/src/api/drivers.ts`: `getAssignableDrivers` and its query key.
- `TransportManager-fe/src/components/AssignVehicleDriverDialog.tsx` (new): the dialog.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `Vozač` column and card line, the menu item, and the dialog.
- `TransportManager-fe/src/pages/DriversPage.tsx`: the `Vozilo` column and card line.
- `TransportManager-fe/src/components/EditDriverDialog.tsx`: marks the vehicle list stale after a successful save.

Documents:
- `docs/DESIGN.md`: decisions 1 and 2 above.
- `docs/features/vehicles-and-drivers/slices/09-choose-driver-when-creating-vehicle.md`: the list without `vehicleId` is no longer Slice 09's own work (user request).
- This implementation record (new).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/VehicleDriverAssignmentTests.cs` (new, 20 test methods, two of them with several cases):
  - Operator and Administrator assign, replace, and remove; versions rise by 1 each time; three entries with the exact `CurrentDriver` content; the replaced driver is free and no other vehicle changes; the driver list shows the plate.
  - Viewer and a restricted session get `403`; no session `401`; missing anti-forgery token `400`.
  - `DRIVER_ALREADY_ASSIGNED` naming `BG 253-KL`, nothing changed, the driver not moved, and no database error logged.
  - Two concurrent assignments of one driver, held at the same point by a barrier: one `200`, one `DRIVER_ALREADY_ASSIGNED`.
  - Unknown vehicle and unknown driver `404`; a stale version `409` before the driver checks and before the no-op rule; an unknown vehicle is reported before everything else.
  - Both no-op cases (`null` and a missing `driverId`), and re-choosing the current driver: `200`, same version, no entry. A missing `driverId` on a vehicle with a driver removes it. A missing version is a field error.
  - The audit name stays as it was after a rename.
  - Exhausted busy retries give `503` and commit nothing.
  - Rollback: a SQLite trigger rejects the audit insert only after the new driver and version are written. The reply is `500` `UNEXPECTED_ERROR`, the vehicle keeps its old driver and version, and no entry exists.
- `Tests/TransportManager.Api.Tests/Controllers/AssignableDriversTests.cs` (new, 6 tests): Serbian order (`Cvetković` before `Čolić` before `Ćirić`, equal names by identifier), the vehicle's own driver included, drivers on other vehicles excluded, the plain list and exact fields; without `vehicleId` and for a vehicle without a driver only free drivers; unknown vehicle `404`; no session `401`; restricted session `403`.
- `Tests/TransportManager.Api.Tests/Services/VehicleDriverAssignmentIndexTests.cs` (new, 1 test): the check for a driver on another vehicle is made to miss once, so only the unique index can stop the save; the reply is still `DRIVER_ALREADY_ASSIGNED` and nothing changes.
- Existing backend tests updated for the new fields and migration: `DriverCreateTests.cs`, `DriverListTests.cs`, `DriverUpdateTests.cs`, `VehicleCreateTests.cs`, `VehicleListTests.cs` (exact field lists and `null` values), `DriverMappingProfileTests.cs`, `VehicleServiceTests.cs`, `VehicleUpdatePlateIndexTests.cs` (test doubles gained the new repository method), `DatabaseMigrationTests.cs`, `MigrationTestDatabase.cs`, `StartupMigrationTests.cs` (the new latest migration), all under `Tests/TransportManager.Api.Tests/`.
- `TransportManager-fe/src/components/AssignVehicleDriverDialog.test.tsx` (new, 15 tests): the dialog's look, options, hint, and focus; the loading state; assign, replace, and remove with the request body, anti-forgery header, in-place update, driver list marked stale, and the right pop-up; both no-op cases without a pop-up and without marking stale; `DRIVER_ALREADY_ASSIGNED` with the reload, the fallback, and the next save using the right version; a still-offered choice is kept; the `409` reload; no reload on window focus; unknown outcome; other failures; a failed list load; the card path.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx` and `TransportManager-fe/src/pages/DriversPage.test.tsx`: the new columns and card lines; the menu lists `Promeni status` and `Dodeli vozača`.
- `TransportManager-fe/src/components/EditDriverDialog.test.tsx`: a new test that a successful save marks the vehicle list stale and a failed one does not.
- Test data gained `currentDriver: null` or `currentVehicle: null` in `TransportManager-fe/src/components/ChangeVehicleStatusDialog.test.tsx`, `CreateVehicleDialog.test.tsx`, `EditVehicleDialog.test.tsx`, `CreateDriverDialog.test.tsx`, and `EditDriverDialog.test.tsx`.

### Verification performed

All in the repository working tree. The backend checks ran on the final backend code; the last change after them was frontend-only (the dialog fix), and the frontend checks ran after it.

- `dotnet build TransportManager.sln`: **PASS**, 0 warnings, 0 errors.
- `dotnet test TransportManager.sln`: **PASS**, 961 passed, 0 failed.
- `dotnet format TransportManager.sln --verify-no-changes`: **FAIL**, exit 2, a line-ending complaint in `TransportManager-be/TransportManager.Api/Services/Mappings/VehicleMappingProfile.cs` (a line break before a comment). The same complaint appears on a clean copy of `master` (from `git archive`) at the matching lines, so it is not caused by this slice; it comes from the local setup (no `.editorconfig`, repository line endings LF). Not fixed; see Remaining issues.
- `npm run generate:api`: run after the controller changes and again at the end; output unchanged.
- `npm run lint`: **PASS**.
- `npm run build` (includes `check:api`): **PASS**.
- `npm test` (run alone, from `C:\`): **PASS**, 45 files, 850 tests, 95 s.
- Repeated runs (concurrency and a shared database): the new assignment and picker tests ran 10 times in a row, all passed, 15–17 s each.
- Backend mutations. Each was applied, the targeted tests run, then the file restored and checked by hash. All were caught:
  - the unique-index safeguard catch removed;
  - the no-op comparison removed;
  - the version check moved after the driver checks;
  - the vehicle saved even when the audit insert fails (caught by the rollback test);
  - the policy attribute removed;
  - the picker drops the vehicle's own driver;
  - the picker keeps drivers on other vehicles;
  - ordinal instead of Serbian sorting;
  - an unknown `vehicleId` not checked;
  - the chosen driver read with tracking, which moves it off its old vehicle;
  - the check for a driver on another vehicle removed (caught after adding the assertion that no database error is logged; before that the unique index hid it).
  - Removing the unique index from the migration cannot be tested that way: the database layer recreates it when it rebuilds the table. Instead, the index was dropped with SQL inside the safeguard test; the test failed as expected, and the file was restored and compared.
- Frontend mutations, all caught: a pop-up after a no-op; driver list not marked stale; wrong pop-up text; picker not reloaded after `DRIVER_ALREADY_ASSIGNED`; vehicle list not marked stale after a driver edit; `Dodeli vozača` missing; picker reloads on window focus; no fallback choice; shown and sent values not kept in step.
- Artifacts: builds rewrote ignored outputs (`bin/`, `obj/`, `openapi/`, `TransportManager-be/TransportManager.Api/wwwroot/`) and test logs. Test databases are temporary and deleted. The `master` copy used for the format check and the mutation scripts were outside the repository; the copy was deleted.

### Acceptance criteria status

1. Operator and Administrator assign, replace, and remove; each raises the version by 1 and writes one entry; a Viewer gets `403`: **PASS** (integration tests).
2. A driver on `BG 253-KL` assigned elsewhere returns `400` `DRIVER_ALREADY_ASSIGNED` — `Vozač je već dodeljen vozilu BG 253-KL.`, changes nothing, never moves the driver: **PASS** (integration test and the tracking mutation).
3. Two concurrent assignments: one succeeds, the other gets `DRIVER_ALREADY_ASSIGNED`, not `500`: **PASS** (barrier test, 10 repeated runs, and the index safeguard test).
4. Unknown vehicle `404`, unknown driver `404`, stale version `409` also for a would-be no-op: **PASS** (integration tests, including the order).
5. Both no-op cases return `200` with the same version and no entry; no pop-up in the UI: **PASS** (integration and dialog tests).
6. The audit reference keeps the name as it was: **PASS** (integration test with a rename).
7. The list with `vehicleId` holds free drivers plus the vehicle's own driver in the agreed order, without drivers on other vehicles; an unknown `vehicleId` returns `404`: **PASS** (integration tests, mutation-checked).
8. Both lists show the assignment in the table and on cards; the driver list shows the new plate once read again: **PASS** in tests (page tests, API test). Real browser: **NOT VERIFIED** until the manual script runs.
9. `Dodeli vozača` is in the `Još` menu on a row and a card: **PASS** in jsdom. Real browser: **NOT VERIFIED** until the manual script runs.
10. The pop-ups after an assignment or replacement and after a removal: **PASS** in jsdom.
- The vehicle table with the new `Vozač` column fits a 1536 px window with the side menu open: **NOT VERIFIED**; tests cannot measure layout.

#### Manual test script (real browser)

It changes data, so it starts with a backup and ends with a restore. The development database likely has no vehicles and no drivers (the Slice 07 data was restored away); step 5 checks this. Accounts: `bojana@gmail.com` (Administrator), `dejan.jovelic@gmail.com` (Operator), `maja@gmail.com` (Viewer).

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: no process listens on https://localhost:7155.
2. In PowerShell, in `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `New-Item -ItemType Directory -Force C:\Temp\tm-backup-slice08; Copy-Item transport-manager.db* C:\Temp\tm-backup-slice08\`.
   Expected: `C:\Temp\tm-backup-slice08` contains `transport-manager.db`, plus `-wal` and `-shm` if they existed.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: it starts without errors and applies the migration `AddVehicleCurrentDriver`.
4. In a second terminal, in `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`. Open https://localhost:5173 in Chrome or Edge, with the window maximized.
   Expected: the sign-in screen.
5. Sign in as `dejan.jovelic@gmail.com` (Operator). Click `Vozila`, then `Vozači` in the side menu.
   Expected: both pages show an empty list. If either already has rows, continue, but use other plates and names than the ones below where they collide.
6. On `Vozači`, click `Novi vozač`, type first name `Marko`, last name `Petrović`, phone `+381 64 111 22 33`, and click `Sačuvaj`. Repeat with `Ana`, `Ilić`, `+381 64 222 33 44`.
   Expected: two rows; the `Vozilo` column shows `—` for both.
7. On `Vozila`, click `Novo vozilo`, type `BG 253-KL`, `Mercedes-Benz`, `Sprinter`, mileage `0`, and click `Sačuvaj`. Repeat with `NS 101-AB`, `MAN`, `TGX`, mileage `0`.
   Expected: two rows; the `Vozač` column (right after `Status`) shows `—` for both.
8. Press F12, turn on the device toolbar (Ctrl+Shift+M), choose `Responsive`, set 1536 × 864. The side menu is visible on the left.
   Expected: the vehicle table fits; there is no horizontal scroll bar under it, and `Još ▾` is fully visible.
9. Click `Još` on the `BG 253-KL` row.
   Expected: two items, `Promeni status` and `Dodeli vozača` (with a user-and-gear icon), in that order.
10. Click `Dodeli vozača`.
    Expected: a centred dialog `Dodela vozača` with the same icon, `Registarska oznaka: BG 253-KL`, `Trenutni vozač: —`, the `Vozač` dropdown showing `— bez vozača —`, and the hint `Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.` below it. After the list loads, keyboard focus is on the dropdown.
11. Open the dropdown.
    Expected: `— bez vozača —`, `Ilić Ana`, `Petrović Marko`, in this order.
12. Choose `Petrović Marko` and click `Sačuvaj`.
    Expected: the dialog closes, the pop-up `Vozač vozila BG 253-KL je promenjen.` appears once, and the row shows `Petrović Marko` without a page reload.
13. Open `Još` → `Dodeli vozača` on `BG 253-KL` again; leave `Petrović Marko` chosen and click `Sačuvaj`.
    Expected: the dialog closes; no pop-up appears.
14. Open `Još` → `Dodeli vozača` on `NS 101-AB` and open the dropdown.
    Expected: `— bez vozača —` and `Ilić Ana` only; `Petrović Marko` is not offered. Choose `— bez vozača —` and click `Sačuvaj`: the dialog closes without a pop-up.
15. Click `Vozači` in the side menu.
    Expected: `Petrović Marko` shows `BG 253-KL` in the `Vozilo` column; `Ilić Ana` shows `—`.
16. Click `Vozila`. Open a second tab on https://localhost:5173/vozila. In the first tab, open `Još` → `Dodeli vozača` on `NS 101-AB`, choose `Ilić Ana`, and do not save.
    Expected: the dialog is open with `Ilić Ana` chosen.
17. In the second tab, open `Još` → `Dodeli vozača` on `BG 253-KL`, choose `Ilić Ana`, and click `Sačuvaj`.
    Expected: the pop-up `Vozač vozila BG 253-KL je promenjen.`; the row shows `Ilić Ana`. Close the second tab.
18. In the first tab, without reloading, click `Sačuvaj` in the open dialog.
    Expected: the dialog stays open with `Vozač je već dodeljen vozilu BG 253-KL.`; the dropdown now shows `— bez vozača —`. Open it: `— bez vozača —` and `Petrović Marko` (now free). Click `Otkaži`.
19. Look at the `BG 253-KL` row in the first tab.
    Expected: it shows `Ilić Ana`. The vehicle list was read again when the first tab regained focus after the second tab closed.
20. Open `Još` → `Dodeli vozača` on `BG 253-KL`.
    Expected: `Trenutni vozač: Ilić Ana`.
21. Choose `— bez vozača —` and click `Sačuvaj`.
    Expected: the pop-up `Vozač je uklonjen sa vozila BG 253-KL.` appears once; the row shows `—`.
22. Set the device-toolbar width to 400.
    Expected: cards; each vehicle card shows a `Vozač` line; `Još` → `Dodeli vozača` on a card opens the same dialog. Click `Otkaži`. Click `Vozači`: each driver card shows a `Vozilo` line. Set the width back to 1536.
23. Click `Odjavi se`, sign in as `maja@gmail.com` (Viewer), and click `Vozila`.
    Expected: the `Vozač` column is visible; there is no `Radnje` column and no `Još`.
24. Turn off the device toolbar. Stop the dev server and the backend (Ctrl+C in both terminals).
    Expected: both terminals return to the prompt.
25. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `Remove-Item transport-manager.db*; Copy-Item C:\Temp\tm-backup-slice08\* .`.
    Expected: the folder holds exactly the files from the backup. The next start applies the migration again.

### Scope check

The change stays inside the slice, plus the user-approved move of the list without `vehicleId` from Slice 09 and the rollback test added at approval.

Left out, as the slice says:
- choosing a driver when creating a vehicle (Slice 09);
- refusing inactive vehicles and drivers, and hiding inactive drivers from the picker (Slices 10 and 13);
- searching by driver name or plate, and the driver-list assignment filter (Slices 11 and 14);
- any assignment action on the driver list.

### Remaining issues

- The manual script above has not been run. It covers the real-browser parts of criteria 8 and 9 and the 1536 px fit with the new column.
- `dotnet format --verify-no-changes` fails on `VehicleMappingProfile.cs` line endings, also on a clean `master` copy. It is environmental and not caused by this slice; it needs a separate decision (for example an `.editorconfig` line-ending rule).

### Git state

- Branch `claude/vehicles-and-drivers-assign-vehicle-driver`, based on `master` at `0c99bb86d7d30a7b7d85af2afd4cf875f635cc95`; HEAD is the same commit (nothing committed).
- The working tree contains only the files listed above (45 modified, 10 new, plus this record).
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser checks are environmental limits of jsdom and are listed above for manual verification; the format failure is pre-existing.
