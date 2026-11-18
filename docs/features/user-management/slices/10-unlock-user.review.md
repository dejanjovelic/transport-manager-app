# Slice 10 — Unlock a user: review record

## Review 1 - 2026-11-18 - ACCEPT

- Base commit: `a7210d9` (`feat(user-management): reset a user's password with a new temporary password`).
- HEAD reviewed: `a7210d9`, with the slice changes uncommitted in the working tree.
- Implementation-record pass reviewed: Pass 1 - 2026-11-18 - initial.
- User statement at review time: "all manual test have PASSED" (the 33-step real-browser script in the implementation record). This is user-reported and was not independently reproduced.

### Verdict

**ACCEPT.** The unlock endpoint, service workflow, audit entry, and row action match the slice and `docs/DESIGN.md`. Every acceptance criterion has adequate evidence: I reproduced the backend and frontend builds, all tests, formatting, and lint myself, and five of my own mutations were each caught by the tests. Real-browser behavior (tooltips on hover and keyboard focus, the dialog, a real lockout from real failed sign-ins, a real session surviving the unlock) is covered only by the user's manual run, which the user reports as passed.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None.

### Acceptance criteria

1. **Unlocking a locked active account returns `200`, sets `LockoutEnd = null` and `AccessFailedCount = 0`, adds one audit entry with previous and new values; nothing else changes — PASS.**
   - Implementation: `UserManagementService.UnlockOnceAsync` assigns the two fields, saves through `UserManager.UpdateAsync` (which keeps the password hash and security stamp), and adds one `UserUnlocked` audit entry whose `Changes` always holds `LockoutEnd { Old, New: null }` and holds `AccessFailedCount { Old, New: 0 }` only when the count was not 0, as `docs/DESIGN.md` records (user-confirmed 2026-11-18). `ConcurrencyStamp` changes, which `docs/DESIGN.md` says happens on every user update.
   - Tests: the success test compares a full account snapshot (only the two fields differ), checks the response, the audit fields, the absence of secrets, and the log line; two tests check both audit shapes.
   - Independent evidence: the mutations "security stamp rotated" and "failed-access count not reset" were each caught.

2. **The user can sign in immediately with the existing password, and existing sessions stay valid — PASS.**
   - Implementation: the security stamp is unchanged; the stamp check runs on every request (`ValidationInterval = TimeSpan.Zero` in `Startup/ServiceCollectionExtensions.cs`), so the session test is meaningful.
   - Tests: the endpoint test opens a session, locks the account, confirms sign-in fails, unlocks, then signs in with the existing password and confirms both the new and the earlier session reach `/api/application/access`.
   - Independent evidence: the "security stamp rotated" mutation fails this test. Manual steps 24 and 28 cover it in a real browser (user-reported).

3. **Unlocking an account that is not locked returns `200`, writes nothing, adds no audit entry — PASS.**
   - Implementation: `!(user.LockoutEnd > now)` returns the unchanged user and commits the empty transaction.
   - Tests: the endpoint theory covers no lockout and an expired lockout with 2 failures (snapshot, version stamp, empty audit table, no log line); the service test with an injected clock covers the exact boundary (ended 1 s ago, ending exactly now, ending in 1 s).
   - Independent evidence: the boundary mutation (`>=`) was caught.

4. **Deactivated → `400 ACCOUNT_INACTIVE` with the unlock message; own account → `403 OWN_ACCOUNT_ACTION_FORBIDDEN`; unknown id → `404 USER_NOT_FOUND` — PASS.**
   - Implementation: checks run in the `docs/DESIGN.md` order (acting administrator, existence, own account, active state); the message is `Nalog je neaktivan i ne može se otključati.`
   - Tests: one endpoint test each, asserting code and message.

5. **Any rejection writes nothing and adds no audit entry — PASS.**
   - Tests: every rejection test (inactive, own, unknown, anti-forgery missing or invalid, three policy cases, deactivated, re-stamped, or demoted acting administrator, exhausted busy retries) checks the snapshot, the version stamp, and the empty audit table; the unknown-id test checks the audit table.

