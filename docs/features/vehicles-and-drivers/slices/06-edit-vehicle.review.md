# Slice 06 — Edit a vehicle: review record

## Review 1 - 2026-12-15 - CHANGES REQUIRED

Reviewed: base commit `eca461858c6fa48a64ab9973ef9c2d2871732dca` (master), HEAD `eca461858c6fa48a64ab9973ef9c2d2871732dca`, plus the uncommitted working tree (33 modified and 8 untracked files). Implementation record: Pass 1 (initial) and Pass 2 (correction), including the manual verification result added on 2026-12-15.

### Verdict

**CHANGES REQUIRED.** The edit feature is correct, well tested and verified. One defect remains, in the design record: the correction pass rewrote a history note in `docs/DESIGN.md` so that it now gives the wrong earlier label for the edit button. `docs/DESIGN.md` is the authority for later slices, so the wrong note must be fixed. The fix is one phrase. No code change is needed.

Real-browser behavior (panel, pop-up, layout, button size) rests on the user's manual runs of both scripts, which the implementation record reports as all matching. This review did not repeat them.

### Findings

**Required**

1. **P3 — Defect (authoritative design record): the history note on the vehicle edit action gives the wrong old label.**
   - Requirement: `docs/DESIGN.md` must record confirmed decisions accurately. Under "Row actions in lists", the same document says the edit button was labelled `Izmeni podatke` from 2026-11-21 until the user changed it to `Izmeni` on 2026-12-15.
   - Evidence: `docs/DESIGN.md` line 448 now reads "`Izmeni` (edit; the label was `Izmeni` from 2026-11-21 to 2026-12-15, see "Row actions in lists")". Before this slice it read "`Izmeni podatke` (edit; the label was `Izmeni` until the user aligned it with the user list on 2026-11-21)". A find-and-replace from `Izmeni podatke` to `Izmeni` also changed the label inside the history note.
   - Consequence: the document contradicts itself on which label applied between 2026-11-21 and 2026-12-15. A later slice or review reading this section gets the wrong history.
   - Smallest correction: in that parenthesis, change "the label was `Izmeni` from 2026-11-21 to 2026-12-15" to "the label was `Izmeni podatke` from 2026-11-21 to 2026-12-15". It may also keep the earlier history, for example "`Izmeni` until 2026-11-21, `Izmeni podatke` from 2026-11-21 to 2026-12-15".

**Open decisions:** None.

**Optional improvements**

- The same blanket replace changed a historical icon decision (`docs/DESIGN.md` line 786, decided 2026-11-22): it now says `user-pen` was the icon "for `Izmeni`", where the decision concerned the `Izmeni podatke` dialog. It has no current effect, because that dialog has since become the side panel. It could be restored to its original wording while fixing the required finding.
- `Changing_a_date_updates_its_warning` (`Tests/TransportManager.Api.Tests/Controllers/VehicleUpdateTests.cs`) computes "today" from `DateTime.Now`, and the server computes it from its own clock. A run that crosses midnight between the two could fail once. Other date tests in the project may already accept this; it is noted only.

### Acceptance criteria

