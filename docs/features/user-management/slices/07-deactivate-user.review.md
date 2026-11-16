# Slice 07 — Deactivate a user: review record

## Review 1 - 2026-11-16 - ACCEPT

- Base commit: `7537b787b424148c45c333687bd79646c936a2cc` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 1 (2026-11-16, initial), and the user's report with the review request: "Manual script (steps 1–11): all PASS."

### Verdict

**ACCEPT.**

- The endpoint, the check order, the transaction with busy retry, the stamp rotation, the audit entry, and the frontend dialog and blocked states match the slice and `docs/DESIGN.md`.
- I reproduced every automated check in an isolated copy. My own mutations were caught, and the affected test classes passed 10 of 10 repeated runs.
- **Real-browser behavior.** Tooltip placement, the wrapping of three buttons at 375 px, and real focus behavior can be verified only in a browser. They rest on the user's manual run of steps 1–11 (reported PASS), not on my own observation.
- **Last-active-administrator rejection.** `LAST_ACTIVE_ADMINISTRATOR` cannot be reached through the API (finding 1). It is verified at unit level and by my race probe.

### Findings

**Required findings:** none.

**Non-blocking verification gap**

1. **P3 Verification gap — `LAST_ACTIVE_ADMINISTRATOR` cannot be reached through the API for a deactivation.**
   - Requirement: AC 5, "Deactivating the only active administrator returns `400` `LAST_ACTIVE_ADMINISTRATOR`."
   - Evidence:
     - `RequireActingAdministratorAsync` (`UserManagementService.cs`, around line 707) requires the actor to be active, with the single role `Administrator`. The own-account check rejects actor = target.
     - So when the rule is evaluated, the actor always counts as another active administrator, and the implementer's mutation M6 survived.
     - DESIGN ("the acting administrator normally remains active, so this rule mainly guards the race") anticipates this. Slice 06 has the same situation, accepted there as decision 4.
     - The Slice 07 record states the limitation under Remaining issues. It does not record that the user accepted it for this slice.
   - My probe (R4): with the in-transaction actor re-check removed from deactivation only, the mutual-deactivation race test returned `[OK, BadRequest]` instead of `[OK, Unauthorized]`. The only remaining `400` on that path is `LAST_ACTIVE_ADMINISTRATOR` (antiforgery was valid, and the target was active and not the actor). So the rule is wired and stops the second deactivation when the actor check does not.
   - Correction boundary: none required. The user may accept this as for Slice 06.

**Open decisions**

1. **A window-focus refetch removes the deactivated row from the `Aktivni` view before a filter, page, or reload change.**
   - Observed (derived from configuration, not run in a browser):
     - `createQueryClient` (`src/api/queryClient.ts`) turns off only `retry` and `refetchOnReconnect`.
     - The list query in `UsersPage.tsx` sets no `staleTime`.
     - With TanStack Query 5 defaults (`refetchOnWindowFocus: true`, `staleTime: 0`), the visible list refetches when the browser window regains focus. A deactivated row then disappears from `Aktivni`.
   - Consequence: DESIGN says the row "stays in the current filtered view until the list is read again (filter, page, or reload)". It does not say whether a focus refetch counts as reading the list again. The same applies to the edit and role-change rows from Slices 05 and 06, so this is not introduced by this slice.
   - Decision needed: whether a focus refetch is an acceptable "read again", or whether user-list queries should not refetch on focus.

**Optional improvements:** none.

### Acceptance criteria

1. **`200`, `IsActive = false`, rotated stamp, one audit entry with old/new `IsActive` and the stamp rotation, no reason — PASS.**
   - Implementation: `DeactivateOnceAsync` sets `IsActive = false` and calls `UpdateSecurityStampAsync`, which saves both in one update. It adds the `UserDeactivated` entry with `{ IsActive: { Old: true, New: false }, SecurityStampRotated: true }`, matching the confirmed DESIGN bullet.
   - Tests: `Deactivating_an_active_account_returns_200_…` asserts the body, the stored state, unchanged other fields, the exact audit keys, the absence of secrets, and the log line. `A_body_is_not_needed_…` shows that a sent `reason` is never stored.
   - My mutations: R1 (`IsActive` not set) failed 9 tests. R2 (audit not added) failed 8 tests.
