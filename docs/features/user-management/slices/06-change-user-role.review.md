# Slice 06 — Change a user's role: review record

## Review 1 - 2026-11-15 - ACCEPT

- Base commit: `6269c23003dae67365d58c8d24b4e4af39a37bf4` (`master`). HEAD: the same commit; everything reviewed is uncommitted working-tree change.
- Implementation record reviewed: Passes 1–3 (latest: Pass 3, 2026-11-15, correction).

### Verdict

**ACCEPT.**

The backend workflow, the frontend dialog and row actions, and the design-record additions meet every acceptance criterion. Most criteria are backed by independently reproduced tests and my own mutations; criteria 7 and 8 rest on unit tests and code inspection under the user's verification decision 4. I found no defects, authoritative violations, or scope creep.

Limitations that remain:

- **Unattributed frontend failure.** One of 13 full frontend runs had a single test failure. I did not capture which test it was, and it did not recur in 12 later full runs or in 6 runs of the four test files the slice changed (finding 1).
- **Real-browser checks.** The Pass 3 speech-bubble tooltip (CSS only) is verified only manually. The record does not show that Pass 3 manual check 1 was run.
- **Last-active-administrator rule below the API.** `LAST_ACTIVE_ADMINISTRATOR` cannot be reached through the API, so it is verified only at unit level. The user accepted this as decision 4.

### Findings

**Required findings:** none.

**Non-blocking verification gap**

1. **P3 Verification gap — one unattributed intermittent frontend test failure.**
   - What happened: after my frontend mutation runs (all restores verified by SHA-256), one full `npx vitest run` reported `Tests 1 failed | 315 passed (316)`. I captured only the summary lines, so the failing test is unknown.
   - Evidence: 12 later full runs passed 316/316. Six runs of `UsersPage`, `ChangeUserRoleDialog`, `DialogSessionInteraction`, and `EditUserProfileDialog` passed 104/104.
   - Why it matters: the slice adds timer-driven tests (`DialogSessionInteraction` uses `clock.advance`) and changes several shared UI test files. If the flaky test is one of them, the review rule makes it a required finding. I could not attribute it.
   - Smallest correction boundary: none required now. If a failure shows up again in local runs or CI, capture the test name and message and attribute it before the next slice builds on these tests.

**Open decisions**

1. **A row whose role changed stays under a role filter that no longer matches it.**
   - Observed: after a successful change, `replaceUserRows` patches the row in every cached list page and nothing is refetched, as DESIGN asks ("update the row without a refetch").
   - Consequence: with the role filter `Operater`, a user changed to `Posmatrač` stays in the filtered list, showing `Posmatrač`, until the next list read. Cached pages for other filters don't contain the user until they are refetched. Profile edits behave the same way for search and sort.
   - Decision needed: keep this as is, or mark the list queries stale after a successful role change (for example `invalidateQueries` with `refetchType: "none"`, as the unknown-outcome path already does).

**Optional improvements:** none.

### Acceptance criteria

1. **Valid change: `200`, exactly the requested role, a rotated stamp, and one audit entry with the previous and new role — PASS.**
   - Implementation: `UserManagementService.ChangeRoleOnceAsync` calls `RemoveFromRolesAsync`, `AddToRoleAsync`, and `UpdateSecurityStampAsync`, adds a `UserRoleChanged` entry with `Roles { Old, New }` and `SecurityStampRotated`, and saves and commits in one transaction.
   - Tests: `Valid_change_…`.
   - My mutations: B1 (skip role removal) was caught by 9 failures; B4 (drop the audit entry) by 6.
2. **The affected user's next request gets `401`; after signing in again, the new role — PASS.**
   - Implementation: the security-stamp rotation, combined with the existing per-request stamp validation.
   - Tests: `The_affected_users_next_request_…` covers two devices and `CurrentSessionDto.Role`. `A_demoted_administrator_…` covers `401`, then `403` from the policy.
   - The real browser was verified by the user in Pass 1 manual steps 6–7 (implementer-reported).