1. **Operator and Administrator change each field; the reply has the new values and the version + 1; Viewer gets `403`: PASS.** `VehiclesController.UpdateVehicle` uses the `OperatorOrAdministrator` policy and the anti-forgery check. The tests check every field in the reply and in storage for both roles, an empty `403` for a Viewer and a restricted session, `401` anonymously, and `400` without a token.
2. **The starting mileage changes `estimatedMileage`; a changed date updates its warning: PASS.** The reply is built with the same `ToDto` as reads. Covered by `Changing_the_starting_mileage_changes_the_estimated_mileage` and `Changing_a_date_updates_its_warning`.
3. **`404` `VEHICLE_NOT_FOUND`; `409` `VEHICLE_VERSION_CONFLICT` with its message, changing nothing: PASS.** The sent version is compared inside the transaction. The tests check an older and a newer version, a second save from a form loaded earlier, and unchanged storage and audit afterwards.
4. **Another vehicle's plate is `VEHICLE_PLATE_TAKEN` naming it (ignoring case, spaces, hyphens); the own plate in another format is accepted: PASS.** The plate key is compared and the own vehicle is excluded. Tested with three spellings, including an inactive holder, and with `bg253kl`. The unique-index guard is tested at service level. My mutation that counted the own plate as taken failed the own-plate test and every boundary test that keeps the plate.
5. **Status and driver unchanged: PASS.** The status and the active state are tested. The vehicle has no driver yet (that comes with Slice 08), and the edit writes only the seven fields and the version.
6. **The audit entry lists only changed fields under entity property names; after a plate change `EntityKey` is the new plate: PASS.** It uses the `{ Old, New }` shape of `docs/DESIGN.md` ("Vehicle and driver audit entries"). The tests check the exact field-name sets, the values, the actor, and `EntityKey` after a plate change. A failed audit write rolls the vehicle back (test present).
7. **An unchanged save returns `200`, keeps the version, writes no entry; a stale one returns `409`: PASS.** The change check is explicit field by field, as `docs/DESIGN.md` ("Unchanged save") requires. My mutation that disabled the no-op made both unchanged-save tests fail.
8. **Actions column hidden for a Viewer; the edit button on a row and on a card opens the prefilled panel; after `409` the panel shows the reloaded values: PASS.** Covered by `VehiclesPage.test.tsx` and `EditVehicleDialog.test.tsx`. My mutation that skipped the form reset after `409` failed the reload test. Real browser: the user reports that both manual scripts matched; this review did not repeat them.
9. **The pop-up `Podaci vozila {plate} su sačuvani.` after every successful save, including an unchanged one, with the plate after the change: PASS.** It uses the plate from the reply. There is a jsdom test for an unchanged save. Real browser: reported by the user, not repeated here.

The visible label is now `Izmeni` (decided by the user on 2026-12-15 and recorded in `docs/DESIGN.md`, "Row actions in lists"). The slice document still says `Izmeni podatke`, as the user asked. This is a recorded later decision, not a conflict.

### Tests and verification

What the tests prove: the backend tests check status codes, error codes and messages, stored state, the version, and the exact audit content over real HTTP and a real SQLite database. That includes rollback after a failed audit write and `503` when the busy retries run out. The frontend tests check the prefilled panel, the request with its version and anti-forgery header, the in-place row update, the pop-up, the `409` reload and a failed reload, the remembered-outcome hints, field errors, and the narrow-screen card. Compiled-CSS tests check the Pass 2 layout rules.

What they do not prove: real layout, focus and rendering in a browser. For these the record relies on the user's manual runs. A true concurrent plate race cannot reach the index, because the transaction takes the write lock first (`BEGIN IMMEDIATE`). The guard is therefore proven only by the service-level test that forces it.

