# Slice 13 — Deactivate a driver: review record

## Review 1 - 2026-12-23 - ACCEPT

- Base commit: `78c851993074c66115e6eddbfc6d7fca03409b61` (`master`). HEAD: the same commit; all slice changes are uncommitted in the working tree.
- Implementation-record pass reviewed: Pass 1 - 2026-12-23 - initial.
- Manual test: the user reported that all 17 steps of the manual script passed. Step 10 has a wrong expected result in the script. With a mouse, a click on `Neaktivan` changes nothing; the bubble shows only on hover (`docs/DESIGN.md`, "Mouse and keyboard"). The user tested step 10 against that rule. Click-to-toggle applies only to a tap, which step 16 covers.

### Verdict

**ACCEPT.** The endpoint, the transaction, both audit entries, both version increases, the inactive-driver rules with their check order, the active-only picker, and the frontend behaviour match the slice and `docs/DESIGN.md`. The build, format check, lint, and the full backend and frontend suites pass in my own isolated runs. My own mutations of rules the implementer had not mutated were all caught. Real-browser behaviour (hover, tap, layout, pop-up) is covered by the user's manual run. The only inaccuracy is in the completion report's manual script (step 10), not in the code.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

1. **Stale wording in `docs/DESIGN.md`, "Row actions in lists".** The rule for the deactivation tooltip (confirmed on 2026-11-21) says it "opens on a tap or click as well". The later "Mouse and keyboard" rule (2026-11-26) says that with a mouse the bubble shows only on hover and a click changes nothing. The code follows the later rule, as the user confirmed manually. The old word "click" led to the wrong expected result in step 10 of the manual script. Suggested correction: change "on a tap or click as well" to "on a tap as well", as a separate documentation change. This text existed before the slice.
2. **Completion report, manual step 10.** The expected result should say that a mouse click changes nothing and the bubble shows on hover. The record is append-only history, so this note is the correction. No action is needed.

### Acceptance criteria

1. **Administrator `200`; Operator and Viewer empty `403`; anonymous `401`: PASS.** The action uses the `Administrator` policy and `[ValidateAntiForgeryToken]` (`DriversController.DeactivateDriver`). Tests check the role theory, the restricted session, the anonymous request, and anti-forgery; each asserts the body is empty and nothing changed. The implementer reported a policy mutation; the full suite passed in my run.
2. **Blank or too-long reason is a field error; unknown driver `404`; inactive driver `DRIVER_ALREADY_INACTIVE`: PASS.** `DeactivateDriverRequestDto` reuses the vehicle reason rule and message. Tests cover blank, whitespace, null, missing, 501 characters raw, trimmed, and collapsed, plus exactly 500 after normalizing. Separate tests cover `404` and the already-inactive rejection, and each confirms that stored state is unchanged.
3. **Driver on `BG 253-KL` removed; both versions +1; exactly two entries in one transaction; driver without a vehicle gets only `DriverDeactivated`: PASS.** `DriverService.DeactivateOnceAsync` runs inside a `Serializable` (BEGIN IMMEDIATE) transaction under the busy retry policy. Tests assert stored rows, both versions, the exact JSON of both entries (the driver reference as `{ "Id", "Name" }`, as `docs/DESIGN.md` requires), and the single entry for a driver without a vehicle. A database trigger fails the last write after the first three; the rollback test shows nothing stays. My mutation that skipped the vehicle entry failed 6 tests.
4. **A vehicle dialog opened before the deactivation gets `409`: PASS.** A test covers edit, status, and driver assignment at the old version.
5. **Editing an inactive driver returns `DRIVER_INACTIVE` with the edit message; choosing one for a vehicle (assign or create) returns `DRIVER_INACTIVE` with the assignment message; nothing saved: PASS.** On edit, the check runs after the version check. On assignment, it runs after "driver exists" and before "driver on another vehicle". On creation, a taken plate still wins, and the driver is read again inside the transaction. Tests assert the messages, the check order, and that nothing was saved. The creation-race test is deterministic: it holds the write lock itself. My two check-order mutations (edit check before the version; assignment check after the other-vehicle check) each failed exactly the matching order test.
6. **The assignable list never contains an inactive driver: PASS.** Filter in `DriverService`. The test covers both forms of the request, including an inactive driver set up directly as the vehicle's own driver.
7. **Of two concurrent deactivations, one succeeds and the other gets `DRIVER_ALREADY_INACTIVE`: PASS.** A barrier releases both requests together. The test asserts one `200`, one rejection, a single stored reason, both versions at 2, and two entries. The implementer reported 10 repeated runs; it passed in my full-suite run.
8. **Row and card show `Neaktivan` with a tap-opened tooltip and the blocked `Izmeni` with its reason; active cards show `Aktivan`; the vehicle list no longer shows the driver once read again: PASS.** `RecordStateLabel` (moved out of the vehicle page unchanged) and `RuleBlockedButton` handle this, and the card gets the state in its top-right area. Tests in jsdom (a simulated browser) cover keyboard focus, taps, the aria-disabled `Izmeni`, the muted card, and the pill. A backend test covers the vehicle list read again. The user's manual run (steps 8–13, 15, 16) covers real hover, tap, and layout.
9. **The pop-up appears once: PASS.** The dialog test asserts a single pop-up; the user's manual run (steps 8, 14, 16) confirms it in a real browser.

### Tests and verification

