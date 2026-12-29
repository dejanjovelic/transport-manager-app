# Slice 04 — Deactivate and reactivate a client: review record

## Review 1 - 2026-12-29 - ACCEPT

- Base commit: `e07d01ab3951d22f68660dbb341f4d644b98bdf8` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/trips-deactivate-reactivate-client`.
- Implementation-record pass reviewed: Pass 1 (initial), with the manual verification entry of 2026-12-29.

### Verdict

**ACCEPT.** Every acceptance criterion is met, all tests pass in an isolated copy, and the tests fail when the protected behavior is broken. The automated frontend tests run without a real browser, so the two widths and the look rest on the implementer's headless Edge measurement and the user's manual test, not on this review. No manual step remains before the commit.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Optional improvements:** None.

### Acceptance criteria

1. **Only an administrator can do both; an operator and a viewer get an empty `403` and no button — PASS.** Both endpoints in `ClientsController` use the `Administrator` policy; `ClientsPage` passes the status action only to an administrator. `ClientStatusTests` checks the empty replies and the unchanged data, and `ClientsPage.test.tsx` checks the buttons per role. Allowing an operator to deactivate failed the API test, and showing an operator the button failed the page tests.
2. **The wrong state returns the matching code and changes nothing; of two simultaneous requests one succeeds — PASS.** `ClientService.ChangeIsActiveOnceAsync` checks the state after the transaction has taken the write lock. Removing the check for deactivation, and moving the check for reactivation before the transaction, each failed the simultaneous-request test.
3. **No reason; the audit entry records the user, the time, and the change of `IsActive` — PASS.** The dialog has no input. `ClientStatusTests` compares the operation, user, time, and exact change. The client and its audit entry are saved together: committing before the audit write failed the rollback test.
4. **A panel opened before the change gets `409` on save — PASS.** Both actions raise the version, and the version is checked before the inactive state. Not raising it for reactivation failed the `409` test.
5. **Editing an inactive client returns `CLIENT_INACTIVE` and works again after reactivation — PASS.** The check comes before the unchanged-save check; moving it after failed the test. `Izmeni` is blocked with its explanation on the row and the card; unblocking it failed the page tests.
6. **Repeating an inactive client's name or tax number says that it is inactive — PASS.** Create and edit share one check, which also runs after a race stopped by the unique index. Tests compare the whole messages; removing the added text failed them.
7. **After success or `Otkaži`, focus is on the row's status button, also under its new label — PASS.** One button serves both states. Tests cover the row and the card for both actions; using a separate button per state failed all four focus-after-success tests.
8. **The table fits at 1280 px and the card's buttons stay on one line at 360 px — PASS.** Evidence: the implementer's headless Edge measurement and steps 27 and 28 of the user's manual test. Not reproduced in this review; jsdom cannot measure layout.

### Tests and verification

**What the tests prove.** The backend tests run through the real HTTP pipeline and SQLite, and check stored data and audit entries. They also cover a missing or invalid anti-forgery token, an unknown client, a session with a pending password change, and a locked database followed by a later successful request. The frontend tests run the whole application against a simulated server, and cover a request in flight, failures, and an unknown outcome.

**What they do not prove.** Real layout and rendering (see criterion 8).

**Independently reproduced**, in a temporary copy outside the repository:

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- Backend tests: PASS, 1,348 of 1,348, as two complementary halves at the same time (1,034 controller tests and 314 others).
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `npm run lint`: PASS. `npm run build`, including `check:api`: PASS. The API document came from this review's own build, so the generated types are current. `npm run generate:api` itself was not run; `check:api` covers its result.
- Frontend tests: PASS, 1,222 of 1,222, as three shards at the same time, each in about 4 minutes on a machine with little free memory. The vehicle-page timeout reported in the implementation record did not occur; it stays unexplained, and the slice does not change that page.
- Simultaneous-request tests, both actions, 10 runs (two at a time): PASS, 10 of 10.
- Ten full runs: not needed, because the slice changes no test infrastructure, shared fixture, or timing.

**Mutations run by this review.** Backend rules were broken in two combined builds and frontend rules in one combined run. Every broken rule was caught:

| Broken rule | Failing test |
|---|---|
| An operator may deactivate | refused callers |
| No anti-forgery check on reactivation | anti-forgery |
| Commit before the audit write | failed audit write (deactivation) |
| Version not raised on reactivation | result and version, `409` |
| Inactive check after the unchanged-save check | `CLIENT_INACTIVE` |
| No text about the inactive client | create and edit with an inactive client |
| No state check on deactivation | wrong state, simultaneous requests |
| State check on reactivation before the transaction | simultaneous requests |
| An operator sees the status button | page tests by role |
| `Izmeni` not blocked | page tests by state |
| A separate button per state | four focus tests |
| Dialog usable while the request is in flight | both waiting tests |

**Reported, not independently confirmed:** the headless Edge measurement and the user's manual test (32 of 32 steps). The script and style files built in this review have the same content-hashed names as those in the working tree, so the bundle there matches the final frontend code.

**Required checks not run:** none.

**Artifacts.** Builds, tests, and mutations ran only in temporary copies, which were deleted. Test logs and small scripts remain in the session's temporary folder. The project files were compared by hash after the test runs and had not changed. This review record is the only file written in the repository.

### Scope assessment

The change stays inside the slice. Adding the two new codes to the shared failure helper is necessary supporting work: it gives the new dialog the existing hint after an unknown outcome. The `docs/DESIGN.md` entries record the user's icon and text decisions. Refusing an inactive client on a trip and the same actions for cities are not included.

### Completion-report assessment

Accurate. The changed-file list matches the working tree, and the test counts match this review's runs. It reports the one frontend timeout and the slow machine openly. The difference in manual steps 20 and 24 (the client left the list instead of staying grey) is consistent with the code: with the filter on `Aktivni`, a deactivated client leaves the list when it is read again, and the filter changes only through its own controls.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 04, Review 1

Files that belong to the slice:

```text
Tests/TransportManager.Api.Tests/Controllers/ClientCreateTests.cs
Tests/TransportManager.Api.Tests/Controllers/ClientStatusTests.cs
Tests/TransportManager.Api.Tests/Controllers/ClientUpdateTests.cs
TransportManager-be/TransportManager.Api/Controllers/ClientsController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/ClientService.cs
TransportManager-be/TransportManager.Api/Services/IServices/IClientService.cs
TransportManager-fe/src/api/clients.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/ClientStatusDialog.test.tsx
TransportManager-fe/src/components/ClientStatusDialog.tsx
TransportManager-fe/src/pages/ClientsPage.test.tsx
TransportManager-fe/src/pages/ClientsPage.tsx
TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts
docs/DESIGN.md
docs/features/trips/slices/04-deactivate-and-reactivate-client.implementation.md
docs/features/trips/slices/04-deactivate-and-reactivate-client.review.md
```

Not to include: ignored build and runtime files (`bin/`, `obj/`, `openapi/`, `wwwroot/`, `.vs/`, the local database and its backups). Git already ignores them.

Unexpected items: none.

Suggested commit message:

```text
feat(trips): deactivate and reactivate a client

Administrators can take a client out of use and bring it back with a
button on the row or card, after a confirmation without a reason. An
inactive client cannot be edited, and the message about a repeated name
or tax number says when the existing client is inactive. Each change
gets an audit entry and raises the version, so an edit panel opened
earlier is refused.
```
