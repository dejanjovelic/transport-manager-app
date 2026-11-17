# Slice 09 — Reset a user's password: review record

## Review 1 - 2026-11-17 - ACCEPT

- Base commit: `17cd2ab764fd47d4b1db53a13c2f064a5dcb9fe4` (the base reported by the implementation record).
- HEAD reviewed: `17cd2ab764fd47d4b1db53a13c2f064a5dcb9fe4` (same commit; all slice changes are uncommitted in the working tree).
- Implementation record reviewed: Pass 1 (2026-11-17, initial), including its "Manual verification" addendum (user, 2026-11-17).

### Verdict

**ACCEPT.** The endpoint, the service workflow, the audit entry, and the frontend action match the slice and the confirmed decisions in `docs/DESIGN.md`. Every acceptance criterion has adequate evidence. In an isolated copy I reproduced the backend build, the format check, the full backend suite (632/632), the API type regeneration (no difference), the frontend build, lint, and tests (380/380). All 8 of my backend mutations and all 6 of my frontend mutations were caught, and a temporary probe confirmed that a failed audit write rolls back the password change. The real-browser part of the last criterion (tooltips on hover and focus, real dialogs, a real session ending in a second window) rests on the user's reported manual run (steps 1–47 PASS); I did not run a browser myself.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Optional improvements:**

1. **No permanent test that a failed audit write rolls the reset back.**
   - Why it matters: the reset does three Identity saves (password removal, password assignment, account update) inside the transaction before the audit insert. DESIGN requires that "a failed audit write rolls the change back" (`docs/DESIGN.md`, audit bullets). The busy-database test fails when the transaction starts, so it does not cover a failure after partial work. Slice 08's review raised the same gap for reactivation, and it is still open there too.
   - Evidence that the behavior is correct: I added a temporary service-level probe in the isolated copy that fails the `INSERT INTO "AuditEntries"` command during a reset of a locked account. It passed: the account snapshot, the old password, and the empty audit table were unchanged. With the transaction start removed from `ResetPasswordOnceAsync`, the probe failed, so it is a valid check. The probe was deleted with the copy.
   - Smallest boundary: one service-level test in the style of `UserProfileEditServiceTests.Failed_audit_write_rolls_the_profile_change_back`, possibly shared with reactivation. Not required for acceptance.

### Acceptance criteria

| # | Criterion | Status | Evidence | Limitation |
|---|---|---|---|---|
| 1 | Active account → `200 { user, temporaryPassword }`; all fields written in one transaction | PASS | `ResetPasswordOnceAsync` opens the transaction, re-checks, calls `IssueTemporaryPasswordAsync` (remove + add password, `MustChangePassword`, `LockoutEnd`, `AccessFailedCount`, update), adds the audit entry, saves, commits. The success test asserts the exact body keys and every stored field. My rollback probe confirms atomicity after partial work; my mutations removing the transaction, the count reset, and `MustChangePassword` were caught. | — |
| 2 | Old password fails; temporary password gives a restricted session | PASS | `The_old_password_no_longer_signs_in_…`: old password gets the same body as a wrong password; new one gives `RequiresPasswordChange` and `403` on application access. | — |
| 3 | Every existing session gets `401` on its next request | PASS | Both password operations rotate the stamp; `Every_existing_session_…` checks two sessions get `401` and the admin's survives. | — |
| 4 | Running lockout cleared and recorded | PASS | `lockoutWasRunning = user.LockoutEnd > now` before the clear. Success test (running lockout), no-lockout and expired-lockout tests, and the service theory with `MutableTimeProvider` at 1 s before, exactly at, and 1 s after the end. | — |
| 5 | One audit entry in the same transaction; no password, hash, stamp, or token | PASS | Exact `Changes` key assertions; secret checks against password, both hashes, both stamps, both concurrency stamps; my mutation adding the password to `Changes` was caught by 7 tests; rollback probe. | — |
| 6 | Slice 04 password rules; never logged, audited, or cached | PASS | Format assertions against the generator's character sets; log test over every level including after sign-in (my log mutation caught); audit check; frontend cache check (my mutation caching the whole response caught). | — |
| 7 | `ACCOUNT_INACTIVE` with the reactivation message; own account `403 OWN_ACCOUNT_ACTION_FORBIDDEN`; unknown id `404 USER_NOT_FOUND` | PASS | Rejection tests assert code and exact Serbian message; my mutations removing the inactive and own-account checks were caught. Check order matches DESIGN ("request format, acting administrator, target exists, own account, state"). | — |
| 8 | Any rejection writes nothing, adds no audit entry, ends no session | PASS | `AssertNothingWrittenAsync` (full snapshot, roles, hash, stamp, concurrency stamp, empty audit) in every rejection test; session survival in the own-account, anti-forgery, deactivated-actor, and busy tests. The `404` test only checks the audit table, which is sufficient because there is no target. | — |
| 9 | Two consecutive resets each give a new password and their own audit entry | PASS | `Two_consecutive_resets_…`: different passwords, rotated stamp each time, only the second password works, two entries. Frontend repeat test. | — |
| 10 | Action blocked with an explanation on the own row and on a deactivated account; one-time dialog opens on success | PASS | `UsersPage.tsx` `resetExplanation` with `RuleBlockedButton`; `UsersPage.test.tsx` and `ResetUserPasswordDialog.test.tsx` (my mutations allowing the deactivated row and blanking the one-time password were caught). Real browser: user-reported PASS. | Real-browser behavior not independently run by the reviewer. |

