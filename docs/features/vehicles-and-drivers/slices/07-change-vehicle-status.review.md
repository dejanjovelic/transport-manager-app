# Slice 07 — Change a vehicle's operational status: review record

## Review 1 - 2026-12-16 - CHANGES REQUIRED

Base commit `2956046f2430ad4b09bb9e866dd48664eef8848b`; HEAD the same commit (nothing committed). Reviewed: implementation record, Pass 1 (2026-12-15, initial), and the uncommitted working tree (24 modified, 5 untracked files).

### Verdict

**CHANGES REQUIRED.** The behaviour is correct: every acceptance criterion passes, and all builds, tests, lint and format checks pass when rerun independently. One required test is missing. The confirmed design says that the status change and its audit entry are saved in one transaction. No permanent test fails if that rule breaks. A temporary probe shows that the current code is correct. The correction adds one test and changes no product code.

The user reported that all 29 steps of the manual script behaved as expected. This covers the real-browser parts that jsdom cannot check: the menu closing on a scroll or a resize, the order of focus events after a press, and the 1536 px fit.

### Findings

**Required**

1. **P2 Verification gap: no test proves that a failed audit write undoes the status change.**
   - Requirement: `docs/DESIGN.md`, "Vehicle and driver audit entries", says every successful vehicle action adds its audit entry in the same transaction as the change. The edit and create endpoints each have a permanent test for this (`Failed_audit_write_after_the_vehicle_update_leaves_the_vehicle_unchanged` in `VehicleUpdateTests.cs`, and its counterpart in `VehicleCreateTests.cs`).
   - Location: `TransportManager-be/TransportManager.Api/Services/VehicleService.cs`, `ChangeStatusOnceAsync`. The vehicle is saved first, then the audit entry is added and saved, then the transaction commits. `Tests/TransportManager.Api.Tests/Controllers/VehicleStatusChangeTests.cs` has no such test.
   - Evidence: in an isolated copy, I made the vehicle save commit on its own before the audit save. All 32 permanent status-change tests still passed. A temporary probe (a SQLite trigger that rejects the audit insert once the vehicle row has version 2) failed on this mutation and passed on the real code. The current code is therefore correct, but nothing protects it.
   - Smallest correction: add one integration test to `VehicleStatusChangeTests.cs`, using the same trigger pattern as the edit test. It must check `500` `UNEXPECTED_ERROR`, that the injected failure was logged, and that the vehicle keeps `AVAILABLE` with version 1 and has no audit entry. No product code changes.

**Open decisions:** None.

**Optional improvements:** None.

### Acceptance criteria

1. Operator and Administrator change the status; reply has the new status and version +1; Viewer gets `403`: **PASS**. `ChangeStatusOnceAsync`, controller policy `OperatorOrAdministrator`. Tests check the reply, the stored row, an identical follow-up GET, and the empty `403` (mutation-checked by the implementer).
2. Any letter case, trimmed, stored as upper-case code; unknown, `"1"`, blank, null, missing are the agreed field error; a JSON number keeps the framework error: **PASS**. `VehicleStatusCodes.TryGetCode`, `VehicleStatusCodeAttribute` on the shared `TrimmedFormatAttribute`, the same as `UserRoleAttribute`. Theory tests cover every listed value, check that the error key is only `status`, check the exact message, and check that nothing changed.
3. `404` unknown vehicle; `409` `VEHICLE_VERSION_CONFLICT` on a stale version, changing nothing: **PASS**. Tests cover older and newer versions, and a stale version with the current status (a `409`, not a no-op).
4. Audit entry `Status: { Old, New }` as codes: **PASS**. The test compares the exact stored JSON, the actor, the entity id and the key. Limitation: rollback when the audit write fails is not tested (Finding 1).
5. Choosing the current status: `200`, same version, no entry, no pop-up: **PASS**. Backend tests use three spellings. The dialog test checks that no pop-up appears when the version is kept.
6. An edit form opened before the status change gets `409`: **PASS**. The integration test checks that the stored make, status and version are unchanged.
7. `Promeni status` in the `Još` menu on a row and a card; `Još` hidden for a Viewer: **PASS**. Page and dialog tests (row and card). Viewer: existing tests. Real browser: manual script steps 8, 22 and 23, reported as expected by the user.
8. Focus returns to `Još` when the menu closes while focus is inside it, on both lists: **PASS**. `MoreActionsMenu.tsx` has the effect that runs when the menu closes and the held focus after a press on empty space. Nine component tests (mutation-checked by the implementer) cover this. Real-browser scroll, resize and press order: manual steps 17–20 and 26, reported as expected.
9. Serbian labels; after a `409` the reloaded status: **PASS**. The dialog test checks the select value `ON_TRIP`, the text `Trenutni status: Na turi`, and the updated row. Manual step 14 confirms it in a browser.
10. Pop-up appears once after a real change: **PASS**. The dialog test, and manual step 11.

### Tests and verification

