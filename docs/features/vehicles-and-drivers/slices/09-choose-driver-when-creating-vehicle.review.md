# Slice 09 — Choose a driver when creating a vehicle: review record

## Review 1 - 2026-12-16 - ACCEPT

- Base commit: `f78268a44466526da57631e13431a24997a6c07d` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Implementation record reviewed: Pass 1 - 2026-12-16 - initial.
- The user reported that all 19 steps of the manual browser script gave the expected result.

### Verdict

`ACCEPT`. Every acceptance criterion is implemented and covered by tests that fail when the behavior is broken. The user ran the browser script. One open decision remains: when the driver list cannot be reloaded after a refusal, the dropdown stays locked on the refused driver. This does not block acceptance, because the design does not define this case and the panel recovers on the next save once the list loads.

### Findings

**Required findings:** None.

**Open decisions**

1. **After a failed reload, the dropdown stays locked on the refused driver** (Open decision, P3).
   - Observed, confirmed by a temporary test in an isolated copy: the user chooses `Ilić Ana` and saves. The server answers `DRIVER_ALREADY_ASSIGNED`. The reload of the driver list then fails (for example with a `500`). The panel shows `Lista vozača trenutno nije dostupna.`, and the dropdown is disabled but still shows `Ilić Ana`. The next `Sačuvaj` sends `driverId: 9` again, so the server refuses it again.
   - Consequence: while the list cannot be loaded, the user cannot switch to `— bez vozača —` and save the vehicle without a driver. Closing the panel loses the typed input. The state clears once a later reload succeeds, because each refusal reloads the list again. Separately, the approved preview said that saving without a driver stays possible when the list fails to load. That holds for the first load, but not for this reload case.
   - Location: `TransportManager-fe/src/components/CreateVehicleDialog.tsx`. The dropdown is disabled through `disabled={!unassigned.isSuccess}`, and the fallback to no driver runs only when the list changes. A failed reload keeps the old list.
   - The `Dodeli vozača` dialog from Slice 08 (`AssignVehicleDriverDialog.tsx`) uses the same pattern.
   - Decision needed: keep this behavior, or reset the choice to `— bez vozača —` when the reload after a refusal fails, in this panel only or in both dialogs.

**Optional improvements:** None.

### Acceptance criteria

1. **A free driver returns `201` with that `currentDriver`, and the driver list shows the new plate:** PASS.
   - Implementation: `VehicleService.CreateOnceAsync` stores `CurrentDriverId` and builds the reply's `currentDriver` from the driver it read. The panel marks the driver list stale when `created.currentDriver` is set.
   - Tests: `Create_with_a_free_driver_returns_201_with_that_driver_and_the_driver_list_shows_the_plate` (Operator and Administrator) checks the reply, the stored row, `GET /api/vehicles/{id}`, and the driver list. The frontend test "sends the chosen driver… marks the driver list stale" covers the panel.
   - My own mutation: dropping the reply's `currentDriver` failed both role cases.
2. **A driver on `BG 253-KL` returns `DRIVER_ALREADY_ASSIGNED` with its message; an unknown driver returns `404` `DRIVER_NOT_FOUND`; nothing is created in either case:** PASS.
   - Tests: the "driver on another vehicle" test checks the message, that the vehicle count is unchanged, and that no audit entry or error log was written. The "unknown driver" test checks that nothing was written.
3. **Of two simultaneous creates with the same driver, one succeeds and the other gets `DRIVER_ALREADY_ASSIGNED`, not `500`:** PASS.
   - Implementation: the `DbUpdateException` filter also catches a violation of the unique index on `Vehicles.CurrentDriverId` (the database rule that one driver can be on only one vehicle). The handler reads both again, the plate first.
   - Test: `Concurrent_creates_with_one_driver_produce_one_201_and_one_driver_already_assigned`. It holds both requests at the existing transaction barrier (a test hook that makes both pass the checks before either one saves). It asserts one vehicle, one audit entry, and no unexpected-error log.
   - The implementer reported 10 repeated runs; I did not repeat them.
4. **The audit records the chosen driver reference, or `null`:** PASS.
   - Tests: `Audit_entry_records_the_chosen_driver_reference` checks the exact shape `{ Id, Name: "Petrović Marko" }` and that a later rename does not change it. The existing audit test covers `null`.
5. **Check order: a taken plate plus a driver on another vehicle gives `VEHICLE_PLATE_TAKEN`; an unknown driver plus a taken plate gives `404`:** PASS.
   - Tests: the two check-order tests, plus a race test where both the same plate and the same driver collide and the loser gets `VEHICLE_PLATE_TAKEN`.
