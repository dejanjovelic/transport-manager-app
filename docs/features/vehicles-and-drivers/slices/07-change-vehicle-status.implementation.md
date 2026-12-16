# Slice 07 — Change a vehicle's operational status: implementation record

## Pass 1 - 2026-12-15 - initial

### Implemented

Slice 07 — Change a vehicle's operational status, together with the row-actions decision the user gave with the slice (2026-12-15).

- **API.** `PUT /api/vehicles/{id}/status` with `status` and `version`, protected by the `OperatorOrAdministrator` policy and the anti-forgery check.
  - The status is read like the role of a role change: trimmed, in any letter case, and stored as the upper-case code.
  - Checks in order: request format, vehicle exists (`404` `VEHICLE_NOT_FOUND`), version current (`409` `VEHICLE_VERSION_CONFLICT`).
  - A change sets the status, raises the version by 1, and writes one `VehicleStatusChanged` entry `{"Status":{"Old":"AVAILABLE","New":"IN_SERVICE"}}` in the same transaction, inside the busy retry policy.
  - Choosing the current status (also in another letter case) returns `200` with the unchanged vehicle, without a version change or audit entry. A stale version is still `409`.
- **Vehicle list.** For an Operator and an Administrator, the row and the card show `Izmeni` and `Još ▾`; the menu holds `Promeni status`. A Viewer sees neither.
  - `Promeni status` opens the centred dialog `Promena statusa vozila` with `Registarska oznaka`, `Trenutni status`, a `Status` dropdown preset to the current status, `Otkaži`, and `Sačuvaj`.
  - After a real change, the row or card updates in place from the reply and the pop-up `Status vozila {plate} je promenjen.` appears once. When the reply keeps the sent version (the current status was chosen), the dialog closes without a pop-up.
  - After `409` the dialog shows the conflict message, reloads the vehicle, and resets the choice to the reloaded status and version. The shared vehicle failure handling applies, including the remembered-outcome hint on `VEHICLE_VERSION_CONFLICT`.
- **Shared `Još` menu.** When the menu closes for any reason while focus is inside it, focus returns to `Još`: a scroll that moves `Još`, a window resize, a reason bubble or another menu taking the open slot, or a press on a spot that takes no focus. A press on another control (or a label) takes focus there and still reaches it. This applies to the user list and the vehicle list.
- **Row-actions decision (all lists).** `Deaktiviraj` and `Ponovo aktiviraj` on the user list moved from the row and card into the `Još` menu, as its last item, keeping their icons. A blocked one shows its reason as the item's second line. Rows and cards now show only `Izmeni` and `Još ▾`. Table cells have 12 px horizontal padding instead of 16 px. The driver list has no status action yet, so it shows no change.

### Decisions

1. **Which `status` values the endpoint accepts.**
   - Question: the design names the codes `AVAILABLE`, `IN_SERVICE`, `ON_TRIP` but did not say whether lower case is accepted. The slice required a numeric value to be the agreed field error, but a JSON number gets the framework's generic JSON error.
   - Options offered: exact upper-case codes with a JSON number turned into the field error (recommended); any letter case with the same handling; exact codes with a JSON number keeping the framework's error.
   - User's choice: validate exactly like the role endpoint. Any letter case is accepted and stored as the upper-case code. `"1"` as text, null, blank, or missing is the field error `Izabrani status nije ispravan.`. A JSON number keeps the framework's generic JSON error. Follow the `UserRoleAttribute` pattern, normalize before the no-op check, and change the slice's second acceptance criterion.
   - Recorded in `docs/DESIGN.md`, "Vehicle and driver API" (under `PUT /api/vehicles/{id}/status`), and in the slice's second acceptance criterion.
2. **Row actions (given by the user with the slice, 2026-12-15).** On every list, `Deaktiviraj` and `Ponovo aktiviraj` move into the `Još` menu, and table cells use 12 px horizontal padding. Goal: every list fits a 1536 px window with the side menu open. Recorded in `docs/DESIGN.md`, "Row actions in lists" and the new "Table cell padding" entry, with the history notes kept.
3. **Changes the user made to the approved preview.**
   - Vehicle `Još` menu order: `Promeni status` first; `Deaktiviraj` and `Ponovo aktiviraj` will be last when Slices 10 and 12 add them. Recorded in `docs/DESIGN.md`, "Vehicle and driver rows".
   - Slices 10, 12, 13, and 15 must no longer describe the status action as a row button. Done; history notes unchanged.