3. **No role or several roles become exactly one — PASS.**
   - Tests: `An_account_without_exactly_one_role_…` (empty, `Viewer,Administrator`, `Operator,Viewer`), including the sorted audit `Old` lists.
   - My mutations: B1 caught; B2 (no-op when the role is merely included) caught.
4. **The same single role with the current stamp is a no-op — PASS.**
   - Implementation: `previousRoles is [var only] && only == role` commits an empty transaction and returns before any write.
   - Test: `Saving_the_same_single_role_…` checks both stamps unchanged, no audit entry, the session alive, and no log.
   - My mutation: B2 caught.
5. **A stale stamp returns `409`, also for the same role — PASS.**
   - Implementation: the sent stamp is compared before any state rule, and before the no-op branch.
   - Tests: `A_stale_stamp_…`, with `Viewer` and with `Operator` (the same role).
6. **Own account `403`, deactivated `400` with the edit message, unknown id `404` — PASS.**
   - Implementation: the check order matches DESIGN ("request format, acting administrator, target exists, own account, stale stamp, state and business rules").
   - Tests: the own-account test with a current and a stale stamp, both deactivated tests, the unknown-id test.
   - My mutation: B3 (remove the inactive check, role change only) caught.
7. **Demoting the only active administrator returns `400`; of two mutual demotions, at most one succeeds — PASS.**
   - `400`: unit level only, because it cannot be reached through the API (decision 4, accepted by the user). The rule runs inside the transaction on freshly read data, as DESIGN requires.
   - Race: `Two_administrators_demoting_each_other_…` with `TransactionBarrier` expects `[OK, Unauthorized]`, one active administrator, and one audit entry. It passed in 10 of 10 repeated runs.
8. **A locked administrator and one with a pending password change count — PASS** (unit tests and code inspection).
   - `ActiveAdministrators.Counts` reads only `IsActive` and the roles, through `UserRoles.TryGetSingleRole`. The service passes `candidate.IsActive` and the stored roles, and never `LockoutEnd` or `MustChangePassword`.
   - This cannot be observed through the API, for the same reason as criterion 7.
9. **Any rejection writes nothing and ends no session — PASS.**
   - Every rejection test calls `AssertNothingWrittenAsync` (roles, both stamps, `IsActive`, no audit entry). Where the target has a session, the tests check that it is still valid.
   - Rejections are thrown before any write, and the `catch` discards the transaction.
10. **An invalid role returns the `400` `ValidationProblemDetails` with `Izabrana uloga nije ispravna.` under `role` — PASS.**
    - Implementation: `ChangeUserRoleRequestDto` uses `[Required]` and `[UserRole]` with `UserFieldMessages.Role`.
    - Tests: `An_invalid_role_…` (six values) and `Missing_fields_…`.
11. **The dialog is blocked with an explanation on the own row and on a deactivated account, and updates the row from the response — PASS** in automated tests.
    - Implementation: `UsersPage.UserRow` with `RuleBlockedButton`; the own row is matched through `useAuth().session.username`. `ChangeUserRoleDialog` calls `replaceUserRows` after a save.
    - My mutations: F-A (own row never recognized) caught by 3 failures; F-B (no row update) by 1; F-C (role action enabled on a deactivated row) by 1.
    - The real browser is user-reported PASS for Pass 1 and Pass 2. The Pass 3 bubble styling is NOT VERIFIED here.

### Tests and verification

**What the tests prove**

- Persisted state: roles, both stamps, `IsActive`, and audit rows, read back from the database.
- Session revocation across clients.
- Policy and actor-recheck boundaries.
- The race through the transaction barrier.
- Frontend observable behavior: blocked-button semantics, focus, the 409 reset, cache updates, and the Escape rule.

**What they do not prove**

- `LAST_ACTIVE_ADMINISTRATOR` and the counting of locked or pending-change administrators through the API. This is structurally unreachable; the implementer's mutation M6e survived.
- CSS behavior: the cursor and the tooltip look and position (jsdom applies no styles).

**Independently reproduced**

