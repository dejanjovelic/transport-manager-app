# Slice 10 — Deactivate a vehicle: review record

## Review 1 - 2026-12-17 - ACCEPT

- Base commit: `b05ec81b48b8325b665e92f738692a99966c81b4` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Implementation-record pass reviewed: Pass 1 - 2026-12-17 - initial, including its corrected manual script (card check without reload in step 13, reload check in step 15).
- Manual test: reported by Dejan as run with every step passing; the only problem was in the script (step 13 assumed that opening the device toolbar reloads the page). Dejan reports no code change after the manual test. This review's own checks ran on the current working tree, so they cover the final code either way.

### Verdict

**ACCEPT.** The deactivation endpoint, the read-only rule on the three existing vehicle writes, the audit entry, and the frontend dialog, blocked actions, tooltip, pill, and pop-up all match the slice and `docs/DESIGN.md`. Every automated check was reproduced in an isolated copy, and five additional mutations of my own were all caught by the tests. The real-browser parts (look of the muted row and card, touch behaviour of the bubbles, dialog layout, driver list after a reload) are not testable in jsdom; they rest on Dejan's reported manual run, which I did not observe.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None.

### Acceptance criteria

1. **Administrator 200; Operator and Viewer empty 403; anonymous 401 — PASS.** `[Authorize(Policy = AuthenticationPolicies.Administrator)]` and `[ValidateAntiForgeryToken]` on `POST {id}/deactivate` in `VehiclesController.cs`. Tests: `Operator_and_viewer_get_an_empty_403_and_nothing_changes`, `Restricted_session_gets_an_empty_403…`, `Anonymous_request_gets_an_empty_401…`, `Missing_or_invalid_antiforgery_token_returns_400…`, each asserting no change.
2. **Blank or too-long reason is a field error; unknown 404; inactive `VEHICLE_ALREADY_INACTIVE` — PASS.** `DeactivateVehicleRequestDto` uses `[Required]` (rejects whitespace-only) and `[NormalizedMaxLength(500)]` with the agreed message. Service throws `VEHICLE_NOT_FOUND` then `VEHICLE_ALREADY_INACTIVE` (`Vozilo je već neaktivno.`). Tests cover blank, empty, null, missing, 501 raw/after trim/after collapsing, exactly 500 accepted, 404, and already inactive with the first deactivation kept and no audit entry.
3. **Reply contains stored reason, time, full name; version +1; driver removed; status unchanged — PASS.** `DeactivateOnceAsync` sets every field; the reply is built from the saved entity. The first test seeds `IN_SERVICE` at version 4 with a driver and asserts reply and stored row, the driver unchanged and active, and that `GET` returns the identical body. My mutations "no version raise" (11 tests failed) and "no `DeactivatedByUserId`" (1 failed) were caught.
4. **Audit `CurrentDriver: { Old: driver, New: null }` only when a driver was removed — PASS.** Tests assert the exact key order and values with a driver and the exact JSON without one, and that `ActorName` is the username (DESIGN.md, "Lifecycle, audit, and concurrent changes"). My mutation "audit names the full name" was caught (1 failed).
5. **Two concurrent deactivations: one succeeds, the other `VEHICLE_ALREADY_INACTIVE` — PASS.** The transaction is `Serializable` (SQLite `BEGIN IMMEDIATE`), and the vehicle is read inside it. The race test uses the existing transaction barrier, asserts it released, one 200 and one error, version 2, and a single audit entry. Passed in my full run; the implementer reports 10 of 10 repeated runs (not repeated by me; the slice changes no shared test infrastructure or timing).
6. **Earlier-opened dialog gets 409; with the current version `VEHICLE_INACTIVE` — PASS.** `ThrowIfInactive` follows the 404 and version checks in edit, status change, and assignment, and precedes the no-op and driver checks. Theories over the three actions plus check-order tests (unchanged save, taken plate, unknown or taken driver).
7. **Plate of an inactive vehicle → `VEHICLE_PLATE_TAKEN` — PASS.** `FindByPlateKeyAsync` does not filter by `IsActive` (unchanged code). Two tests cover create and editing another vehicle.
8. **Deactivated row and card: `Neaktivno` with tooltip that a tap opens; `Izmeni` blocked with its bubble; two greyed `Još` items with visible reason; `Deaktiviraj` hidden for an Operator — PASS** in jsdom (dialog success test checks the tooltip text, `aria-disabled` items with visible reason, blocked `Izmeni`, `Deaktiviraj` gone; page tests cover tap, keyboard focus, roles, card). My mutation "`Deaktiviraj` shown on an inactive vehicle" was caught (3 failed). Real look and real touch behaviour: reported by Dejan's manual run (steps 9–14), not independently observed.
9. **Active vehicle cards show the `Aktivno` pill — PASS** (narrow card tests; my mutation removing the card pill was caught, 3 failed). Look: reported by Dejan (step 4).
10. **Pop-up appears once — PASS.** The success test asserts exactly one pop-up `Vozilo BG 253-KL je deaktivirano.`, checked twice.
11. **The removed driver shows no vehicle in the driver list once read again — PASS.** Backend test reads the driver list before and after; frontend test asserts the driver queries are marked stale with no list re-read. End to end: reported by Dejan (step 16).
- **Slice verification item, grey-out of every value — PASS by inspection, look reported by Dejan.** The mute rule in `_lists.scss` covers every class in a vehicle row or card that sets its own colour (plate, make, model, quantity number/unit/note, expiry date and prefix, card facts and heading); the status pill and expiry badges keep their colours as specified. CSS colour cannot be checked in jsdom.