6. **The action is disabled with an explanation on the own row, a deactivated account, and an account that is not locked; after success `Zaključan` disappears and the action becomes disabled — PASS.**
   - Implementation: `UsersPage.tsx` uses the shared `RuleBlockedButton` with three explanations (own row checked first, then inactive, then not locked); `UnlockUserDialog` uses the shared `useUserWriteOutcome` failure handling and replaces the row from the response without a refetch.
   - Tests: page tests for each blocked state and the enabled state; dialog tests for success (row update, no refetch, cache, blocked afterwards), rejections, busy, unknown outcomes, and the in-flight close guard.
   - Independent evidence: the mutations "row not updated after success" and "not-locked rule removed" were each caught.
   - Limitation: jsdom only simulates tooltips and focus; the real-browser part rests on the user's reported manual pass.

### Tests and verification

- **What the tests prove:** persisted state (full account snapshots, version stamp, audit table), not only responses; that every rejection leaves state unchanged; the exact lockout-end boundary; that sessions survive because the stamp is unchanged; the authorization boundaries; that no secret enters the audit entry; and the frontend row update and blocked states.
- **What they do not prove:** real browser rendering of tooltips and keyboard focus, and a lockout produced by real failed sign-ins (the endpoint tests set `LockoutEnd` directly). Both are covered by the manual script, reported as passed by the user.
- **Clock:** the slice's verification asks for `MutableTimeProvider` for locked and expired lockouts. The web host uses the system clock for lockouts, so the endpoint tests use lockouts one hour in the future or past; the exact boundary is tested with `MutableTimeProvider` in the service test on a real SQLite database. This meets the intent.
- **Independently reproduced** (isolated Git worktree at `a7210d9` plus a copy of the slice changes, in the session scratchpad):
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet test TransportManager.sln`: 652 of 652 passed.
  - `dotnet format TransportManager.sln --verify-no-changes`: no changes.
  - `npm run build` (includes `check:api`, so the committed generated types match the backend): passed.
  - `npm run lint`: passed.
  - `npx vitest run`: 400 of 400 in 19 files.
  - Own mutations, each restored and confirmed identical afterwards: security stamp rotated (3 tests failed), failed-access count not reset (2), boundary `>=` (1), row not updated after success (2), not-locked rule removed (3). The 20 targeted backend tests ran in each backend mutation run.
- **Implementer-reported, not independently confirmed:** the implementer's own mutation runs, and `npm run generate:api` producing only the unlock endpoint (indirectly confirmed by the passing `check:api`).
- **User-reported, not independently confirmed:** the 33-step manual browser script.
- **Not run:** repeated full-suite runs; not required, because the slice changes no test infrastructure, timing, or concurrency code.
- **Artifacts:** the isolated copy created its own `bin/`, `obj/`, `openapi/`, `wwwroot/`, and temporary SQLite databases, and used a directory link to the existing `TransportManager-fe/node_modules`. The link and the whole worktree were removed and pruned; `node_modules` is intact. The real working tree was not modified by verification.

### Scope assessment

The change stays within the slice: the endpoint, the service workflow, the audit operation constant, the generated types, the API function, the row action, and the confirmation dialog. The two `docs/DESIGN.md` additions record the decisions the user made during implementation (audit shape; confirmation dialog). No scope creep.

### Completion-report assessment

- Accurate: changed-file list (matches `git status`), endpoint test count (17, plus 3 service cases = 20, matching my run), build and test totals, mutation results, artifacts, and the Git state.
- The report marked the real-browser part of criterion 6 as NOT VERIFIED pending the manual run; the user now reports that run as passed.
- No unsupported or contradicted claims found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 10, Review 1

Include:

```
Tests/TransportManager.Api.Tests/Controllers/UserUnlockTests.cs
Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
docs/DESIGN.md
docs/features/user-management/slices/10-unlock-user.implementation.md
docs/features/user-management/slices/10-unlock-user.review.md
```

Do not include: ignored build and runtime items (`bin/`, `obj/`, `openapi/`, `wwwroot/`, `transport-manager.db`, `node_modules/`, `.vs/`, `*.csproj.user`, `.claude/settings.local.json`, `TransportManager-be/.claude/`, `docs/conversations/`). Nothing unexpected appeared.

Suggested commit message:

```
feat(user-management): unlock a user's running sign-in lockout
```