- **What the tests prove:** the authorization matrix (Operator, Administrator, Viewer, restricted session, anonymous, missing and invalid anti-forgery token); every field-error input; check order (`version` missing before `404`); `404` and `409` with nothing changed; the no-op; the exact audit entry; every status reachable from every other; the cross-action `409`; busy-retry exhaustion giving `503` with nothing committed. Frontend: the dialog flow, in-place update, pop-up accuracy, `409` reload, failed reload, the remembered-outcome hint, card path, and the menu's focus return.
- **Not proved by any permanent test:** that the status change and its audit entry are committed together (Finding 1).
- **Independently reproduced** in an isolated copy of the working tree, in the scratch folder `C:\Users\Dejan\AppData\Local\Temp\claude\s\665477989056\scratchpad\rev07` (node_modules linked by a junction):
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet format --verify-no-changes`: exit 0.
  - `dotnet test TransportManager.sln`: 927 passed, 0 failed.
  - `npm run lint`: exit 0.
  - `npm run build` (includes `check:api` against the copy's freshly built OpenAPI document, so the committed generated types are current): pass.
  - `npx vitest run`: 44 files, 834 tests passed, 98 s (normal duration).
  - Own mutation: commit the vehicle write before the audit write. Caught only by my temporary probe, not by any permanent test (32 passed).
- **Implementer-reported, not independently confirmed:** the mutations for the policy, the version check, the no-op check and the menu's focus return. Their claims are consistent with the test contents I read.
- **Manual:** the 29-step script, run by the user, all steps as expected (user report).
- **Artifacts:** the copy's `bin/`, `obj/`, `openapi/`, `wwwroot/` and test databases were created only inside the copy. The whole copy, the junction (the real `node_modules` was checked to still be present), and the file backup were deleted. The repository working tree was not touched; it has the same 29 entries before and after.

### Scope assessment

The work stays within the slice plus the decisions the user gave with it (2026-12-15) and recorded in `docs/DESIGN.md`:
- On every list, the status action (`Deaktiviraj` or `Ponovo aktiviraj`) moved into the `Još` menu.
- Table cells have 12 px padding at the sides.
- Slices 10, 12, 13 and 15 were updated to match.

The changes to the user-list tests follow from the moved status action. The `VersionConflict()` helper is a small shared extraction that the change needed. No adjacent slice was implemented: there is no inactive-vehicle refusal and no `Dodeli vozača`.

### Completion-report assessment

- **Accurate:** the changed-file list matches `git status` exactly. The test counts match (927 and 834), the decisions are recorded where the report says, and the Git state is as described.
- **Incomplete:** the record lists the busy-retry `503` as tested, but it does not mention that, unlike the edit and create endpoints, no test covers the audit-failure rollback. Criterion 4 is reported as PASS without this limitation.
- **Superseded:** "the manual script has not been run" was true when the record was written. The user has since run all 29 steps.

### Handoff

Return to implementation with one correction: add the failed-audit-write rollback test to `VehicleStatusChangeTests.cs` (Finding 1). Then rerun the backend tests and `dotnet format --verify-no-changes`. No product code, frontend or manual re-check is needed.

## Review 2 - 2026-12-16 - ACCEPT

Base commit `2956046f2430ad4b09bb9e866dd48664eef8848b`; HEAD the same commit (nothing committed). Reviewed: implementation record, Pass 2 (2026-12-16, correction), on top of Pass 1 as reviewed in Review 1. The working tree has 24 modified and 6 untracked files.

### Verdict

**ACCEPT.** Pass 2 fixes the one required finding of Review 1. A new permanent test now proves that when the audit write fails, the status change is undone as well. When I broke the single transaction myself, this test failed, and only this test. No product code, frontend file or contract changed after Review 1. All backend checks pass when rerun in an isolated copy.

The real-browser behaviour (the menu closing on a scroll or a resize, the order of focus events, the 1536 px fit) cannot be checked in jsdom. The user covered it by running the 29-step manual script after Pass 1 (reported in Review 1). Pass 2 changed nothing that the script checks.

### Findings

**Required:** None.

**Open decisions:** None.

**Optional improvements:** None.

### Acceptance criteria

1. Operator and Administrator change the status; reply has the new status and version +1; Viewer gets `403`: **PASS**. Unchanged since Review 1.
2. Any letter case, trimmed, stored as upper-case code; the listed invalid values are the agreed field error; a JSON number keeps the framework error: **PASS**. Unchanged since Review 1.
3. `404` for an unknown vehicle; `409` `VEHICLE_VERSION_CONFLICT` on a stale version, changing nothing: **PASS**. Unchanged since Review 1.
4. Audit entry `Status: { Old, New }` as codes, saved in the same transaction as the change: **PASS**. `Failed_audit_write_after_the_status_change_leaves_the_vehicle_unchanged` in `VehicleStatusChangeTests.cs` installs a SQLite trigger. The trigger rejects the audit insert only after the vehicle row already holds version 2 and `IN_SERVICE`. The test checks `500` `UNEXPECTED_ERROR` with the Serbian message, that the injected failure was logged (so the trigger really fired), that the vehicle still has `AVAILABLE` with version 1, and that no audit entry exists. Own mutation (commit the vehicle save, then open a new transaction before the audit save): the new test failed with `Expected "AVAILABLE", Actual "IN_SERVICE"`. The other 32 tests passed.
5. Choosing the current status: `200`, same version, no entry, no pop-up: **PASS**. Unchanged since Review 1.
6. An edit form opened before the status change gets `409`: **PASS**. Unchanged since Review 1.
7. `Promeni status` in the `Još` menu on a row and a card; `Još` hidden for a Viewer: **PASS**. jsdom tests, plus manual steps 8, 22 and 23 (user report, Review 1).
8. Focus returns to `Još` when the menu closes while focus is inside it, on both lists: **PASS**. Component tests, plus manual steps 17–20 and 26 (user report, Review 1).
9. Serbian labels; after a `409`, the reloaded status: **PASS**. Dialog test, plus manual step 14.
10. Pop-up appears once after a real change: **PASS**. Dialog test, plus manual step 11.

### Tests and verification

- **What the new test proves:** a failed audit write after the status change rolls back the status and the version. The service's code comment says the same: "both commit together or not at all". The test copies the existing edit-endpoint rollback test (`VehicleUpdateTests.cs`). It reuses the shared check `AssertNothingChangedAsync`, which checks the stored status, the version and an empty audit table.
- **Unchanged since Review 1:** `VehicleService.cs` has a newer file time, because the implementer restored it after their mutation. Its diff against the base still shows `ChangeStatusOnceAsync` as reviewed: one transaction, two saves, one commit. All frontend files, the controller and the generated types have file times before Review 1. Review 1's frontend results (lint, build with `check:api`, 834 tests) therefore still apply.
- **Independently reproduced** in an isolated copy of the backend, tests and docs of the working tree, in the scratch folder `C:\Users\Dejan\AppData\Local\Temp\claude\s\623574438645\scratchpad\rev07b`:
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
  - `dotnet test TransportManager.sln`: 928 passed, 0 failed.
  - Own mutation, described under criterion 4: caught by the new test only.
- **Implementer-reported, not independently confirmed:** the implementer's own mutation of the same kind, and the hash check after they restored the file. This review does not depend on them: my diff inspection and my own mutation cover the same ground.
- **Not rerun:** the frontend lint, build and tests, and the manual script. No frontend file changed after Review 1.
- **Artifacts:** the copy's `bin/`, `obj/`, `openapi/` and test databases were created only inside the copy, and the whole copy was deleted. The repository working tree was not touched. It has the same 30 entries before and after the checks. The only file written in the repository is this review record.

### Scope assessment

Pass 2 changed only `VehicleStatusChangeTests.cs` (one test, one constant, two helpers) and the implementation record. It added no product change and no unrelated work. The scope of the slice as a whole is as assessed in Review 1: the slice, plus the row-actions decision and the 12 px cell padding that the user gave with it, plus the matching updates of Slices 10, 12, 13 and 15.

### Completion-report assessment

- **Accurate:** the changed files, the test count (33 status-change tests, 928 in total), the described trigger and assertions, and the Git state (30 entries, nothing committed).
- **Accurate:** the reason it gives for not rerunning the frontend checks. This review confirmed it from the file times.
- **No unsupported or contradicted claims found.**

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 07, Review 2

Include (from `git status --untracked-files=all`):

```
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/VehicleStatus.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/ChangeVehicleStatusRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
Tests/TransportManager.Api.Tests/Controllers/VehicleStatusChangeTests.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/ChangeVehicleStatusDialog.tsx
TransportManager-fe/src/components/ChangeVehicleStatusDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/MoreActionsMenu.tsx
TransportManager-fe/src/components/MoreActionsMenu.test.tsx
TransportManager-fe/src/components/ReactivateUserDialog.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.tsx
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/07-change-vehicle-status.md
docs/features/vehicles-and-drivers/slices/07-change-vehicle-status.implementation.md
docs/features/vehicles-and-drivers/slices/07-change-vehicle-status.review.md
docs/features/vehicles-and-drivers/slices/10-deactivate-vehicle.md
docs/features/vehicles-and-drivers/slices/12-reactivate-vehicle.md
docs/features/vehicles-and-drivers/slices/13-deactivate-driver.md
docs/features/vehicles-and-drivers/slices/15-reactivate-driver.md
```

Exclude: nothing. Every entry in the working tree belongs to the slice. Ignored build outputs (`bin/`, `obj/`, `openapi/`, `wwwroot/`) are not tracked.

Unexpected: none.

Suggested commit message:

```
feat(vehicles-and-drivers): change a vehicle's operational status

Add PUT /api/vehicles/{id}/status for Operators and Administrators. The
status code is accepted in any letter case and stored in upper case.
Each change raises the version and writes a VehicleStatusChanged audit
entry in the same transaction. Choosing the current status changes
nothing.

Vehicle rows and cards get the Još menu with Promeni status, which opens
a centred dialog. After a 409 the dialog reloads the vehicle. The shared
Još menu now returns focus to Još whenever it closes while focus is
inside it.

On every list, Deaktiviraj and Ponovo aktiviraj move into the Još menu,
and table cells use 12 px side padding.
```
