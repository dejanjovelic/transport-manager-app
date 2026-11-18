# Slice 09a — Prove that a failed audit write undoes a reset or reactivation: review record

## Review 1 - 2026-11-18 - ACCEPT

- Base commit: `a7210d99200dbb3e1837d79200ad2b99edc6bb91` (`master`). HEAD reviewed: `a7210d99200dbb3e1837d79200ad2b99edc6bb91` plus the uncommitted working-tree changes listed below.
- Implementation-record pass reviewed: Pass 1 - 2026-11-18 - initial.

### Verdict

**ACCEPT.** The new tests make the audit insert fail only after the password replacement has been written inside the transaction, and they prove that the account, the old password, the existing session and the audit table all stay unchanged. My own mutations confirm it: removing the transaction or committing on failure makes the tests fail for both workflows, and so does writing the audit entry before the replacement. No production code, contract or generated file changed, and no existing test was modified.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None.

### Acceptance criteria

Password reset (`POST /api/users/{id}/password-reset`), audit write fails:

1. **The request does not succeed and returns no temporary password: PASS.** The test asserts `500 UNEXPECTED_ERROR`, no `temporaryPassword` in the body, and no success log line. It also asserts that the logged exception carries the trigger's message, so the injected failure (not some other error) caused the `500`.
2. **Password hash, security stamp, `MustChangePassword`, `LockoutEnd` and `AccessFailedCount` unchanged; a running lockout still running: PASS.** `AssertNothingWrittenAsync` compares a full account snapshot (all five fields plus `IsActive`, profile, roles, `LockoutEnabled`) and the `ConcurrencyStamp`. Each field starts with a value the reset would change (`MustChangePassword = false`, `AccessFailedCount = 3`, and a lockout one hour ahead in the lockout variant), so a kept write cannot go unnoticed. The lockout variant also checks that `LockoutEnd` is still in the future.
3. **The old password still signs in, and an existing session still works: PASS.** The session opened before the request still gets `200` from `/api/auth/session` in both variants. Without a lockout, an HTTP sign-in with the old password returns `200`. With a running lockout, a sign-in is refused by the lockout itself (which this criterion also requires to remain), so the test checks the password hash directly instead. That is a reasonable reading of the criterion. A probe showed that the session check catches a missing transaction on its own: with every other rollback assertion disabled, the session returned `401`.
4. **No new audit row: PASS.** The audit table is asserted empty; it is empty before the request because neither seeding nor sign-in writes audit entries.

Reactivation (`POST /api/users/{id}/reactivate`), audit write fails:

5. **The request does not succeed and returns no temporary password: PASS.** Same response, failure-fired and log checks as the reset test.
6. **`IsActive` still `false`; hash, stamp, `MustChangePassword`, `LockoutEnd` and `AccessFailedCount` unchanged: PASS.** The same snapshot and version comparison, starting from an inactive user with a running lockout, `AccessFailedCount = 3` and `MustChangePassword = false`, plus explicit checks of `IsActive`, the running lockout and the old password hash.
7. **No new audit row: PASS.** Same check.

General:

8. **Removing the transaction, or committing instead of rolling back, makes both tests fail: PASS.** Independently reproduced (table below).
9. **No production code, API contract or generated-type change; existing tests not weakened: PASS.** `git diff a7210d9` shows 85 added lines and no deleted lines, all in the two test files; the only other files are the new test helper and the slice documents. Nothing under `TransportManager-be/` or `TransportManager-fe/` changed.

### Tests and verification

**How the failure is injected.** `AuditWriteFailure.InstallAfterPasswordReplacementAsync` adds an SQLite trigger (a database rule that runs on every insert) to the test's own database. It aborts the audit insert for the target user only when that user's row already shows the finished replacement: a different password hash, `MustChangePassword = 1`, no lockout and no failed attempts. Because the trigger reads the row through the same connection and transaction, it sees the uncommitted Identity saves. The abort is a constraint error, not a busy error, so the retry policy does not repeat the attempt. Each test owns a fresh factory with a uniquely named database file, so the trigger cannot affect other tests.

