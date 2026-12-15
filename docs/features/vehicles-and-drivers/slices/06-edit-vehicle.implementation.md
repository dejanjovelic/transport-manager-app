# Slice 06 — Edit a vehicle: implementation record

## Pass 1 - 2026-12-15 - initial

### Implemented

Slice 06 — Edit a vehicle. An operator or an administrator opens `Izmeni podatke` on a vehicle row, or at the bottom of the vehicle card on a narrow screen. The side panel `Izmena podataka vozila {plate}` opens prefilled from the row, including its version.

`PUT /api/vehicles/{id}` checks, in order: the request format, that the vehicle exists (`404` `VEHICLE_NOT_FOUND`), that the sent version is current (`409` `VEHICLE_VERSION_CONFLICT`), and then that the new plate does not belong to another vehicle (`400` `VEHICLE_PLATE_TAKEN`, naming that vehicle's stored plate). The vehicle's own plate in another format is accepted. A change raises the version by 1 and writes one `VehicleUpdated` audit entry with only the changed fields, filed under the plate after the change. The write runs in one transaction inside the busy retry policy. An unchanged save returns `200` with the unchanged vehicle and writes nothing. The edit never changes the status, the driver, or the active state.

After success the panel closes, the row is replaced in place from the reply, and the pop-up `Podaci vozila {plate} su sačuvani.` appears with the plate from the reply, also after an unchanged save. After a `409` the panel shows the conflict message, reloads the vehicle, and replaces the typed values and version. A Viewer sees no actions column and no card actions.

### Decisions

No material decision was open.

The user approved the preview with one correction: make and model are only whitespace-normalized (`docs/DESIGN.md`, "Vehicle and driver field limits": "`Marka` and `Model`: required, whitespace normalized"). Their letter case is kept, so changing `iveco` to `Iveco` is a real change: it is saved, raises the version, and is audited. Only the plate is uppercased. The preview had wrongly used `iveco ` = `Iveco` as an example of an unchanged save; the code compares make and model exactly (ordinal) after whitespace normalization, and the requested integration test covers the case change. Nothing new needed recording in `docs/DESIGN.md`: the corrected rule is the existing one.

Behavior choices approved in the preview, none recorded in `docs/DESIGN.md`. All except the third follow the driver edit panel (vehicles-and-drivers Slice 03):
- the panel title `Izmena podataka vozila {plate}`, which shows the reloaded plate after a `409`;
- focus in `Registarska oznaka` when the panel opens;
- the mileage and norm are prefilled as the list shows them (`125.000`, `32,5`); the form reads both forms back as the same values;
- the list row is also updated from the vehicle reloaded after a `409`;
- if that reload fails, the panel adds `Podaci vozila trenutno nisu dostupni.` and keeps the typed values;
- a failure without a message of its own shows `Podaci vozila nisu sačuvani. Pokušajte ponovo.`;
- `VEHICLE_PLATE_TAKEN` appears under the plate field (as on create); `404` and other rejections appear in the panel, which stays open;
- the actions column is headed `Radnje`.

Implementation note: the plate check runs inside the transaction, which SQLite opens as `BEGIN IMMEDIATE` (it holds the write lock from the start). A real request therefore cannot reach the plate's unique index with a taken plate. The slice's rule that an index violation returns `VEHICLE_PLATE_TAKEN` is kept as a guard and tested at service level by letting the plate check miss once.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/UpdateVehicleRequestDto.cs` (new): the request: the create request's seven fields and rules, plus a required `version`.
- `TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs`: the field message `Verzija vozila je obavezna.`.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: the operation `VehicleUpdated`.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs` and `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs`: `FindForUpdateAsync`, which reads the vehicle with its status and with change tracking so the service can change it.
- `TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs` and `TransportManager-be/TransportManager.Api/Services/VehicleService.cs`: `UpdateVehicleAsync`. It covers the check order, the field-by-field change detection, the plate rule, the change-only audit entry, the unique-index guard, and the busy retry. The create path's normalization moved into a shared private `Normalize` method, and `NewVehicleValues` was renamed to `VehicleValues`, so create and edit normalize the same way.
- `TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs`: the `PUT /api/vehicles/{id}` action with the `OperatorOrAdministrator` policy and the anti-forgery check.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`): the new endpoint and `UpdateVehicleRequestDto`.
- `TransportManager-fe/src/api/vehicles.ts`: `getVehicle` (reload after a `409`) and `updateVehicle`.
- `TransportManager-fe/src/utils/vehicleCache.ts` (new): `replaceVehicleRows` replaces the edited row in the cached list pages without a refetch.
- `TransportManager-fe/src/utils/vehicleForm.ts`: `toVehicleForm` fills the form from a vehicle.
- `TransportManager-fe/src/components/VehicleFormFields.tsx` (new): the seven fields with their checks, moved out of the create panel so that create and edit share them.
- `TransportManager-fe/src/components/CreateVehicleDialog.tsx`: uses `VehicleFormFields`; its behavior and field ids are unchanged.
- `TransportManager-fe/src/components/EditVehicleDialog.tsx` (new): the edit side panel.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `Radnje` column and card actions with `Izmeni podatke` (hidden for a Viewer), and the panel.

Record:
- `docs/features/vehicles-and-drivers/slices/06-edit-vehicle.implementation.md` (this file).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/VehicleUpdateTests.cs` (new, 46 tests), covering:
  - authorization: Operator and Administrator succeed, Viewer and restricted session get an empty `403`, anonymous gets `401`, a missing or invalid anti-forgery token gets `400`;
  - `404`; `409` for an older and a newer version, for a second save from a form loaded earlier, and for a stale unchanged save;
  - the version is checked before the plate;
  - the unchanged-save no-op, including a request that differs only before normalization (whitespace, the plate's letter case, `32.50` against `32.5`);
  - the make case change requested by the user: it is saved, raises the version, and is audited;
  - a single changed field audited with the actor; every field audited in its stable form, with `EntityKey` the new plate; cleared dates and norm recorded as `null`;
  - the estimated mileage follows the starting mileage; a changed date updates its warning;
  - another vehicle's plate is taken (ignoring case, spaces, and hyphens, and also when that vehicle is inactive); the vehicle's own plate as `bg253kl` is accepted;
  - status and active state are kept;
  - every field error at once; a missing version is a field error, also for an unknown vehicle; field limits at their exact boundaries;
  - a failed audit write rolls the vehicle back; exhausted busy retries return `503`.
- `Tests/TransportManager.Api.Tests/Services/VehicleUpdatePlateIndexTests.cs` (new): a unique-index violation on the plate returns `VEHICLE_PLATE_TAKEN` naming the stored plate and changes nothing.
- `Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs`: the stub repository implements the new interface method.
- `TransportManager-fe/src/components/EditVehicleDialog.test.tsx` (new, 15 tests), covering:
  - the prefilled panel with title and focus, and absent values sent as `null`;
  - `Otkaži` discards the input;
  - the request with the version and the anti-forgery header, the in-place row update, the pop-up with the reply's plate, and a reopen that sends the new version;
  - the pop-up after an unchanged save;
  - the `409` reload, and a failed reload;
  - `VEHICLE_PLATE_TAKEN` under the plate field;
  - the remembered-outcome hint for `VEHICLE_VERSION_CONFLICT` and `VEHICLE_PLATE_TAKEN`;
  - an unknown outcome marks the list stale;
  - server field errors; busy and general failures; `404`;
  - the narrow-screen card action.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: a Viewer has no `Radnje` column; an Operator and an Administrator have it with `Izmeni podatke`, and on a narrow screen every card has it.
- `TransportManager-fe/src/components/CreateVehicleDialog.test.tsx`: unchanged, and passes after the fields moved to `VehicleFormFields`.

### Verification performed

All on the working tree, on the final state of the code:
- `dotnet build TransportManager.sln`: **PASS**, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: **PASS**.
- `dotnet test TransportManager.sln`: **PASS**, 895 of 895.
- Focused `dotnet test --filter VehicleUpdate`: **PASS**, 47 of 47.
- Mutation: with the unique-index guard disabled (the `catch` filter made never true), `VehicleUpdatePlateIndexTests` **FAILED** as expected. The code was then restored, and the full runs above ran after the restore.
- `npm run generate:api`: run after the backend build. `npm run build` (which starts with `check:api`, `tsc -b`): **PASS**.
- `npm run lint`: **PASS**.
- `npm test` from `C:\Projekti\TransportManager\TransportManager-fe`: **PASS**, 811 tests in 43 files, 87 s.
- Artifacts: the builds rewrote ignored outputs (`bin/`, `obj/`, `openapi/`, `wwwroot/`). The development database was only copied to the scratch folder and read there, to plan the manual script; the copy was deleted.

### Acceptance criteria status

1. An Operator and an Administrator can change each field; the reply has the new values and the version + 1; a Viewer gets `403`: **PASS** (`VehicleUpdateTests`: the role theory, the Viewer test, and the restricted-session test).
2. Changing the starting mileage changes `estimatedMileage`; changing a date updates its warning: **PASS** (`Changing_the_starting_mileage_changes_the_estimated_mileage`, `Changing_a_date_updates_its_warning`).
3. `404` `VEHICLE_NOT_FOUND`; `409` `VEHICLE_VERSION_CONFLICT` with its message, changing nothing: **PASS** (the unknown-identifier and stale-version tests).
4. Another vehicle's plate is `VEHICLE_PLATE_TAKEN` naming it; the own plate in another format is accepted: **PASS** (`Plate_of_another_vehicle_is_taken_and_nothing_changes`, `Own_plate_in_another_format_is_accepted`, `VehicleUpdatePlateIndexTests`).
5. Status and driver unchanged: **PASS** for the status and the active state (`Edit_keeps_the_status_and_the_active_state`). The driver does not exist on the vehicle yet (Slice 08), and the edit code does not touch it.
6. The audit entry lists only changed fields under entity property names; after a plate change `EntityKey` is the new plate: **PASS** (the three audit tests and the make case test).
7. An unchanged save returns `200`, keeps the version, and writes no entry; a stale one returns `409`: **PASS** (the unchanged-save, normalization, and stale-unchanged tests).
8. The actions column is hidden for a Viewer; `Izmeni podatke` on a row and on a card opens the prefilled panel; after a `409` the panel shows the reloaded values: **PASS** in jsdom (`VehiclesPage.test.tsx`, `EditVehicleDialog.test.tsx`). Real-browser rendering: **NOT VERIFIED** until the manual script below is run.
9. After a successful save, including an unchanged one, the pop-up `Podaci vozila {plate} su sačuvani.` appears with the plate after the change: **PASS** in jsdom. Real browser: **NOT VERIFIED** until the manual script below is run.

#### Manual test script (real browser)

It changes data, so it starts with a backup and ends with a restore. Two dates matter:
- Run it between 15 and 31 December 2026, so that `31.12.2026` in step 12 is within the 30-day window (`Uskoro ističe`).
- The development database currently has no vehicles, so step 6 creates them. It has the accounts `bojana@gmail.com` (Administrator), `dejan.jovelic@gmail.com` (Operator), and `maja@gmail.com` (Viewer).

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: no process listens on https://localhost:7155.
2. In PowerShell, in `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `New-Item -ItemType Directory -Force C:\Temp\tm-backup-slice06; Copy-Item transport-manager.db* C:\Temp\tm-backup-slice06\`.
   Expected: `C:\Temp\tm-backup-slice06` contains `transport-manager.db`, plus `-wal` and `-shm` if they existed.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: it starts with no pending migration.
4. In a second terminal, in `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`, then open https://localhost:5173 in a browser window at least 1000 px wide.
   Expected: the sign-in screen.
5. Sign in as `dejan.jovelic@gmail.com` (Operator) and click `Vozila` in the side menu.
   Expected: the `Vozila` page with `Nema vozila za prikaz.`.
6. Click `Novo vozilo`. Type `BG 253-KL`, `iveco`, `Daily`, mileage `125.000`, norm `32,5`, and leave both dates empty. Click `Sačuvaj`. Then click `Novo vozilo` again, type `NS 100-AA`, `MAN`, `TGX`, mileage `0`, and click `Sačuvaj`.
   Expected: two pop-ups; the list shows `BG 253-KL` and `NS 100-AA`, and the last column is headed `Radnje` with an `Izmeni podatke` button on each row.
7. Click `Izmeni podatke` on the `BG 253-KL` row.
   Expected:
   - the panel `Izmena podataka vozila BG 253-KL` slides in from the right;
   - the cursor is in `Registarska oznaka`;
   - the fields show `BG 253-KL`, `iveco`, `Daily`, `125.000`, `32,5`, and two empty dates.
8. Click `Sačuvaj` without changing anything.
   Expected: the panel closes, the pop-up `Podaci vozila BG 253-KL su sačuvani.` appears, and the row is unchanged.
9. Click `Izmeni podatke` on `BG 253-KL`, change `Marka` to `Iveco`, and click `Sačuvaj`.
   Expected: the pop-up `Podaci vozila BG 253-KL su sačuvani.`; the row now shows `Iveco` with a capital I.
10. Click `Izmeni podatke` on `BG 253-KL`, change `Registarska oznaka` to `ns100aa`, and click `Sačuvaj`.
    Expected: `Vozilo sa registarskom oznakom NS 100-AA već postoji.` under `Registarska oznaka`; the panel stays open and no pop-up appears.
11. Change `Registarska oznaka` to `bg253kl` and click `Sačuvaj`.
    Expected: the panel closes, the pop-up `Podaci vozila BG253KL su sačuvani.` appears, and the row's plate reads `BG253KL`.
12. Click `Izmeni podatke` on `BG253KL`. Change `Početna kilometraža (km)` to `130.000` and choose 31.12.2026 in `Registracija ističe` with the date picker. Click `Sačuvaj`.
    Expected: the row shows `130.000 km` with `procena`, and `Reg. 31.12.2026.` with the `Uskoro ističe` badge.
13. Open a second browser tab on https://localhost:5173/vozila (the same session). In the first tab, click `Izmeni podatke` on `NS 100-AA` and leave the panel open.
    Expected: the panel `Izmena podataka vozila NS 100-AA` is open in the first tab.
14. In the second tab, click `Izmeni podatke` on `NS 100-AA`, change `Model` to `TGS`, and click `Sačuvaj`.
    Expected: the pop-up `Podaci vozila NS 100-AA su sačuvani.` in the second tab.
15. Switch back to the first tab without reloading it. Change `Marka` to `Volvo` and click `Sačuvaj`.
    Expected: the panel stays open with `Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.`; `Marka` shows `MAN` again and `Model` shows `TGS`.
16. Click `Sačuvaj` again.
    Expected: the panel closes and the pop-up `Podaci vozila NS 100-AA su sačuvani.` appears. Close the second tab.
17. Open the browser developer tools (F12), turn on the device toolbar (Ctrl+Shift+M), and set the width to 400 px.
    Expected: the list shows cards instead of a table, each with `Izmeni podatke` at the bottom.
18. Click `Izmeni podatke` on the `NS 100-AA` card.
    Expected: the panel fills the screen, prefilled with `NS 100-AA`, `MAN`, `TGS`; `Otkaži` and `Sačuvaj` stay visible at the bottom. Click `Otkaži`. Turn off the device toolbar.
19. Click `Odjavi se` at the bottom of the side menu and sign in as `maja@gmail.com` (Viewer), then click `Vozila`.
    Expected: no `Novo vozilo` button, no `Radnje` column, and no `Izmeni podatke` button.
20. Click `Odjavi se`, sign in as `bojana@gmail.com` (Administrator), and click `Vozila`.
    Expected: the `Radnje` column with `Izmeni podatke`; clicking it opens the prefilled panel. Click `Otkaži`.
21. Stop the dev server and the backend (Ctrl+C in both terminals).
    Expected: both terminals return to the prompt.
22. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `Remove-Item transport-manager.db*; Copy-Item C:\Temp\tm-backup-slice06\* .`.
    Expected: the folder holds exactly the files from the backup. Any `-wal` or `-shm` file that was not in the backup is gone, because the remove ran first.

### Scope check

The change stays inside the slice. Two parts reach beyond the edit endpoint and panel, both approved in the preview:
- The fields of the create panel moved into the shared `VehicleFormFields` component, with no behavior change.
- The create path's normalization moved into a shared private method.

Left out, as the slice says:
- the `Još ▾` menu with `Promeni status` and `Dodeli vozača` (Slices 07 and 08);
- refusing an edit of an inactive vehicle, and a disabled `Izmeni podatke` on an inactive row (Slice 10).

### Remaining issues

- The manual script above has not been run (the real-browser part of criteria 8 and 9).

### Git state

- Branch `claude/vehicles-and-drivers-edit-vehicle`, based on `master` at `eca461858c6fa48a64ab9973ef9c2d2871732dca`; HEAD is the same commit.
- The working tree holds only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser part of criteria 8 and 9 waits for the manual script. That is a check in a real browser that the tests cannot do, not a known defect.

## Pass 2 - 2026-12-15 - correction

### Implemented

Correction pass before review, from the user's manual run (all 22 steps of the Pass 1 script matched) and five visual issues found in the browser. The contract is the user's report, approved with one addition (the unimplemented slice documents):

1. The `Rokovi` cell keeps each deadline on one line (`Reg. 31.12.2026. [Uskoro ističe]`).
2. The users, drivers, and vehicles pages use the full width of the content area (the 72rem cap is gone).
3. The `Normativ potrošnje` heading may wrap onto two lines; its values stay on one line. `Registarska oznaka` and the plate stay on one line.
4. Row and card action buttons are the mockup's small buttons: 30 px high, 13 px text, an icon before the text, a row's buttons on one line. Icons: `pencil` on `Izmeni`, `user-minus` on `Deaktiviraj`, `user-check` on `Ponovo aktiviraj`. `Još ▾` gets the same size; the items of an open `Još` menu keep theirs. Card buttons on touch screens stay at least 44 px tall.
5. The edit button is labelled `Izmeni` on every list, on rows and cards. Its accessible name is the full action with the record: `Izmeni podatke vozila {plate}`, `Izmeni podatke vozača {Prezime Ime}`, `Izmeni podatke korisnika {username}`.

### Decisions

No material decision was open. The user decided items 2 to 5 (recorded in `docs/DESIGN.md`, "Application look and navigation") and approved the change to the user and driver lists. In the preview the user also approved:
- the user list's accessible name with the username (`Izmeni podatke korisnika marko`), and the driver list's with `Prezime Ime`, as in that list's panel title;
- `user-check` as the `Ponovo aktiviraj` icon (the mockup's icon for reactivating), and `Još ▾` at the same 30 px size;
- 13 px button text, where the mockup's `btn-sm` has 12 px (recorded as a known mockup difference);
- the addition: the not-yet-implemented slices 07, 10, 12, 13, and 15 now name the button `Izmeni`; implemented slices stay as they are.

Before this pass, the edit buttons had no record in their accessible name (only `Izmeni podatke`), so the full names are new on all three lists.

### Changed files

Frontend:
- `TransportManager-fe/src/styles/main.scss` and `TransportManager-fe/src/styles/_layout.scss`: the `.users-page > section` width is `100%` instead of `min(100%, 72rem)` (item 2; the cap was in both files).
- `TransportManager-fe/src/styles/_lists.scss`: one-line deadlines inside `.deadlines` (item 1; a card's date can still wrap); `th.data-table__wrapping-heading` with `white-space: normal` and a one-line `.vehicle-plate` (item 3); 30 px buttons with `0 10px` padding in `.data-table__actions` and `.record-card__actions`, except `Još` menu items, and a no-wrap actions cell (item 4).
- `TransportManager-fe/src/components/RuleBlockedButton.tsx`: an optional `ariaLabel`, for the user list's blocked-capable edit button.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`, `TransportManager-fe/src/pages/DriversPage.tsx`, `TransportManager-fe/src/pages/UsersPage.tsx`: `Izmeni` with the pencil icon and the full accessible name; the status icons on the user list; the wrapping class on the `Normativ potrošnje` heading.

Documents:
- `docs/DESIGN.md`: "Row actions in lists" now labels the button `Izmeni` (replacing the 2026-11-21 decision) and gives the accessible names; new entries "Row action buttons", "List page width", and "Vehicle table headings and values"; the mockup-difference list no longer lists `Izmeni` and adds the 13 px text; other mentions of the button read `Izmeni`.
- `docs/features/vehicles-and-drivers/slices/07-change-vehicle-status.md`, `10-deactivate-vehicle.md`, `12-reactivate-vehicle.md`, `13-deactivate-driver.md`, `15-reactivate-driver.md`: `Izmeni podatke` → `Izmeni` (the user's addition).

Record:
- `docs/features/vehicles-and-drivers/slices/06-edit-vehicle.implementation.md` (this entry).

### Tests added or changed

- `TransportManager-fe/src/styles/listStyles.test.tsx`: new checks on the compiled CSS:
  - no width cap on list pages;
  - one-line deadlines in the table, while a card's date can still wrap;
  - only the marked heading wraps, and the plate stays on one line;
  - row and card buttons (plain, blocked-capable, and `Još`) are 30 px high with `0 10px` padding, 13 px text, and no wrapping, and the actions cell does not wrap;
  - an open `Još` menu item keeps its own height.

  The cascade helper now reads any property, and it no longer counts `:not` itself toward specificity. The card-height test reads `Izmeni`.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`, `DriversPage.test.tsx`, `UsersPage.test.tsx`: visible label `Izmeni`, accessible name with the plate, driver name, or username, and the icons (pencil, user-minus, user-check).
- `EditVehicleDialog.test.tsx`, `EditDriverDialog.test.tsx`, `EditUserProfileDialog.test.tsx`, `DeactivateUserDialog.test.tsx`, `DialogSessionInteraction.test.tsx` (all in `TransportManager-fe/src/components/`): they now find the button by its new accessible name.

### Verification performed

All on the working tree, on the final state of the code:
- Focused `npx vitest run` on the 11 changed test files: **PASS**, 265 tests.
- `npm run lint`: **PASS**.
- `npm run build` (with `check:api` and `tsc -b`): **PASS**. It rewrote the ignored `wwwroot/` output.
- `npm test` from `C:\Projekti\TransportManager\TransportManager-fe`: **PASS**, 815 tests in 43 files. It took 236 s, against 87 s in Pass 1. Nothing failed, so this was not investigated.
- Layout probe (not a test in the repository). A throwaway page in the session scratch folder used the compiled `main.scss`, the bundled Inter font, and the vehicle table's markup with long values: `Mercedes-Benz` / `Actros 1845 LS`, `Na servisu`, `1.250.000 km`, `32,5 l/100 km`, `Uskoro ističe` on both dates, and `Neaktivno`. It ran in headless Chrome at a 1536 px window with the 240 px side menu.
  - Before the fix: the table was 21 px wider than its space, and each deadline took three lines.
  - After the fix, with a 17 px page scrollbar: the table fits exactly (1179 px wide, no overflow), and each deadline is 20 px high, so one line. The narrowest possible table is 1150 px, so 29 px remain. `Normativ potrošnje` wraps onto two lines, and the buttons are 30 px high.
  - After the fix, with no scrollbar: it also fits.
- Not repeated: the backend build and tests (no backend file changed in this pass) and `npm run generate:api` (no contract change).
- Not shown: the new style tests were not run against the old styles, so the pass does not show them failing first. Each checks a value the old styles did not have: a 72rem width, `flex-wrap: wrap` in deadlines, no `white-space` on the heading or the plate, and no 30 px height.
- Line endings: Pass 2's scripted edits briefly saved several files with CRLF line endings. They were set back to LF before the checks above.

### Acceptance criteria status

Criteria 1–7 (backend): **PASS**, unchanged since Pass 1; no backend file changed.
8. The actions column is hidden for a Viewer; the edit button on a row and on a card opens the prefilled panel; after a `409` the panel shows the reloaded values: **PASS** in jsdom with the new label and name (`VehiclesPage.test.tsx`, `EditVehicleDialog.test.tsx`). The user's Pass 1 manual run confirmed the real-browser behavior. The new label and size in a real browser: **NOT VERIFIED** until the script below is run.
9. The pop-up after a successful save: **PASS** (jsdom, and the user's Pass 1 manual run); unchanged by this pass.

Correction items:
1. One-line deadlines: **PASS** (style test, probe). Real browser: **NOT VERIFIED**.
2. Full-width list pages: **PASS** (style test). Real browser: **NOT VERIFIED**.
3. Heading wrap and one-line plate: **PASS** (style test, probe). Real browser: **NOT VERIFIED**.
4. Row buttons: **PASS** (style tests, icon tests). Real browser: **NOT VERIFIED**.
5. Label `Izmeni` with the full accessible name: **PASS** (page tests).
- Goal (1536 px, no horizontal scrolling): **PASS** in the probe. Real browser: **NOT VERIFIED**.

#### Manual test script (real browser)

It changes data, so it starts with a backup and ends with a restore. Run it between 15 and 31 December 2026, so that `31.12.2026` is within the 30-day warning window. Accounts: `bojana@gmail.com` (Administrator) and `maja@gmail.com` (Viewer).

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: no process listens on https://localhost:7155.
2. In PowerShell, in `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `Remove-Item -Recurse -Force C:\Temp\tm-backup-slice06b -ErrorAction SilentlyContinue; New-Item -ItemType Directory C:\Temp\tm-backup-slice06b; Copy-Item transport-manager.db* C:\Temp\tm-backup-slice06b\`.
   Expected: `C:\Temp\tm-backup-slice06b` contains `transport-manager.db`, plus `-wal` and `-shm` if they existed.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. In a second terminal, in `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`.
   Expected: both start; the backend reports no pending migration.
4. In Chrome, open https://localhost:5173 and sign in as `bojana@gmail.com`. Open DevTools (F12) and turn on the device toolbar (Ctrl+Shift+M). Choose `Dimensions: Responsive`, then type width `1536` and height `864`, with zoom `100%`.
   Expected: the wide layout with the side menu on the left (always shown at this width).
5. Click `Vozila` in the side menu. Click `Novo vozilo` and create `BG 253-KL`, `Mercedes-Benz`, `Actros 1845 LS`, mileage `1.250.000`, norm `32,5`, with both dates `31.12.2026`. Click `Sačuvaj`.
   Expected: the pop-up, and the row appears.
6. Look at the `BG 253-KL` row and the table headings.
   Expected:
   - the table reaches the right edge of the content area, with no gap beside it;
   - there is no horizontal scrollbar under the table;
   - `Rokovi` shows `Reg. 31.12.2026. Uskoro ističe` on one line and `Teh. 31.12.2026. Uskoro ističe` on the next;
   - `Registarska oznaka` and `BG 253-KL` are each on one line;
   - `1.250.000 km` and `32,5 l/100 km` are each on one line;
   - `Normativ potrošnje` is on one or two lines.
7. Look at the button in the `Radnje` column.
   Expected: one button reading `Izmeni` with a pencil before it, on one line. Right-click it → `Inspect` and hover over the highlighted `<button>` in the Elements panel: the size shown ends in `× 30`.
8. Right-click `Izmeni` → `Inspect`. In DevTools, open the `Accessibility` tab of the Elements panel.
   Expected: `Name` is `Izmeni podatke vozila BG 253-KL`.
9. Click `Izmeni` on the row.
   Expected: the panel `Izmena podataka vozila BG 253-KL` opens. Click `Otkaži`.
10. Click `Vozači` in the side menu. If the list is empty, click `Novi vozač`, create `Petrović Marko`, and click `Sačuvaj`.
    Expected: the list reaches the right edge of the content area. Each row has an `Izmeni` button with a pencil, 30 px high. Its accessible name (as in step 8) is `Izmeni podatke vozača Petrović Marko`, or the name of the row you inspect.
11. Click `Korisnici` in the side menu.
    Expected:
    - the list reaches the right edge of the content area;
    - each row shows `Izmeni` (pencil), `Deaktiviraj` (a user icon with a minus), and `Još ▾`, all on one line and all the same height;
    - your own row's `Izmeni` has the accessible name `Izmeni podatke korisnika` followed by its username.
12. Click `Deaktiviraj` on the `maja@gmail.com` row, enter a reason if asked, and confirm.
    Expected: the row is muted and now shows `Izmeni` (greyed out), `Ponovo aktiviraj` with a user icon with a check, and `Još ▾`, on one line.
13. Click `Ponovo aktiviraj` on that row and confirm.
    Expected: the row is active again with `Deaktiviraj`.
14. In the device toolbar, set the width to `400`. Click `Vozila`.
    Expected: cards; the `BG 253-KL` card shows `Izmeni` with a pencil at the bottom. The button is 30 px high, or at least 44 px if the device toolbar emulates touch (the circle cursor).
15. Turn off the device toolbar, stop the dev server and the backend (Ctrl+C in both terminals).
    Expected: both terminals return to the prompt.
16. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `Remove-Item transport-manager.db*; Copy-Item C:\Temp\tm-backup-slice06b\* .`.
    Expected: the folder holds exactly the files from the backup; any `-wal` or `-shm` file not in the backup is gone.

### Scope check

The change stays inside the user's report and the approved addition. It also changes the user and driver lists, and the five unimplemented slice documents; the user approved both. Left out: the slice documents of implemented slices, and the `Izmeni podatke` wording in this slice's own document (`06-edit-vehicle.md`), as the user asked. `docs/DESIGN.md` now governs the label.

### Remaining issues

- The manual script above has not been run.
- The full frontend test run took 236 s, against 87 s in Pass 1. All tests passed; the cause is unknown, possibly a busy machine.

### Git state

- Branch `claude/vehicles-and-drivers-edit-vehicle`, based on `master` at `eca461858c6fa48a64ab9973ef9c2d2871732dca`; HEAD is the same commit.
- The working tree holds only the Pass 1 and Pass 2 slice changes listed in this record.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice after the manual script above is run. A new review is needed, because this pass changed the slice after Pass 1. The real-browser checks wait for that script; they are not a known defect.

### Manual verification result (added 2026-12-15)

The user ran the Pass 2 manual test script in a real browser: all 16 steps matched. Criteria 8 and correction items 1 to 4 and the 1536 px goal therefore also **PASS** in a real browser; nothing in this pass remains **NOT VERIFIED**. The slice is ready for review-slice.