Behaviour choices approved in the preview:
- The dialog's texts and layout copy the `Promeni ulogu` dialog. Its title, lines, and icon are recorded under `Promeni status` in `docs/DESIGN.md`.
- The `arrow-right-left` icon is on the menu item and in the dialog's icon circle.
- The status action is the last menu item.
- A press outside the menu: a press on a control or label moves focus there (as in Radix and Headless UI); a press on a spot that takes no focus keeps focus on `Još` (as in Headless UI). Recorded in `docs/DESIGN.md` under the focus-return rule.

One derived consequence, recorded in `docs/DESIGN.md` and in Slice 13: a role that has no item in a menu gets no `Još ▾` button. So on the driver list, an Operator will see only `Izmeni`.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/ChangeVehicleStatusRequestDto.cs` (new): the request, with `status` (required, validated as a status code) and `version` (required).
- `TransportManager-be/TransportManager.Api/Domain/VehicleStatus.cs`: `VehicleStatusCodes.TryGetCode`, the case-insensitive, trimmed lookup (the same as `UserRoles.TryGetRole`).
- `TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs`: the message `Izabrani status nije ispravan.` and `VehicleStatusCodeAttribute`.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: the operation `VehicleStatusChanged`.
- `TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs` and `TransportManager-be/TransportManager.Api/Services/VehicleService.cs`: `ChangeVehicleStatusAsync`, which handles the check order, the no-op on the normalized code, the audit entry, and the busy retry. The `409` exception is now built by one private `VersionConflict()` helper, shared with the edit.
- `TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs`: the `PUT /api/vehicles/{id}/status` action.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`): the new endpoint and request type.
- `TransportManager-fe/src/api/vehicles.ts`: `changeVehicleStatus` and the request type.
- `TransportManager-fe/src/components/ChangeVehicleStatusDialog.tsx` (new): the status dialog.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `Još` menu with `Promeni status` on the row and the card, and the dialog.
- `TransportManager-fe/src/components/MoreActionsMenu.tsx`: the focus return to `Još` when the menu closes while focus is inside it.
- `TransportManager-fe/src/pages/UsersPage.tsx`: the status action moved into the `Još` menu as its last item.
- `TransportManager-fe/src/styles/_lists.scss`: table cell padding `12px` (was `12px 16px`).

