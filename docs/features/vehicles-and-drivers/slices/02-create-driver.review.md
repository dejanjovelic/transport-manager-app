# Slice 02 — Create a driver: review record

## Review 1 - 2026-12-11 - ACCEPT

Base commit: `c3deca6a484f0c1c84a47fc36ad6f966c9c42b9d` (`master`). HEAD reviewed: `c3deca6a484f0c1c84a47fc36ad6f966c9c42b9d`, plus the uncommitted working tree on branch `claude/vehicles-and-drivers-create-driver`. Implementation-record pass reviewed: Pass 1 (2026-12-11, initial).

User-supplied evidence: all 22 steps of the manual test script passed in Chrome after Pass 1. The script names Edge; Chrome uses the same engine and has the same device toolbar, so this does not weaken the evidence.

### Verdict

`ACCEPT`. Every acceptance criterion is met. Automated tests cover each server rule and each panel behavior. My own mutation runs confirmed that the two highest-risk rules, the role check and the all-or-nothing write, are guarded by tests. The real-browser parts (panel look, pop-up position, real connection loss) are covered by the user's manual run; I did not repeat them.

### Findings

Required findings: None.

Open decisions: None. The duplicate driver that a repeated save after an unknown outcome can create is an accepted risk recorded in `docs/DESIGN.md`, "Vehicle and driver planning decisions".

Optional improvements: None.

### Acceptance criteria

1. Operator and Administrator get `201` with the new driver (`isActive` true, `version` 1, `deactivation` null) and `Location`; `GET` on it returns the driver — **PASS**. `DriversController.CreateDriver` returns `CreatedAtAction(GetDriver)`; `DriverService.CreateDriverAsync` sets `IsActive = true`, `Version = 1`. Test `Operator_and_administrator_get_201_with_the_new_driver_and_a_location_that_resolves` (both roles) follows the `Location` header.
2. Viewer and restricted session get an empty `403`, anonymous an empty `401`, a missing token `400`, nothing created — **PASS**. `[Authorize(Policy = OperatorOrAdministrator)]` and `[ValidateAntiForgeryToken]`; the policy uses the shared single-role helper. Tests for each case assert an empty body and no driver or audit row; policy tests cover two role claims in both orders. My mutation that also allows `Viewer` failed two tests.
3. Invalid fields rejected together with their messages under camelCase keys, nothing saved — **PASS**. `CreateDriverRequestDto` attributes with the `DESIGN.md` messages. Tests assert all four keys and messages at once, the exact 100/101, 32/33, 1000/1001 boundaries, and no rows written.
4. Spaces normalized, blank phone and note stored as null, note keeps line breaks — **PASS**. `NormalizeWhitespace` for names and phone, `TrimToNull` for the note; length counted after normalization (`NormalizedMaxLengthAttribute`). Tests check stored values, including `\r\n` inside the note and the 101-character name with an inner double space.
5. Exactly one `DriverCreated` entry with the agreed fields; a failed audit write saves no driver — **PASS**. `CreateOnceAsync` saves the driver and the audit entry in one transaction. Tests check actor, operation, entity type, id, key `Petrović Marko`, the five fields as `{ Old: null, New }` in order, and the rollback through a database trigger that fails only after the driver row exists. My mutation that removes the transaction failed the rollback test.
6. `GET /api/drivers/{id}` returns `404` `DRIVER_NOT_FOUND` — `Vozač nije pronađen.` — **PASS**. Test `Unknown_identifier_returns_driver_not_found`.
7. Exhausted busy retries return `503` `DATABASE_BUSY` and save nothing — **PASS**. The write runs in `SqliteBusyRetryPolicy`; the test holds a real write lock, asserts the code, message, the "3 attempts" log line, and no rows.
8. `Novi vozač` hidden for a Viewer, visible for Operator and Administrator; opens the side panel — **PASS**. `DriversPage` shows the button only for those two roles. Frontend tests cover all three roles and the panel's fields, focus, and buttons; the user's manual run (steps 4–5, 11–12, 18) covers the real look.
9. One pop-up after success, none after a failed save — **PASS**. Frontend tests assert exactly one pop-up with the server's stored name, and none after field errors, `DATABASE_BUSY`, rejections, and unknown outcomes; manual step 9 covers the real position.
10. After a connectivity failure the panel stays open with the input and shows the driver unknown-outcome text — **PASS**. `useVehicleDriverWriteOutcome` with `record: "driver"`; tests for five failure kinds also assert the driver queries are marked stale without a refetch and nothing is resent. Manual step 20 covers a real server stop.

### Tests and verification