### Tests and verification

- **What the tests prove:** authorization and anti-forgery boundaries with unchanged state; every reason rule at the exact 500/501 boundary after normalization; persisted vehicle fields, audit content, and driver state; rollback when the audit write fails after the vehicle update; 503 after exhausted busy retries with nothing committed; the race; the check order on an inactive vehicle; frontend role visibility, dialog validation, request body and header, in-place row and card update, driver-list stale mark, pop-up count, and failure handling including the unknown-outcome hint.
- **Not proven by tests:** real rendering, colours, bubble placement inside the screen, and real touch input (covered only by the manual script).
- **Independently reproduced** (isolated copy: `git archive` of HEAD plus the working-tree changes, byte-compared with the repository, in the session scratchpad):
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet test TransportManager.sln`: 1012 of 1012 passed.
  - `dotnet format TransportManager.sln --verify-no-changes`: clean.
  - `npm ci`, then `npm run build` (includes `check:api`, so the committed generated schema matches the backend): passed.
  - `npm run lint`: passed.
  - `npx vitest run` from an upper-case `C:` path on an otherwise idle machine: 47 files, 885 tests passed, 109 s.
  - Own mutations, each restored and verified unchanged with `git diff --quiet` in the copy: backend no version raise (11 failed), audit `ActorName` as full name (1 failed), no `DeactivatedByUserId` (1 failed); frontend `Deaktiviraj` on inactive vehicles (3 failed), no card state pill (3 failed).
- **Implementer-reported, not independently confirmed:** race test 10 of 10 repeated runs; the implementer's own mutation list; `npm run generate:api` (its result is confirmed indirectly by `check:api`).
- **User-reported, not independently observed:** the manual script, all steps passing.
- **Required checks not run:** none.
- **Artifacts:** all builds, test databases, `node_modules`, the OpenAPI document, and `wwwroot` output were created inside the isolated copy, which was deleted afterwards. The repository working tree shows the same 18 changed and new files as before the review; nothing in it was written except this review record.

### Scope assessment

The change stays inside the slice. Supporting changes are needed for the approved behaviour: `UserManager` injected into `VehicleService` for the administrator's full name, the new `formatInstantAsLocalDate` (the deactivation instant shown as a local date), and two DESIGN.md notes recording decisions Dejan made at the approval gate (driver list marked stale after every deactivation; no second administrator check inside the transaction). The `Neaktivno` label is a focusable button for a Viewer too; it opens information only and adds no change action. No schema change, no reactivation, no lifecycle filter.

### Completion-report assessment

Accurate: the changed-file list matches `git status`; test descriptions match what the tests assert; build, test, format, lint, and frontend counts were reproduced exactly; the scope and Git state descriptions are correct. The manual script is now reported by Dejan as run and passing; the record's own line "The manual script below is NOT RUN" reflects the time it was written and is not contradicted.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 10, Review 1

Include (from `git status --untracked-files=all`):

```
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/DeactivateVehicleRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Validation/VehicleFieldRules.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
Tests/TransportManager.Api.Tests/Controllers/VehicleDeactivationTests.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/DeactivateVehicleDialog.test.tsx
TransportManager-fe/src/components/DeactivateVehicleDialog.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/utils/vehicleDisplay.test.ts
TransportManager-fe/src/utils/vehicleDisplay.ts
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/10-deactivate-vehicle.implementation.md
docs/features/vehicles-and-drivers/slices/10-deactivate-vehicle.review.md
```

Do not include: nothing else is present in the working tree. Ignored artifacts rewritten by the implementer's runs (`TransportManager-be/TransportManager.Api/openapi/`, `TransportManager-be/TransportManager.Api/wwwroot/`) stay out, as Git ignores them. Nothing unexpected was found.

Suggested commit message:

```
feat(vehicles-and-drivers): deactivate a vehicle

An administrator deactivates a vehicle with a required reason through
POST /api/vehicles/{id}/deactivate. The vehicle stores the reason, time,
and administrator, loses its driver, keeps its status, raises its version,
and gets one VehicleDeactivated audit entry. Edit, status change, and
driver assignment on an inactive vehicle return VEHICLE_INACTIVE.

On /vozila the administrator's Još menu gains Deaktiviraj with a reason
dialog; an inactive row or card is muted, shows Neaktivno with its
deactivation tooltip, and keeps its actions blocked with their reason.
Cards show the Aktivno/Neaktivno pill.
```