2. **Next request `401`; later sign-in fails with the uniform `SIGN_IN_FAILED` — PASS.**
   - `The_deactivated_users_next_request_gets_401_…` covers two devices, compares the raw body with the body of a wrong-password attempt, and checks that no session was created.
   - The user's manual step 11 is reported PASS in a real browser.
3. **Leaves the active count, listed under `Neaktivni` and `Svi`, still returned by `GET {id}` — PASS.**
   - Backend: `The_deactivated_account_leaves_the_active_count_…`.
   - Frontend: `applyDeactivation` lowers the count on cached pages. The success test shows `Aktivnih naloga: 1` without a list read.
   - Manual steps 8 and 10 are reported PASS.
4. **`ACCOUNT_ALREADY_INACTIVE`, `OWN_ACCOUNT_ACTION_FORBIDDEN`, `USER_NOT_FOUND` — PASS.**
   - One test each, plus the double-deactivation test. The check order matches DESIGN "User-management rejections".
   - My mutation R3 (inactive check removed) failed 2 tests.
5. **Only active administrator gives `LAST_ACTIVE_ADMINISTRATOR`; of two mutual deactivations, at most one succeeds — PASS, with limitation.**
   - Race: `Two_administrators_deactivating_each_other_…` (with `TransactionBarrier`) expects `[OK, Unauthorized]`, one active administrator, and one audit entry. It passed 10 of 10 repeated runs.
   - Rule: evaluated inside the transaction on fresh data. It is covered by domain tests, and by my probe R4 as the backstop.
   - Limitation: the `400` cannot be reached through the API (finding 1).
6. **An operator or a `Neispravna uloga` account never triggers the check — PASS.**
   - `WouldDeactivationLeaveNone` requires `targetCounts`.
   - Domain theory cases cover an operator, a viewer, no role, and several roles. Integration cases cover deactivating no-role and multi-role accounts with their roles unchanged.
7. **Any rejection writes nothing, adds no audit entry, ends no session — PASS.**
   - Every rejection is thrown before the first write, and the `catch` discards the transaction.
   - `AssertNothingWrittenAsync` (`IsActive`, both stamps, no audit entry) runs in every rejection test. Session survival is asserted in the own-account and busy tests.
8. **No reason field; blocked on the own row; a deactivated account's other actions blocked — PASS.**
   - The dialog has no inputs (asserted). The `RuleBlockedButton` reasons come in the order own row first, then inactive.
   - Edit and role were already blocked on inactive rows from Slices 05 and 06; the page tests assert all three.
   - My frontend mutation F-B (own-row block dropped) failed 2 tests.
   - Real-browser appearance rests on the user's manual steps 3, 4, 8, and 9 (reported PASS).

### Tests and verification

**What the tests prove**

- Over HTTP, against a real temporary SQLite database:
  - success, persisted state, and the audit entry;
  - session revocation and the uniform sign-in failure;
  - list and detail reads;
  - each rejection code with nothing written;
  - antiforgery and policy rejections;
  - the actor re-check variants;
  - exhausted busy retries returning `503`;
  - the mutual race.
- Frontend, in jsdom:
  - the dialog's request shape;
  - the in-place row update and the count update;
  - the shared failure handling, including the remembered-outcome hint without the password note;
  - closing locked while the request is in flight;
  - the blocked states.

**What they do not prove**

- `LAST_ACTIVE_ADMINISTRATOR` through the API (finding 1).
- The `500` for an Identity `ConcurrencyFailure` from `UpdateSecurityStampAsync`. The record argues it cannot be reached under SQLite serializable transactions, where a conflicting commit surfaces as `SQLITE_BUSY` and is retried. I did not confirm or refute this.
- CSS, tooltip, and real browser focus.

**Independently reproduced**

These ran in an isolated copy of the working tree in the session scratchpad. The copy excluded `.git`, `bin`, `obj`, `wwwroot`, `openapi`, `node_modules`, `*.db*`, `Logs`, and `docs/conversations`. The real `node_modules` was linked through a junction. Every changed file in the copy was byte-identical to the working tree (`cmp`).

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `dotnet test TransportManager.sln` (full) | PASS, 583/583 |
| `UserDeactivationTests` + `ActiveAdministratorsTests` + `UserRoleChangeTests`, 10 runs after rebuilding the restored code | PASS, 10/10 runs, 80/80 each |
| `npm run lint` | PASS |
| `npx vitest run` (PowerShell) | PASS, 336/336 |
| `npm run build` (includes `check:api`) | PASS; the generated schema is current, and its diff adds only `/api/users/{id}/deactivate` |

