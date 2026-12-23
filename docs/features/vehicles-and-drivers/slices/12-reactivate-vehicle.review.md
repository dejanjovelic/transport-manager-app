# Slice 12 — Reactivate a vehicle: review record

## Review 1 - 2026-12-23 - ACCEPT

Base commit: `ab4ae72`. HEAD: `ab4ae72` (no commits on the branch; the slice is in the working tree). Reviewed implementation-record pass: Pass 1 - 2026-12-23 - initial.

### Verdict

**ACCEPT.** The endpoint, the service, and the `Ponovo aktiviraj` menu item and dialog do what the slice and `docs/DESIGN.md` require. Every check reran green in an isolated copy, my own three mutations were each caught, and the user ran the 12-step manual script with every step matching. That covers the real browser look that jsdom (the simulated browser the frontend tests run in) cannot show. Real layout and pop-up timing are verified only by the user's manual run, not by any automated test.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None.

### Acceptance criteria

1. **Administrator `200`; Operator and Viewer an empty `403`; anonymous `401`: PASS.** `[Authorize(Policy = AuthenticationPolicies.Administrator)]` and `[ValidateAntiForgeryToken]` are on the new action in `VehiclesController.cs`. Tests: the lifecycle test (200), `Operator_and_viewer_get_an_empty_403_and_nothing_changes`, the restricted-session test, `Anonymous_request_gets_an_empty_401_and_nothing_changes`, and the missing or invalid anti-forgery test. Each refusal test also checks that the vehicle and the audit table are unchanged.
2. **Unknown `404`; active vehicle `VEHICLE_ALREADY_ACTIVE`, nothing changes: PASS.** `ReactivateOnceAsync` checks existence, then `IsActive`, inside the transaction. The tests compare the exact code and Serbian message, and check that status, driver, version, and the audit table stay unchanged.
3. **`Aktivno`, `AVAILABLE`, no driver, `deactivation` null, version +1, previous status and driver not restored: PASS.** The lifecycle test deactivates an `IN_SERVICE` vehicle that has a driver, then reactivates it. It asserts the reply, all four stored deactivation fields null, version 6, the driver row untouched, and that `GET` returns the same body. My mutation that left `DeactivatedAtUtc` uncleared failed 2 tests.
4. **Audit `Status` only when not already `AVAILABLE`; earlier deactivation entries unchanged: PASS.** The two audit tests compare the exact `Changes` JSON with and without `Status`. The first also checks that the earlier `VehicleDeactivated` entry keeps its changes and time. This matches DESIGN.md, "Vehicle and driver audit entries".
5. **Of two concurrent reactivations one succeeds, the other `VEHICLE_ALREADY_ACTIVE`: PASS.** The race test uses the factory's transaction barrier (both requests wait until both are ready, then start together). It asserts one `200`, one `VEHICLE_ALREADY_ACTIVE`, version raised once, and one audit entry. It passed in my full run; I did not repeat it 10 times, because the slice does not change shared test infrastructure.
6. **Edit, status change, and driver assignment succeed with the new version; a dialog opened before gets `409`: PASS.** Two theories cover all three actions, at version 4 (succeeds, version 5) and at version 3 (`409 VEHICLE_VERSION_CONFLICT`, nothing changes).
7. **`Ponovo aktiviraj` only on an inactive row or card for an Administrator, asks for confirmation, and afterwards shows the enabled actions and `Aktivno`: PASS.** `VehiclesPage.tsx` adds the item only when `onReactivate` is set (administrator only) and the vehicle is inactive. A Viewer gets no actions at all. Tests: the dialog tests (row and narrow card, nothing sent before confirmation, `Otkaži`, the updated row and card with enabled menu items), the page tests for administrator and operator on an inactive row and card, and the existing Viewer test on an inactive vehicle. Real look: the user's manual steps 5–10 all matched.
8. **The pop-up `Vozilo {plate} je ponovo aktivirano.` appears once: PASS.** The success tests assert exactly one pop-up text. The user's manual steps 8 and 10 confirmed it on screen.