6. **Frontend (from the slice text): an optional field with the hint, the reload after `DRIVER_ALREADY_ASSIGNED`, the same pop-up:** PASS.
   - Tests: 10 jsdom tests in the "driver field" group. jsdom simulates a browser page without a real browser.
   - Real browser: verified by the user's run of the 19-step script (user-reported).

### Tests and verification

- **What the tests prove:**
  - Backend: the persisted state, the reply, the audit content, the error codes and messages, the check order, and both race paths.
  - Frontend: the options and their order, the hint as the dropdown's description, the request body, the staleness of the driver list, the reload with a fallback to no driver, no reload on window focus, and saving when the list fails to load.
- **What they do not prove:** the next save after a failed reload (see the open decision; the existing test only checks the message).
- **Reproduced independently**, in an isolated copy under the session scratchpad (backend copied without `.git`, `bin`, `obj` and databases; frontend copied with a link to the real `node_modules`):
  - `dotnet build TransportManager.sln`: 0 errors.
  - `VehicleCreateTests`: 86 of 86 passed.
  - `dotnet format --verify-no-changes`: passed.
  - `CreateVehicleDialog.test.tsx`: 36 of 36 passed.
  - `npm run lint`: passed.
  - `tsc -p tsconfig.app.json --noEmit`: passed.
  - `npm run check:api` against the freshly built OpenAPI document: passed, so the generated type file is current.
  - Mutation, backend: the reply omits `currentDriver`. 2 tests failed; the file was restored and checked with `cmp`.
  - Mutation, frontend: an unknown outcome no longer marks the driver list stale. 1 test failed; the file was restored and checked with `cmp`.
  - Probe: the temporary test for the failed reload described in the open decision.
- **Reported by the implementer, not repeated here:**
  - the full backend suite (972 tests);
  - the full frontend suite (860 tests);
  - the 10 repeated runs of the vehicle and driver test classes;
  - `npm run build`;
  - the implementer's own mutation checks.
- **Manual script:** all 19 steps were reported as expected by the user.
- **Artifacts:** the isolated copy (including its build outputs, OpenAPI file and temporary test databases) was deleted. The `node_modules` link was removed without touching the real folder. Nothing in the repository working tree was created or changed, apart from this review record.

### Scope assessment

The change stays inside the slice.
- Necessary supporting changes:
  - `getAssignableDrivers` with an optional `vehicleId`, and the new picker query key;
  - the optional `driverId` on the form type;
  - the unknown outcome (a lost connection) now also marks the driver list stale. The design requires this, because the create may have given the driver a vehicle.
- The backend `GET /api/drivers/assignable` and the `Dodeli vozača` dialog are unchanged.
- Inactive drivers are correctly left to Slice 13.

### Completion-report assessment

- **Accurate:**
  - the list of changed files, which matches `git status`;
  - the base SHA;
  - the description of the tests;
  - the check order.
- **Incomplete:** the record says that if the reload fails, the failure message joins the messages. It does not say that the dropdown then stays locked on the refused driver, and the approved choice "saving without a driver stays possible when the list fails to load" does not cover this case. This is recorded above as an open decision.
- No contradicted claims.

### Handoff

Ready to accept and proceed. Decide separately whether to change the failed-reload behavior described in the open decision.

#### Commit proposal — Slice 09, Review 1

Files that belong to the slice:

```
Tests/TransportManager.Api.Tests/Controllers/VehicleCreateTests.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Vehicles/CreateVehicleRequestDto.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/drivers.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/CreateVehicleDialog.test.tsx
TransportManager-fe/src/components/CreateVehicleDialog.tsx
TransportManager-fe/src/utils/vehicleForm.ts
docs/features/vehicles-and-drivers/slices/09-choose-driver-when-creating-vehicle.implementation.md
docs/features/vehicles-and-drivers/slices/09-choose-driver-when-creating-vehicle.review.md
```

- Exclude: nothing else is in the working tree. Ignored build outputs (`bin/`, `obj/`, `openapi/`, the backend `wwwroot/`) and the local database stay out.
- Unexpected items: none.

Suggested message:

```
feat(vehicles-and-drivers): choose a driver when creating a vehicle

POST /api/vehicles accepts an optional driverId: an unknown driver returns
404 DRIVER_NOT_FOUND, a driver on another vehicle returns
DRIVER_ALREADY_ASSIGNED, and a taken plate comes first. A concurrent create
that hits the current-driver index gets the same error, not 500. The
VehicleCreated audit entry records the driver reference.

The Novo vozilo panel gains an optional Vozač dropdown fed by
GET /api/drivers/assignable, reloads it after DRIVER_ALREADY_ASSIGNED, and
marks the driver list stale after creating with a driver.
```