Documents:
- `docs/DESIGN.md`: the decisions above.
- `docs/features/vehicles-and-drivers/slices/07-change-vehicle-status.md`: second acceptance criterion reworded to the user's decision.
- `docs/features/vehicles-and-drivers/slices/10-deactivate-vehicle.md`, `12-reactivate-vehicle.md`, `13-deactivate-driver.md`, `15-reactivate-driver.md`: the status action is described as an item of the `Još` menu, not a row button.
- This implementation record (new).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/VehicleStatusChangeTests.cs` (new, 32 cases):
  - Operator and Administrator get `200` with the new status and version.
  - Viewer and a restricted session get `403`; no session gets `401`; a missing or invalid anti-forgery token gets `400`.
  - Any letter case and surrounding spaces are stored as the upper-case code.
  - `PARKED`, `"1"`, a combined value, blank, empty, null, and missing are field errors under `status`. A JSON number gets the framework's `$.status` error and changes nothing.
  - A missing version is a field error; missing fields are reported together.
  - `404` for an unknown vehicle. A stale version (older and newer) gets `409`, also when the current status is chosen.
  - The no-op in three spellings keeps the version and writes no entry.
  - The exact audit entry and actor; every status can be reached in turn, with the entries in order.
  - An edit form opened before the status change gets `409`.
  - Exhausted busy retries give `503` and commit nothing.
- `TransportManager-fe/src/components/ChangeVehicleStatusDialog.test.tsx` (new, 10 tests):
  - It opens from the row's menu as a centred dialog with the icon, the Serbian labels, the current status chosen, and focus on the choice.
  - `Otkaži` returns focus to `Još` and sends nothing.
  - The request body and anti-forgery header; the in-place update and one pop-up; the next open uses the new version.
  - No pop-up when the version is kept.
  - A `409` reload resets the choice. A failed reload keeps the choice. A connectivity failure, then the remembered-outcome hint on a `409`.
  - A server field error and the general failure; `404`; the card path.
- `TransportManager-fe/src/components/MoreActionsMenu.test.tsx`: 9 new tests. Focus returns to `Još` on a scroll that moves it, a resize, a reason bubble opening under the mouse, another popup taking the slot, and a press on empty space (mouse, touch, and a press that moves no focus). It also returns in the browser order where the press blurs `Još` after the menu closed. A press on another control takes focus there and reaches it; focus that was not in the menu is left alone; Tab still moves on.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: the row and card show `Izmeni` and `Još`, the menu holds an allowed `Promeni status` with its icon. A Viewer still sees no actions (existing tests).
- `TransportManager-fe/src/pages/UsersPage.test.tsx`, `TransportManager-fe/src/components/DeactivateUserDialog.test.tsx`, `TransportManager-fe/src/components/ReactivateUserDialog.test.tsx`: the status action is now opened from the menu.
  - Rows and cards show only `Izmeni` and `Još`. The menu lists the status action last, with the own-account reason.
  - Up on `Još` opens on the blocked `Deaktiviraj`. Blocked `Deaktiviraj` and `Ponovo aktiviraj` items show their reasons, on rows and cards.
  - After a deactivation or reactivation, the menu offers the other status action. Closing the confirmation returns focus to `Još`.
  - The two tests about the row button's tooltip (Tab reach and tap bubble) were replaced: the item is no longer a button with a bubble. The breakpoint bubble test now uses the blocked `Izmeni` of the deactivated account.
- `TransportManager-fe/src/styles/listStyles.test.tsx`: new test that heading and row cells have 12 px left and right padding. The generic row-button test's blocked button is relabelled `Blokirano`.

### Verification performed

All on the final working tree, after the last code change:

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `dotnet test TransportManager.sln`: PASS, 927 passed, 0 failed.
- `npm run generate:api`: run after the controller change; the generated file is part of the diff.
- `npm run lint`: PASS.
- `npm run build` (includes `check:api`, so the generated types are current): PASS.
- `npm test` (run alone, from `C:\`): PASS, 44 files, 834 tests, about 100 s.
- Mutations. Each was applied, the targeted tests were run, then the file was restored and checked by hash or diff:
  - Policy attribute removed from the endpoint: caught by `Viewer_gets_an_empty_403_and_nothing_changes`.
  - Version check disabled: caught by both `Stale_version_returns_409…` cases and `Choosing_the_current_status_with_a_stale_version_returns_409_not_a_no_op`. A first attempt placed the mutation after the check and so tested nothing; it was redone on the check itself.
  - No-op check disabled: caught by the three `Choosing_the_current_status_returns_200…` cases.
  - Focus return in `MoreActionsMenu` removed: caught by 5 focus tests.
  - The held focus after a press on empty space removed: caught by 2 focus tests.
  - One mutation run first hit the known lower-case drive-letter problem of Vitest (0 tests ran). It was not counted and was rerun from `C:\`.
- Repeated runs: not required. No test infrastructure, timing, or concurrency mechanism changed.
- Probe: before the preview, a throwaway copy of the API in the scratch folder showed that a custom JSON converter on `status` would turn its OpenAPI schema into "any". The copy was outside the repository and is not part of the result.
- Artifacts: the builds rewrote ignored outputs (`bin/`, `obj/`, `openapi/`, `TransportManager-be/TransportManager.Api/wwwroot/`). The development database was only copied to the scratch folder and read there, to plan the manual script; the copy was deleted.

### Acceptance criteria status

1. Operator and Administrator can change the status, with the new status and version raised by 1; a Viewer gets `403`: **PASS** (integration tests).
2. Any letter case is stored as the upper-case code. An unknown value, `"1"`, blank, null, or missing is the agreed field error; a JSON number keeps the framework's error: **PASS** (integration tests).
3. `404` for an unknown vehicle; `409` `VEHICLE_VERSION_CONFLICT` for a stale version, changing nothing: **PASS** (integration tests).
4. The audit entry is `Status: { "Old": "AVAILABLE", "New": "IN_SERVICE" }`: **PASS** (integration test compares the stored JSON).
5. Choosing the current status returns `200`, keeps the version, writes no entry, and the UI shows no pop-up: **PASS** (integration tests and dialog test).
6. An edit form opened before the status change gets `409` on save: **PASS** (integration test).
7. `Promeni status` is in the `Još` menu on a row and a card, and `Još` is hidden for a Viewer: **PASS** in jsdom (page and dialog tests). Real browser: **NOT VERIFIED** until the manual script runs.
8. Focus returns to `Još` when the menu closes while focus is inside it, on the vehicle and user lists: **PASS** in jsdom (component tests, mutation-checked). Real browser scroll, resize, and press order: **NOT VERIFIED** until the manual script runs.
9. The dialog shows the Serbian labels and, after a `409`, the reloaded status: **PASS** in jsdom.
10. After a real change the pop-up appears once: **PASS** in jsdom.
- Row-actions decision, fit in a 1536 px window with the side menu open: **NOT VERIFIED**. Tests cannot measure layout; see the manual script.

#### Manual test script (real browser)

It changes data, so it starts with a backup and ends with a restore. The development database has no vehicles and no drivers; the script creates them. It has the accounts `bojana@gmail.com` (Administrator), `dejan.jovelic@gmail.com` (Operator), and `maja@gmail.com` (Viewer).

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: no process listens on https://localhost:7155.
2. In PowerShell, in `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `New-Item -ItemType Directory -Force C:\Temp\tm-backup-slice07; Copy-Item transport-manager.db* C:\Temp\tm-backup-slice07\`.
   Expected: `C:\Temp\tm-backup-slice07` contains `transport-manager.db`, plus `-wal` and `-shm` if they existed.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: it starts without errors.
4. In a second terminal, in `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`. Open https://localhost:5173 in Chrome or Edge, with the window maximized.
   Expected: the sign-in screen.
5. Sign in as `dejan.jovelic@gmail.com` (Operator) and click `Vozila` in the side menu.
   Expected: the `Vozila` page with `Nema vozila za prikaz.`.
6. Click `Novo vozilo`. Type `BG 253-KL`, `Mercedes-Benz`, `Sprinter 519 CDI`, mileage `1.250.000`, and norm `32,5`. Choose 31.12.2026 in `Registracija ističe` and 01.12.2026 in `Tehnički pregled`, then click `Sačuvaj`.
   Expected: the pop-up `Vozilo BG 253-KL je dodato.`; the row shows `Reg. 31.12.2026.` with `Uskoro ističe` and `Teh. 01.12.2026.` with `Isteklo` (when run between 15 and 31 December 2026).
7. Click `Novo vozilo` again. Type `NS 100-AA`, `MAN`, `TGX`, mileage `0`, and click `Sačuvaj`.
   Expected: two rows. Each `Radnje` cell shows exactly `Izmeni` and `Još ▾`.
8. Click `Još` on the `BG 253-KL` row.
   Expected: a menu with one item, `Promeni status`, with an arrows icon, opening below `Još`.
9. Click `Promeni status`.
   Expected: a centred dialog `Promena statusa vozila` with an arrows icon. It shows `Registarska oznaka: BG 253-KL`, `Trenutni status: Slobodno`, and a `Status` dropdown showing `Slobodno` with keyboard focus.
10. Without changing the dropdown, click `Sačuvaj`.
    Expected: the dialog closes, no pop-up appears, and the row still shows `Slobodno`.
11. Open `Još` → `Promeni status` on `BG 253-KL` again, choose `Na servisu`, and click `Sačuvaj`.
    Expected: the dialog closes, the pop-up `Status vozila BG 253-KL je promenjen.` appears once, and the row shows the grey `Na servisu` pill without a page reload.
12. Open a second tab on https://localhost:5173/vozila. In the first tab, open `Još` → `Promeni status` on `NS 100-AA` and leave the dialog open.
    Expected: the dialog shows `Trenutni status: Slobodno`.
13. In the second tab, open `Još` → `Promeni status` on `NS 100-AA`, choose `Na turi`, and click `Sačuvaj`.
    Expected: the pop-up `Status vozila NS 100-AA je promenjen.` in the second tab. Close the second tab.
14. In the first tab, without reloading, choose `Na servisu` in the open dialog and click `Sačuvaj`.
    Expected: the dialog stays open with `Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.`. `Trenutni status: Na turi` and the dropdown shows `Na turi`.
15. Click `Otkaži`.
    Expected: the dialog closes; the `NS 100-AA` row shows `Na turi`.
16. Press F12, turn on the device toolbar (Ctrl+Shift+M), choose `Responsive`, and set the size to 1536 × 300. Click `Još` on the `NS 100-AA` row.
    Expected: the menu is open and the page has a vertical scroll bar.
17. Scroll the page with the mouse wheel over the page (not over the menu).
    Expected: the menu closes. Press Enter: the menu opens again (focus had returned to `Još`). Press Escape.
18. Click `Još` on the `NS 100-AA` row, then change the device-toolbar width from 1536 to 1500.
    Expected: the menu closes. Press Enter: the menu opens again. Press Escape.
19. Click `Još`, then click an empty part of the page heading area, beside `Vozila`.
    Expected: the menu closes. Press Enter: the menu opens again. Press Escape.
20. Click `Još` on `NS 100-AA`, then click `Izmeni` on the `BG 253-KL` row.
    Expected: the menu closes and the panel `Izmena podataka vozila BG 253-KL` opens with focus in `Registarska oznaka`. Click `Otkaži`.
21. Set the device-toolbar size to 1536 × 864. The side menu is visible on the left.
    Expected: the vehicle table fits; there is no horizontal scroll bar under the table, and `Još ▾` is fully visible.
22. Set the width to 400.
    Expected: cards, each with `Izmeni` and `Još ▾` at the bottom. `Još` → `Promeni status` on a card opens the same dialog. Click `Otkaži`. Set the width back to 1536.
23. Click `Odjavi se`, sign in as `maja@gmail.com` (Viewer), and click `Vozila`.
    Expected: no `Radnje` column, no `Izmeni`, no `Još`.
24. Click `Odjavi se`, sign in as `bojana@gmail.com` (Administrator), and click `Korisnici`.
    Expected: each row shows exactly `Izmeni` and `Još ▾`; the table fits at 1536 × 864 without a horizontal scroll bar.
25. Click `Još` on your own row (`bojana@gmail.com`).
    Expected: the items `Promeni ulogu`, `Resetuj lozinku`, `Otključaj`, `Deaktiviraj`, all greyed out. `Deaktiviraj` is last, with the second line `Vaš nalog može da deaktivira drugi administrator.`. Press Escape.
26. Click `Još` on the `maja@gmail.com` row and click `Deaktiviraj`.
    Expected: the dialog `Deaktivacija korisnika` naming `maja@gmail.com`. Click `Otkaži`; press Enter: the menu opens again on that row. Press Escape.
27. Click `Vozači`, click `Novi vozač`, type `Aleksandar`, `Stojanović-Petrović`, `+381 64 123 45 678`, and click `Sačuvaj`.
    Expected: the pop-up `Vozač Stojanović-Petrović Aleksandar je dodat.`, the driver row appears, and the table fits at 1536 × 864 without a horizontal scroll bar.
28. Turn off the device toolbar. Stop the dev server and the backend (Ctrl+C in both terminals).
    Expected: both terminals return to the prompt.
29. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `Remove-Item transport-manager.db*; Copy-Item C:\Temp\tm-backup-slice07\* .`.
    Expected: the folder holds exactly the files from the backup. Any `-wal` or `-shm` file that was not in the backup is gone, because the remove ran first.

### Scope check

The change stays inside the slice plus the work the user asked for with it:
- the row-actions decision on the user list and the table padding;
- the updates of Slices 10, 12, 13, and 15.

The driver list needed no code change, because it has no status action yet.

Left out, as the slice says:
- refusing a status change on an inactive vehicle and the blocked menu item (Slice 10);
- `Dodeli vozača` (Slice 08);
- the administrator's vehicle status actions (Slices 10 and 12).

### Remaining issues

- The manual script above has not been run. It covers the real-browser parts of criteria 7 and 8 and the 1536 px fit.
- If a list still scrolls sideways at 1536 px with the side menu open, the fit goal needs a follow-up decision. Tests cannot detect this.

### Git state

- Branch `claude/vehicles-and-drivers-change-vehicle-status`, based on `master` at `2956046f2430ad4b09bb9e866dd48664eef8848b`; HEAD is the same commit (nothing committed).
- The working tree contains only the files listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser checks are environmental limits of jsdom and are listed above for manual verification.

## Pass 2 - 2026-12-16 - correction

### Implemented

Slice 07, change a vehicle's operational status. This pass fixes the one required finding of Review 1 (2026-12-16, CHANGES REQUIRED): no permanent test proved that a failed audit write undoes the status change. The user approved the correction preview on 2026-12-16. No product code changed.

### Decisions

None.

### Changed files

- `Tests/TransportManager.Api.Tests/Controllers/VehicleStatusChangeTests.cs`: the new test `Failed_audit_write_after_the_status_change_leaves_the_vehicle_unchanged`, the constant `AuditFailureMessage`, and the helpers `InstallAuditFailureAfterStatusChangeAsync` and `AuditFailureWasLogged`. These copy the pattern of the matching edit test in `VehicleUpdateTests.cs`.
- This implementation record: this entry.

Drift check before the first edit: the working tree matched the changed-file list of Pass 1. The only other new file was `07-change-vehicle-status.review.md`, the review record.

### Tests added or changed

- `VehicleStatusChangeTests.cs`, now 33 cases. The new test installs a SQLite trigger that rejects the audit insert only when the vehicle row already holds version 2 and the status `IN_SERVICE`. The failure therefore happens after the status change was written, inside the same transaction. The test checks:
  - the reply is `500` with `UNEXPECTED_ERROR` and `Došlo je do neočekivane greške na serveru.`;
  - the log shows the injected failure, so the trigger really fired;
  - the vehicle still has `AVAILABLE` and version 1;
  - no audit entry exists.

### Verification performed

All checks ran in the repository working tree, on the final state of the code.

- `dotnet test Tests/TransportManager.Api.Tests --filter "FullyQualifiedName~VehicleStatusChangeTests"`: **PASS**, 33 passed.
- Mutation in `VehicleService.ChangeStatusOnceAsync`: after the vehicle save, the transaction was committed and a new one started, so the status change was saved before the audit entry. Result: only the new test failed (1 failed, 32 passed). The file was restored from a copy, and its SHA-256 hash matched the original.
- `dotnet build TransportManager.sln`: **PASS**, 0 warnings, 0 errors.
- `dotnet test TransportManager.sln`: **PASS**, 928 passed, 0 failed (927 before, plus the new test).
- `dotnet format TransportManager.sln --verify-no-changes`: **PASS**, exit 0.
- Not repeated: `npm run lint`, `npm run build`, the frontend tests, and the manual script. This pass changed no frontend, product code, or contract. These checks passed in Pass 1, and Review 1 confirmed them independently; the user ran the manual script.
- Artifacts: the usual build outputs under `bin/` and `obj/` (ignored by Git). Each test factory's temporary databases are deleted when the factory is disposed. The backup of `VehicleService.cs` and the command logs are in the session scratchpad, outside the repository.

### Acceptance criteria status

1. Operator and Administrator change the status, with the new status and version raised by 1; a Viewer gets `403`: **PASS** (integration tests, unchanged).
2. Any letter case is stored as the upper-case code. The listed invalid values are the agreed field error; a JSON number keeps the framework error: **PASS** (integration tests, unchanged).
3. `404` for an unknown vehicle; `409` `VEHICLE_VERSION_CONFLICT` for a stale version, changing nothing: **PASS** (integration tests, unchanged).
4. The audit entry `Status: { Old, New }` as codes, in the same transaction as the change: **PASS**. The exact-entry test is unchanged; the new rollback test proves the single transaction and is mutation-checked.
5. Choosing the current status: `200`, same version, no entry, no pop-up: **PASS** (unchanged).
6. An edit form opened before the status change gets `409` on save: **PASS** (unchanged).
7. `Promeni status` is in the `Još` menu on a row and a card; `Još` is hidden for a Viewer: **PASS** (jsdom tests; manual steps 8, 22, and 23 run by the user, as expected).
8. Focus returns to `Još` when the menu closes while focus is inside it, on both lists: **PASS** (component tests; manual steps 17–20 and 26 run by the user, as expected).
9. Serbian labels; after a `409`, the reloaded status: **PASS** (dialog test; manual step 14).
10. After a real change, the pop-up appears once: **PASS** (dialog test; manual step 11).
- Fit in a 1536 px window with the side menu open: **PASS** (manual steps 21, 24, and 27, run by the user).

Review 1 finding 1 (no rollback test for a failed audit write): **addressed** by the new test above.

### Scope check

Only the required finding was fixed: one test file and this record. There are no optional improvements and no product changes.

### Remaining issues

None.

### Git state

- Branch `claude/vehicles-and-drivers-change-vehicle-status`, based on `master` at `2956046f2430ad4b09bb9e866dd48664eef8848b`; HEAD is the same commit (nothing committed).
- The working tree contains the Pass 1 files, the review record, and this pass's changes; there is nothing else.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice.