### Tests and verification

- **What the tests prove:** the full HTTP contract (status, exact body keys, `no-store`, error codes and messages); every stored field after success and the full account snapshot after every rejection; session revocation for two real cookie sessions; sign-in behavior with old and new passwords; the exact lockout boundary with an injected clock; absence of the password from logs at every level, from the audit entry, and from the query cache; the busy-retry `503` with nothing committed; the frontend confirmation, the one-time dialog, the blocked states, the unknown-outcome hint, and that the dialog cannot close while waiting.
- **What they do not prove:** rollback after the Identity saves when the audit write fails (covered only by my temporary probe; see the optional improvement); that a busy retry that later succeeds stores the same password the response returns (confirmed by code inspection only: the password is generated once, outside the retried attempt); real browser rendering and timing (covered by the user's manual run).
- **Independently reproduced** (isolated copy of the working tree in the session scratchpad, with a junction to the real `node_modules`):
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
  - `dotnet test TransportManager.sln`: 632/632 passed.
  - `npm run generate:api`: the regenerated `api-schema.d.ts` is byte-identical to the working-tree file.
  - `npm run build`: passed. `npm run lint`: passed. `npm test`: 380/380 passed.
  - Backend mutations (targeted reset tests plus the probe, 22 tests; unmutated run 22/22): transaction start removed (11 failed, including the probe), `AccessFailedCount` not cleared (2), `MustChangePassword` not set (2), password in the info log (2), password in audit `Changes` (7), own-account check removed (1), acting-administrator re-check skipped (1), inactive check removed (1). Every run executed tests; the file was restored and its SHA-256 hash verified.
  - Frontend mutations (dialog and page tests, 60 tests; no-op control 60/60): whole response cached (1 failed), row not replaced (1), closable while waiting (1), deactivated row allowed (1), temporary-password hint off (5), one-time dialog without the password (3). Each file was restored and its hash verified.
- **Implementer-reported, not independently confirmed:** the implementer's own mutation runs; the manual browser run (reported by the user).
- **Required checks not run:** none. Repeated full-suite runs were not needed: the slice changes no test infrastructure, fixtures, concurrency, or timing code.
- **Artifacts:** all checks ran in the isolated copy; its `bin/`, `obj/`, `openapi/`, `wwwroot/`, and temporary test databases were created there only. The copy (and its junction, removed first so the real `node_modules` stayed intact) was deleted. Nothing was written to the repository except this record. The mutation scripts and the backend mutation log remain in the session scratchpad, outside the repository.

### Scope assessment

The change stayed inside the slice: the endpoint, the service workflow, the audit operation constant, the API client function, the confirmation dialog, and the row action.

- Necessary supporting work: extracting `IssueTemporaryPasswordAsync` from reactivation. The only reordering is that reactivation now sets `IsActive = true` before the password operations instead of after; all writes stay in the same transaction, so the committed state is the same, and all reactivation tests pass in the full suite.
- The `docs/DESIGN.md` line records the user-confirmed audit shape for a reset.
- No adjacent slice (unlock, login-page text) was implemented.

### Completion-report assessment

- **Accurate:** the changed-file list (matches the diff and untracked files exactly), the test counts (16 methods / 18 cases; 11 frontend tests / 17 cases; 632 and 380 totals), the decisions, the check order, the artifacts, and the Git state.
- **Overstated:** criterion 1 cites "the busy test shows nothing is committed on failure" as evidence for one transaction. The busy test fails when the transaction starts, so it does not show atomicity after partial work. The behavior is correct (my probe), but the report did not disclose that this path is untested.
- **Unsupported but correct:** "a busy retry stores the same password that the response returns" has no test; code inspection confirms it.
- **Minor:** the report names the base branch `master`; the repository has only `master` locally, so this is consistent.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 09, Review 1

Paths that belong to the slice:

```
Tests/TransportManager.Api.Tests/Controllers/UserPasswordResetTests.cs
Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
docs/DESIGN.md
docs/features/user-management/slices/09-reset-user-password.implementation.md
docs/features/user-management/slices/09-reset-user-password.review.md
```

Must not be included (all ignored by Git): `.claude/settings.local.json`, `.vs/`, `TransportManager-be/.claude/`, `TransportManager.Api.csproj.user`, `openapi/` and `wwwroot/` (build output), `transport-manager.db` (local database), `docs/conversations/`, and `bin/`, `obj/`, `node_modules/`.

Unexpected items: none.

Suggested commit message:

```
feat(user-management): reset a user's password with a new temporary password

Add POST /api/users/{id}/password-reset. In one transaction under the
SQLite busy retry policy it replaces the password with a generated
temporary password, requires a change at the next sign-in, clears the
lockout and failed-access count, rotates the security stamp so every
session of the user ends, and adds a facts-only UserPasswordReset audit
entry. Deactivated, own, and unknown accounts are rejected.

Frontend: a Resetuj lozinku row action, blocked with an explanation on
the own row and on deactivated accounts, a confirmation dialog, and the
one-time temporary password dialog on success.
```