Independently reproduced (in a scratch copy, `C:\Users\Dejan\AppData\Local\Temp\claude\s\713288949532\scratchpad\review06`, made from the working tree's tracked and untracked non-ignored files, with a link to the real `node_modules`):
- `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
- `dotnet format --verify-no-changes`: no changes.
- `dotnet test TransportManager.sln`: 895 of 895 passed.
- `npm run build` (includes `check:api`, so the committed generated types match the rebuilt backend contract) and `npm run lint`: passed.
- `npm test`: 815 of 815 in 43 files, 98 s. The 236 s run from Pass 2 did not repeat.
- Three mutations, each restored afterwards and compared with the repository file: the unchanged-save shortcut disabled (2 tests failed); the own plate counted as taken (the own-plate test and the boundary tests failed); the form reset after `409` removed (the reload test failed).

Reported by the implementer, not independently confirmed: the mutation of the unique-index guard, the headless-Chrome layout probe, and both manual browser scripts (run by the user).

Required checks not run: none.

Artifacts: all builds, test databases and outputs were created only inside the scratch copy. The copy was deleted after the run; the `node_modules` link was removed first, and the real folder is intact. The repository was not touched: HEAD is unchanged and the working tree has the same 41 entries.

### Scope assessment

The work stays within the slice and the user-approved correction pass. Necessary supporting work: the shared `VehicleFormFields` component and the shared `Normalize` method, both approved and without behavior change (the create panel's tests pass unchanged). Approved expansion in Pass 2: the `Izmeni` label, icons and button size on the user and driver lists, the list width, and the wording of the unimplemented slices 07, 10, 12, 13 and 15. The not-yet-due parts are left out as the slice requires: the `Još` menu, and blocking edits of inactive vehicles.

### Completion-report assessment

Accurate: the changed-file lists of both passes match the diff, the test descriptions match the tests, and the verification results were reproduced. The record discloses the manual-test reliance and the slow test run.

Incomplete: Pass 2 says it changed "other mentions of the button" in `docs/DESIGN.md`. It does not disclose that this also changed two historical notes, one of which is now wrong (the required finding).

### Handoff

Return to implementation for one correction: in `docs/DESIGN.md`, the bullet on the vehicle edit action under "Vehicles, drivers, and mileage" (line 448), make the parenthesis say that the label was `Izmeni podatke` from 2026-11-21 to 2026-12-15. Optionally restore the 2026-11-22 icon note (line 786). No code, test or contract change is needed. A short re-review of that one document change is enough.

## Review 2 - 2026-12-15 - ACCEPT

Reviewed: base commit `eca461858c6fa48a64ab9973ef9c2d2871732dca` (master), HEAD `eca461858c6fa48a64ab9973ef9c2d2871732dca`, plus the uncommitted working tree (33 modified files and 9 untracked files, the 9th being this review record). Implementation record: Pass 1 and Pass 2, unchanged since Review 1. The correction was made by hand by the user, not through an implementation pass, so the implementation record does not mention it.

Scope of this re-review: only the `docs/DESIGN.md` correction requested by Review 1, as its handoff allowed. Everything else was accepted in Review 1 and has not changed.

### Verdict

**ACCEPT.** The required finding is fixed and the optional icon note is restored.

### Findings

**Required:** None.

- Review 1 required finding (wrong old label in the history note on the vehicle edit action) — fixed. `docs/DESIGN.md` line 448 now reads "`Izmeni` (edit; the label was `Izmeni` until 2026-11-21 and `Izmeni podatke` from 2026-11-21 to 2026-12-15, see "Row actions in lists")". This matches the committed history (label `Izmeni` until 2026-11-21, then `Izmeni podatke`) and the 2026-12-15 decision under "Row actions in lists" that restored `Izmeni`.
- Review 1 optional icon note — restored. Line 786 reads "`user-pen` for `Izmeni podatke`" and is now identical to the committed text (no diff on that line).

**Open decisions:** None.

**Optional improvements:** The `DateTime.Now` note on `Changing_a_date_updates_its_warning` from Review 1 still applies; it is not required.

### Acceptance criteria

Unchanged from Review 1: all met.

### Tests and verification

No code, test or contract changed since Review 1, so no build or test was rerun. The correction was checked by reading `docs/DESIGN.md` and comparing it with the committed version.

### Scope assessment

The hand correction touches only the two named lines of `docs/DESIGN.md`.

### Completion-report assessment

The implementation record does not record the hand correction; this review records it instead.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 06, Review 2

Include:

```
Tests/TransportManager.Api.Tests/Controllers/VehicleUpdateTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleUpdatePlateIndexTests.cs
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IVehicleRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/VehicleRepository.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/UpdateVehicleRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/CreateVehicleDialog.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditDriverDialog.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/EditVehicleDialog.test.tsx
TransportManager-fe/src/components/EditVehicleDialog.tsx
TransportManager-fe/src/components/RuleBlockedButton.tsx
TransportManager-fe/src/components/VehicleFormFields.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_layout.scss
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/utils/vehicleCache.ts
TransportManager-fe/src/utils/vehicleForm.ts
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/06-edit-vehicle.implementation.md
docs/features/vehicles-and-drivers/slices/06-edit-vehicle.review.md
docs/features/vehicles-and-drivers/slices/07-change-vehicle-status.md
docs/features/vehicles-and-drivers/slices/10-deactivate-vehicle.md
docs/features/vehicles-and-drivers/slices/12-reactivate-vehicle.md
docs/features/vehicles-and-drivers/slices/13-deactivate-driver.md
docs/features/vehicles-and-drivers/slices/15-reactivate-driver.md
```

Exclude: nothing. Unexpected items: none.

Suggested commit message:

```
feat(vehicles-and-drivers): edit a vehicle

Add the Izmeni side panel for vehicles: PUT /api/vehicles/{id} with
version check, plate uniqueness, field rules shared with creation, and
an audit entry with old and new values. Share the vehicle form fields
between the create and edit panels.

Label the edit button Izmeni on the user, driver and vehicle lists
(accessible name keeps the full action), align row button icons, size
and list width, and update DESIGN.md and the wording of slices 07, 10,
12, 13 and 15 accordingly.
```