### Tests and verification

What the tests prove: authorization and anti-forgery refusals with no change stored; the exact resulting state in the database and the reply; the exact audit JSON for both cases; rollback of the whole reactivation when the audit insert fails after the vehicle row was written (a database trigger that fires only in that state); `503 DATABASE_BUSY` with nothing committed after the retries run out; the race; and the versioned actions working again. In the frontend: the menu item by role and state, the dialog, the request without a body and with the anti-forgery header, in-place update without a list re-read, the driver list not marked stale, the shared error handling including the remembered-outcome hint, and the pop-up.

What they do not prove: real rendering, layout, and pop-up timing. The user's manual run covers these.

Independently reproduced (isolated Git worktree of `ab4ae72` with the slice diff and untracked files applied, in the session scratchpad; `node_modules` linked to the repository's copy):
- `dotnet build TransportManager.sln`: 0 errors.
- `dotnet test TransportManager.sln`: 1093 of 1093 passed.
- `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
- `npm run build` (includes the stale-generated-file check and `tsc -b`): exit 0, so `api-schema.d.ts` matches the backend.
- `npm run lint`: exit 0.
- `npm test` (upper-case path, no other run active): 54 files, 1011 of 1011 passed, 139 s.
- My mutations, each restored and checked identical:
  - backend, `DeactivatedAtUtc` not cleared: 2 of 19 tests failed;
  - backend, no transaction around the two saves: 11 of 19 failed, including the audit-rollback test;
  - frontend, row and card not updated from the reply: 2 of 7 dialog tests failed.

Implementer-reported, not independently confirmed: the 10 repeated race runs, and the implementer's own eight mutations.

Manual verification: user-reported. The user ran all 12 manual steps, and every step matched the expected result.

Artifacts of my checks: all inside the temporary worktree (bin/obj, the generated OpenAPI file, the `wwwroot` build output, the test databases). The worktree and the `node_modules` link were removed afterwards; the repository's `node_modules` is intact. A patch file, two backup copies, and log files remain in the session scratchpad, outside the repository. The repository working tree is unchanged by the review except for this record.

### Scope assessment

The change stayed within the slice. Necessary supporting work:
- the `DeactivateVehicleDialog.test.tsx` and `VehiclesPage.test.tsx` expectations, because an inactive vehicle now has a third menu item for an administrator;
- the `docs/DESIGN.md` update recording the user's 2026-12-23 decision that vehicles use the `circle-minus` and `circle-check` icons instead of `user-minus` and `user-check`.

Nothing restores the earlier status or driver, there is no schema change, and no driver-reactivation work is included.

### Completion-report assessment

Accurate:
- the changed-file list, matching `git status`;
- the test counts (19 backend, 7 dialog tests);
- the verification table, matching my reruns;
- the scope statement;
- the Git state.

The record correctly marked the manual script as not run at that time; the user has since run it. No overstated or contradicted claims.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 12, Review 1

Include:

```
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/DeactivateVehicleDialog.test.tsx
TransportManager-fe/src/components/ReactivateVehicleDialog.test.tsx
TransportManager-fe/src/components/ReactivateVehicleDialog.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
Tests/TransportManager.Api.Tests/Controllers/VehicleReactivationTests.cs
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/12-reactivate-vehicle.implementation.md
docs/features/vehicles-and-drivers/slices/12-reactivate-vehicle.review.md
```

Do not include: the ignored build outputs rewritten by the implementer's builds (`TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json` and the `wwwroot/` assets); Git already ignores them.

Unexpected items: none.

Suggested commit message:

```
feat(vehicles-and-drivers): reactivate a vehicle

An administrator reactivates an inactive vehicle with
POST /api/vehicles/{id}/reactivate. In one transaction it becomes active,
AVAILABLE, without a driver, with its deactivation data cleared and its
version raised, and one VehicleReactivated audit entry is written (with
Status only when it changed). On /vozila the inactive row and card offer
Ponovo aktiviraj as the last Još item, behind a confirmation dialog, and
update in place with a pop-up.
```