What the tests prove: authorization by role, session state, and anti-forgery; the reason rules at the exact 500/501 boundary; every rejection with unchanged stored state; the exact stored data and audit contents; the rollback after partial writes; the race; the `409` for earlier vehicle dialogs; both `DRIVER_INACTIVE` messages and their check order, including a deterministic creation race; the active-only picker; `503` after busy retries. On the frontend: the `Još` menu by role on rows and cards, the dialog (texts, validation, success, rejections, unknown outcome with the remembered-outcome hint), the tap and keyboard tooltip, the blocked `Izmeni`, the card pill and muting, and the picker reload on `DRIVER_INACTIVE` in both vehicle dialogs.

What they do not prove: real rendering, hover timing, clipping, and touch behaviour. The user's manual run covers these.

Independently reproduced, in an isolated Git worktree of HEAD plus a copy of every changed and untracked file, at `C:\Users\Dejan\AppData\Local\Temp\claude\s\349003315735\scratchpad\review13`:

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `dotnet test TransportManager.sln`: PASS, 1128 tests.
- `npm run lint`: PASS.
- `npm run build` (includes `check:api`, so the committed generated types match the backend): PASS.
- `npm test` from an upper-case path: PASS, 1038 tests in 55 files, 128 s.
- Backend mutations, each run against `DriverDeactivationTests`:
  - vehicle audit entry skipped: 6 tests failed;
  - edit inactive check moved before the version check: 1 test failed (the order test);
  - assignment inactive check moved after the other-vehicle check: 1 test failed (the order test).
  - My first attempt used wrong backup paths, so the second and third mutations initially ran on top of the earlier ones. I restored both files from the working tree, confirmed their hashes, and reran each mutation alone. The results above are from the clean reruns.
- Frontend mutation: picker stale-mark removed from the dialog: the success test failed.

Implementer-reported, not independently repeated: the 10 repeated runs of `DriverDeactivationTests`, and the eight backend and seven frontend mutations they listed.

Required checks not run by me: the manual browser script. The user ran it and reported that every step passed.

Artifacts: the isolated copy held build outputs, a backend `wwwroot/` from the frontend build, the ignored `openapi/` document, and temporary test databases. The isolated copy used a directory link to the real `node_modules`. I removed the link first, checked that the real `node_modules` was intact, then removed the worktree and pruned it. The main working tree was not touched: it still shows the same 24 changed and untracked entries.

### Scope assessment

Within the slice. Necessary supporting work:

- `RecordStateLabel` was moved out of the vehicle page so the driver page can reuse it, with no change in behaviour; the vehicle tests pass unchanged.
- The creation path reads the driver again inside the transaction, which enforces the slice's "no inactive driver on creation" rule under concurrency.
- The `pickers` query-key prefix supports the picker stale-mark.
- The `DESIGN.md` entry records the user's "always mark the vehicle list stale" decision.
- Three existing tests were updated as a direct consequence of the new `Još` button and the new error code.

No scope creep found.

### Completion-report assessment

Accurate:

- the changed-file list (it matches all 24 working-tree entries);
- the description of tests;
- the build, format, test, lint, and build results (reproduced with the same counts);
- the Git state;
- the accepted focus limitation;
- the honest `NOT VERIFIED` marking of real-browser behaviour before the manual run.

Inaccurate: manual step 10's expected result ("the first click opens the same bubble") contradicts `docs/DESIGN.md`, "Mouse and keyboard". The user tested against the design rule.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 13, Review 1

Include:

```
TransportManager-be/TransportManager.Api/Controllers/DriversController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/DriverService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DeactivateDriverRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs
TransportManager-be/TransportManager.Api/Services/Validation/DriverFieldRules.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
Tests/TransportManager.Api.Tests/Controllers/DriverDeactivationTests.cs
TransportManager-fe/src/api/drivers.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/AssignVehicleDriverDialog.test.tsx
TransportManager-fe/src/components/AssignVehicleDriverDialog.tsx
TransportManager-fe/src/components/CreateVehicleDialog.test.tsx
TransportManager-fe/src/components/CreateVehicleDialog.tsx
TransportManager-fe/src/components/DeactivateDriverDialog.test.tsx
TransportManager-fe/src/components/DeactivateDriverDialog.tsx
TransportManager-fe/src/components/EditDriverDialog.test.tsx
TransportManager-fe/src/components/RecordStateLabel.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_lists.scss
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/13-deactivate-driver.implementation.md
docs/features/vehicles-and-drivers/slices/13-deactivate-driver.review.md
```

Do not include: nothing else is in the working tree. Ignored build outputs (`bin/`, `obj/`, the backend `wwwroot/`, `openapi/`) and the local database files stay out, as `.gitignore` already ensures.

Unexpected items: none.

Suggested commit message:

```
feat(vehicles-and-drivers): deactivate a driver

An administrator deactivates a driver with a required reason through
POST /api/drivers/{id}/deactivate. In one transaction the driver becomes
inactive with the stored reason, time, and administrator, and is taken
off their vehicle; both versions rise, and DriverDeactivated plus
VehicleDriverRemovedOnDriverDeactivation are audited.

An inactive driver cannot be edited or chosen for a vehicle
(DRIVER_INACTIVE), and the driver picker offers only active drivers.
The driver list gains the Još menu with Deaktiviraj for administrators,
the Neaktivan label with its deactivation tooltip, the blocked Izmeni,
and the state pill on cards.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