I ran these in an isolated copy of the working tree in the session scratchpad. The copy excluded `.git`, `bin`, `obj`, `wwwroot`, `openapi`, the `*.db*` files, and `docs/conversations`, and linked the real `node_modules` through a junction.

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format --verify-no-changes`: PASS.
- `dotnet test TransportManager.sln`: PASS, 555/555.
- `UserRoleChangeTests` and `ActiveAdministratorsTests` (52 tests) run 10 times: 10 of 10 PASS.
- `npm run check:api`: PASS.
- `npm run lint`: PASS.
- `tsc -b`: PASS.
- `npm run build`: PASS (it wrote to the copy's `wwwroot`).
- Full `npx vitest run`, 13 runs: 12 passed 316/316, and 1 had 1 failure, unattributed (finding 1).
- The four slice-touched frontend test files, run 6 times: 104/104 each time.
- My own mutations, B1–B4 and F-A–F-C: all caught, all restores verified by SHA-256.

**Implementer-reported, not independently confirmed**

- The implementer's mutations M1–M8 and F1–F7, and the Pass 2 click-guard mutation.
- The red-first runs.
- The user's manual test results for Passes 1 and 2.

**Required checks not run**

- Pass 3 manual check 1 (speech-bubble look). The record does not show it was run.

**Artifacts and cleanup**

- I created only the scratchpad copy (including its build outputs, temporary test databases, and `wwwroot`), logs, and a mutation helper script.
- The copy and logs were deleted after the review. The junction was removed first, and the real `node_modules` is intact.
- I ran no build, test, or tool in the original working tree, so its ignored outputs were not touched by this review. `git status` shows the same 25 entries as before.

### Scope assessment

The work stayed inside the approved slice: the endpoint, the workflow and the rule, the audit entry, revocation, the dialog, and the row action.

These supporting changes are justified:

- `ReadActor`, `utils/userCache.ts`, and `roleMessage`: behavior-preserving extractions that avoid a third copy.
- The `Dialog` Escape rule: the user's decision, recorded in DESIGN.
- The edit-dialog focus: a condition from Slice 05 Review 1.
- `RuleBlockedButton`, including on `Novi korisnik`: the user's decision recorded in DESIGN on 2026-11-14 as a rule for every blocked button. It reaches beyond the role action, but it is authorized and recorded, so it is not scope creep.

### Completion-report assessment

**Accurate**

- The changed-file lists, which match the diff across all passes.
- The test counts (555 backend; 316 frontend after Pass 2).
- The check order.
- The disclosure that `LAST_ACTIVE_ADMINISTRATOR` is verified only at unit level, with the surviving M6e.
- The Git state.

**Incomplete**

- Pass 3's handoff depends on manual check 1, and its result is not recorded.

**Contradicted:** nothing found.

### Handoff

Ready to accept and proceed. Before committing, run Pass 3 manual check 1 (speech-bubble tooltip) if you haven't yet. The open decision about role-filtered list pages can be taken now or deferred.

#### Commit proposal — Slice 06, Review 1

Include:

```
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/ActiveAdministrators.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/ChangeUserRoleRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
Tests/TransportManager.Api.Tests/Controllers/UserRoleChangeTests.cs
Tests/TransportManager.Api.Tests/Domain/ActiveAdministratorsTests.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/ChangeUserRoleDialog.tsx
TransportManager-fe/src/components/CreateUserDialog.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.tsx
TransportManager-fe/src/components/RuleBlockedButton.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/utils/userCache.ts
TransportManager-fe/src/utils/userForm.ts
docs/DESIGN.md
docs/features/user-management/slices/06-change-user-role.implementation.md
docs/features/user-management/slices/06-change-user-role.review.md
```

Exclude (ignored, local, or build and runtime artifacts):

- `.claude/settings.local.json`, `.vs/`, and `TransportManager-be/.claude/`
- `bin/`, `obj/`, `openapi/`, and `wwwroot/`
- `transport-manager.db*`
- `node_modules/`
- `docs/conversations/`

Unexpected: nothing.

Suggested message:

```
feat(user-management): change a user's role with session revocation and last-administrator guard
```