My mutations (each file was restored and verified by `cmp` or SHA-256 before the next step):

| # | Mutation | Result |
|---|---|---|
| R1 | `user.IsActive = false` removed | Caught, 9 tests failed |
| R2 | Audit entry not added | Caught, 8 tests failed |
| R3 | `ACCOUNT_ALREADY_INACTIVE` check disabled | Caught, 2 tests failed |
| R4 | In-transaction actor re-check skipped (probe) | Race test failed with `[OK, BadRequest]`: the last-administrator rule stops the second request |
| F-A | Dialog closable while the request is in flight | Caught, 1 test failed |
| F-B | Own-row deactivate block dropped | Caught, 2 tests failed |

**Reported but not independently confirmed**

- The implementer's mutations M1–M7 and F1–F5. I did not repeat them; R1–R3 and F-A/F-B overlap in area.
- The manual script, steps 1–11: reported PASS by the user (in the record and in this review request). I did not observe it.

**Required checks not run:** none. The optional manual step 12 (cleanup) was not reported.

**Artifacts**

- The copy's build wrote `bin`, `obj`, `openapi`, and `wwwroot` inside the copy. The tests created temporary SQLite databases, which the test factory deletes. A backup of `UserManagementService.cs` was written to Git Bash `/tmp` during the mutations.
- Afterwards, the junction was removed first (the real `node_modules` was verified intact), then the copy and the backup. Nothing was written to the repository except this record. `git status` is the same as at the start of the review.

### Scope assessment

The work stayed within the slice.

- Necessary supporting work:
  - extracting `CountOtherActiveAdministratorsAsync` and `LastActiveAdministrator()` from the role change, which is behavior-preserving (`UserRoleChangeTests` 10/10);
  - the confirmed `UserDeactivated` DESIGN bullet;
  - updating the pinned `Radnje` cell text in the existing column test.
- Not implemented, as required: reactivation, a reason, deletion, and the blocked states of Slices 09 and 10.

### Completion-report assessment

**Accurate**

- The changed-file set. It matches `git status --untracked-files=all` exactly.
- The test counts: 17 methods and 21 cases in `UserDeactivationTests`, 16 dialog tests, 583 backend, 336 frontend.
- The check order, the contract, and the Git state (HEAD `7537b78`, nothing committed).
- The disclosure that M6 survived and why.
- The Git Bash vitest limitation.

**Incomplete:** the record does not say whether the user accepted the unreachable `LAST_ACTIVE_ADMINISTRATOR` path for this slice, as Slice 06 decision 4 did.

**Unsupported or contradicted:** nothing found.

### Handoff

Ready to accept and proceed. Before committing, the user may record acceptance of finding 1 and decide the focus-refetch open decision; neither blocks.

**Commit proposal — Slice 07, Review 1**

Include:

```
Tests/TransportManager.Api.Tests/Controllers/UserDeactivationTests.cs
Tests/TransportManager.Api.Tests/Domain/ActiveAdministratorsTests.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/ActiveAdministrators.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/utils/userCache.ts
docs/DESIGN.md
docs/features/user-management/slices/07-deactivate-user.implementation.md
docs/features/user-management/slices/07-deactivate-user.review.md
```

Do not include (all ignored): `bin/`, `obj/`, `openapi/`, `wwwroot/`, `transport-manager.db*` (the local database, which also holds the manual-test account `test-deakt` unless step 12 was run), `node_modules/`, `.vs/`, `.claude/settings.local.json`, `TransportManager-be/.claude/`, `*.csproj.user`, and `docs/conversations/`.

Unexpected: nothing.

Suggested commit message:

```
feat(user-management): deactivate a user with session revocation and last-administrator guard

Adds POST /api/users/{id}/deactivate (antiforgery, no body, no version). Inside one
busy-retried transaction it re-checks the acting administrator, then rejects an unknown
target, the own account, an already inactive account, and the last active administrator.
On success it sets IsActive = false, rotates the security stamp so every session ends,
and adds a UserDeactivated audit entry without a reason.

The user list gets a Deaktiviraj action with a confirmation dialog that reuses the shared
write-failure handling. It is blocked with a tooltip on the own row and on deactivated
accounts. A success updates the row in place and lowers the cached active-account count.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