**What the tests prove.** For both workflows, a failure after the password replacement leaves every account field, the version, the roles and the audit table unchanged, and the old password still works. For reset, an existing session also still works.

**What they do not prove.** Only an audit failure at the final save is covered. Failures at other points (for example during the commit) and the other user-management actions are outside this slice.

**Independently reproduced** (isolated Git worktree in the session scratchpad, HEAD `a7210d9` plus copies of the three changed test files):

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS (exit code 0).
- `dotnet test TransportManager.sln`: PASS, 635/635.
- Mutations of `UserManagementService.cs`, each run against the 3 new tests (3 tests executed in every run):

| Mutation | Result |
|---|---|
| Reset: transaction not started | both reset variants fail; the reactivation test passes |
| Reset: commit instead of discard on failure | both reset variants fail; the reactivation test passes |
| Reactivation: transaction not started | the reactivation test fails; both reset variants pass |
| Reactivation: commit instead of discard on failure | the reactivation test fails; both reset variants pass |
| Reset: audit entry saved before the password replacement (extra, checks that the failure really fires late) | both reset variants fail |

- Probe: the reset test with the snapshot, lockout and password-hash assertions disabled, under the reset no-transaction mutation, fails at the session check (`Expected: OK, Actual: Unauthorized`) in both variants.
- Stability: both affected test classes (46 tests) run 10 times: 10/10 passed, no failure.
- After every mutation and probe, the production file was restored and its SHA-256 matched the original (`cd3962ed…6ea0`); the test file was restored and compared byte for byte with the working-tree copy.

**Implementer-reported, not independently confirmed:** the per-check list of the implementer's temporary probe (which assertions fail and which hold under each mutation). My results agree with it on every point I checked.

**Required checks not run:** none. No manual check is required; the slice is test-only.

**Artifacts.** The worktree build created `bin/`, `obj/` and `openapi/` output inside the worktree only. The test databases were deleted by the factories (none left in the temp folder). The worktree and the backup copies were removed afterwards, and `git worktree list` shows only the main checkout. The main working tree was not built, tested or modified; the only file written there is this review record.

### Scope assessment

The change stays within the slice. The new helper `AuditWriteFailure.cs` is necessary supporting work: the existing failure-injection helpers either fail before the audit entry exists or work only at service level, and the criteria need HTTP checks. The implementation record explains this. No audit-failure tests were added for other actions, the Slice 09 implementation record is untouched, and the frontend is unchanged.

### Completion-report assessment

- Accurate: the changed-file list, the description of each test, the injection approach and its reasons, the isolation argument, the 635/635 result, and the four mutations and their outcomes.
- Accurate: Git state (branch based on `master` at `a7210d9`, HEAD `a7210d9`, nothing committed; the working tree holds only the slice changes).
- No unsupported, overstated or contradicted claims found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 09a, Review 1

Include:

```
Tests/TransportManager.Api.Tests/Controllers/UserPasswordResetTests.cs
Tests/TransportManager.Api.Tests/Controllers/UserReactivationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/AuditWriteFailure.cs
docs/features/user-management/slices/09a-test-audit-failure-rollback.md
docs/features/user-management/slices/09a-test-audit-failure-rollback.implementation.md
docs/features/user-management/slices/09a-test-audit-failure-rollback.review.md
```

Exclude: nothing else is present in the working tree. Ignored `bin/`, `obj/` and `openapi/` outputs are build artifacts and stay out of the commit.

Unexpected items: none.

Suggested commit message:

```
test(user-management): prove a failed audit write rolls back reset and reactivation

Add endpoint tests that make the audit insert fail after the password
replacement inside the transaction, and verify that the account, the old
password, the existing session and the audit table stay unchanged.
```