What the tests prove: every server rule through real HTTP requests against a temporary SQLite database, including persisted state and the absence of writes on every refusal; the audit content and its rollback; the busy-retry outcome under a real lock; the panel's visibility, fields, client and server field errors, `DATABASE_BUSY`, unknown outcome, the remembered-outcome hint for all seven codes in both wordings, and the pop-up.

What they do not prove: the real rendering of the panel and pop-up and a real network loss. These are covered by the user's manual run, not by automation.

Independently reproduced (in a disposable copy of the working tree, `C:\Users\Dejan\AppData\Local\Temp\claude\s\551761424556\scratchpad\tm-review`, with `node_modules` linked to the real one):

- `dotnet build TransportManager.sln`: 0 errors; the only warnings are the known NU1902/NU1903 package notices.
- `dotnet format TransportManager.sln --verify-no-changes`: passed.
- `dotnet test TransportManager.sln`: 713 of 713 passed.
- `npm run check:api`: passed, so the committed generated types match the backend.
- `npm run lint`, `tsc -b`, `vite build`: passed.
- `vitest run` from an upper-case `C:` path: 38 files, 678 of 678 passed, 119 s on a machine with no other test run.
- Own mutations: the policy also allowing `Viewer` failed 2 tests; removing the transaction failed the rollback test. Each file was restored and compared with the original.

Implementer-reported checks not independently confirmed: the implementer's other eight mutation runs.

Required checks not run: none. Repeated runs are not required, because the slice changes no shared test infrastructure, timing, or concurrency code.

Artifacts: all build outputs, the regenerated OpenAPI document, the frontend bundle, and temporary test databases were created inside the disposable copy, which was deleted afterwards (the `node_modules` link was removed first; the real `node_modules` is intact). The real working tree has the same 26 changed and untracked entries as before the review; this record is the only file written.

### Scope assessment

The implementation stays within the slice. Necessary supporting work: `GET /api/drivers/{id}` (required by the slice), `FindAsync` and `Add` on the driver repository, the `DriverCreated` and `Driver` audit constants, the `NormalizeWhitespace` helper (user behavior unchanged), and the test stub update in `DriverServiceTests`. Two refactorings were approved by the user in the preview: the shared single-role policy helper (the existing `Administrator` policy tests pass unchanged) and moving the user write-failure classifier to `writeFailure.ts` under a shared name (the user tests pass with only the rename). No editing, deactivation, filters, or duplicate-name check was added.

### Completion-report assessment

Accurate: the changed-file list matches the working tree exactly; the test counts (713 backend, 678 frontend) match my runs; the acceptance-criteria evidence points at real tests; the artifacts and Git state are described correctly; the real-browser limits were disclosed as NOT VERIFIED pending the manual script, which the user has since run.

Minor inaccuracy: the manual script asks for Edge, while the user ran it in Chrome; this has no effect on the result.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 02, Review 1

Files that belong to the slice:

```
Tests/TransportManager.Api.Tests/Controllers/DriverCreateTests.cs
Tests/TransportManager.Api.Tests/Services/DriverServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/DriversController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IDriverRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/DriverRepository.cs
TransportManager-be/TransportManager.Api/Services/DriverService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/CreateDriverRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs
TransportManager-be/TransportManager.Api/Services/Validation/DriverFieldRules.cs
TransportManager-be/TransportManager.Api/Services/Validation/UserFieldRules.cs
TransportManager-be/TransportManager.Api/Startup/AuthenticationPolicies.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/api/drivers.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/CreateDriverDialog.test.tsx
TransportManager-fe/src/components/CreateDriverDialog.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/utils/useUserWriteOutcome.ts
TransportManager-fe/src/utils/useVehicleDriverWriteOutcome.ts
TransportManager-fe/src/utils/userWriteFailure.test.ts
TransportManager-fe/src/utils/userWriteFailure.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts
TransportManager-fe/src/utils/writeFailure.ts
docs/features/vehicles-and-drivers/slices/02-create-driver.implementation.md
docs/features/vehicles-and-drivers/slices/02-create-driver.review.md
```

Not to include: nothing else is present in the working tree. Ignored build outputs (`bin/`, `obj/`, `openapi/`, the backend `wwwroot/`) stay uncommitted. Nothing unexpected was found.

Suggested commit message:

```
feat(vehicles-and-drivers): create a driver

An operator or administrator adds a driver through Novi vozač in the
side panel; a viewer does not see the button and gets 403. The driver
is created active at version 1 with one DriverCreated audit entry in
the same transaction, inside the SQLite busy retry policy. Adds
GET /api/drivers/{id}, the OperatorOrAdministrator policy, and the
shared vehicle and driver write-failure handling.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
