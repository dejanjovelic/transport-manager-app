# Slice 09a — Prove that a failed audit write undoes a reset or reactivation: implementation record

## Pass 1 - 2026-11-18 - initial

### Implemented

Slice 09a, "Prove that a failed audit write undoes a reset or reactivation" (`docs/features/user-management/slices/09a-test-audit-failure-rollback.md`).

Permanent endpoint tests now make the audit insert fail after the password replacement has been written inside the transaction, for both `POST /api/users/{id}/password-reset` and `POST /api/users/{id}/reactivate`, and prove that nothing is kept. No production code was changed. The existing code already rolls back correctly; no test showed a partial change.

How the failure is injected: `AuditWriteFailure.InstallAfterPasswordReplacementAsync` adds an SQLite trigger to the test's own database. The trigger aborts the `AuditEntries` insert for the target user, but only when that user's row already shows the completed replacement inside the transaction: a different password hash, `MustChangePassword = 1`, `LockoutEnd IS NULL` and `AccessFailedCount = 0`. So the failure always comes after the Identity saves. If a later change wrote the audit entry before the replacement, the trigger would not fire, the request would succeed, and the test would fail. Each test asserts that the logged exception carries the trigger's message, which proves that the failure really fired.

Why the existing injection approaches were not reused:

- **Slice 07 recovery tests:**
  - `FailingUserValidator` fails an Identity update. That happens before the audit entry exists, so it does not exercise an audit-write failure.
  - `FailingCommitUnitOfWork` fails at commit, not at the audit save. It also replaces `IUnitOfWork` in dependency injection, which is possible only in the service-level `TestEnvironment`.
- **Create and profile-edit tests (`FailingAuditInsertInterceptor`):** also service-level only. The criteria need HTTP checks ("the old password still signs in", "an existing session still works"), and `AuthenticationWebApplicationFactory` has no hook for adding services or interceptors. Adding one would change shared test infrastructure.

A trigger needs no such change. `MigrationTestDatabase` already uses `RAISE(ABORT)` this way.

Isolation (checked at the user's request): every test creates its own `AuthenticationWebApplicationFactory` (`await using var factory = await CreateFactoryAsync()`). Each factory gets a database file with a unique random name (`transport-manager-auth-tests-{Guid}.db`), deleted when the factory is disposed. Neither test class uses a class or collection fixture, so the trigger cannot affect another test and does not need to be dropped.

### Decisions

None material. Changes the user asked for when approving the preview:

1. Verify that the trigger cannot leak into other tests: verified, see Isolation above.
2. Make every field the reset writes start with a different value in both reset variants: the user starts with `MustChangePassword = false` and `AccessFailedCount = 3`, and also a running lockout in the lockout variant.
3. Report the failing assertions for each mutation, including whether the existing-session check fails: see Verification.
4. Explain why the Slice 07 approach does not fit: see Implemented.

### Changed files

- `Tests/TransportManager.Api.Tests/Infrastructure/AuditWriteFailure.cs` (new): installs the trigger over an unpooled connection, and `WasLogged` checks the logged exception chain for the injected message.
- `Tests/TransportManager.Api.Tests/Controllers/UserPasswordResetTests.cs`: adds the theory `Failed_audit_write_after_the_password_replacement_rolls_the_whole_reset_back(lockoutRunning)`.
- `Tests/TransportManager.Api.Tests/Controllers/UserReactivationTests.cs`: adds `Failed_audit_write_after_the_password_replacement_rolls_the_whole_reactivation_back`.
- `docs/features/user-management/slices/09a-test-audit-failure-rollback.md`: the slice document (untracked before this pass, unchanged).
- Implementation record: `docs/features/user-management/slices/09a-test-audit-failure-rollback.implementation.md` (this file).

### Tests added or changed

- **Reset (theory, `lockoutRunning` false and true):**
  - Setup: the user signs in first, then gets `AccessFailedCount = 3` (and `LockoutEnd` one hour ahead when the lockout variant runs). `MustChangePassword` is `false`.
  - The request returns `500 UNEXPECTED_ERROR`, with no `temporaryPassword` in the body and no success log line, and the injected failure was logged.
  - The full account snapshot is unchanged: password hash, security stamp, `MustChangePassword`, `LockoutEnd`, `AccessFailedCount`, `IsActive`, roles and profile. `ConcurrencyStamp` is unchanged, and the audit table is empty.
  - With the lockout, `LockoutEnd` is still in the future.
  - The hash check accepts the old password, and the session opened before the request still gets `200` from `/api/auth/session`.
  - Without the lockout, an HTTP sign-in with the old password returns `200`. This runs last, because a successful sign-in clears the failed attempts checked above.
- **Reactivation:**
  - Setup: an inactive user with a running lockout, `AccessFailedCount = 3` and `MustChangePassword = false`.
  - The same response, log, snapshot, version and audit checks, plus `IsActive` still `false`, the lockout still running, and the old password still accepted by the hash check.

### Verification performed

All on the final working tree, after the last code change.

- Focused new tests on unchanged production code: PASS (3/3).
- Mutation evidence: PASS, 4 of 4 caught.
  - Before each mutation, `UserManagementService.cs` was backed up to the session scratchpad. After each run it was restored and checked against its SHA-256 hash. `git diff -- TransportManager-be` is empty.
  - Each run executed the 3 new tests plus a temporary probe test with the same setup, which recorded every check instead of stopping at the first failed one. The probe file was deleted before the final checks.
  - The assertion failures below come from the real tests. The real tests stop at their first failure, so the per-check list comes from the probe.

| Mutation | Real test failed | First failing assertion in the real test | Checks that fail (probe) | Checks that still hold |
|---|---|---|---|---|
| Reset: `BeginTransactionAsync` removed | both reset variants | account snapshot equality: `MustChangePassword False→True`, `LockoutEnd` cleared (lockout variant), `AccessFailedCount 3→0`, new `PasswordHash`, new `SecurityStamp` | snapshot, password hash, security stamp, `MustChangePassword`, `AccessFailedCount`, `LockoutEnd` (lockout variant), `ConcurrencyStamp`, old password hash check, **existing session (fails: the session request no longer returns 200)**, old-password HTTP sign-in (no-lockout variant) | status 500, no temporary password, failure fired, audit table empty |
| Reset: commit instead of discard on failure | both reset variants | same snapshot inequality | same list, **including the existing session** | same |
| Reactivation: `BeginTransactionAsync` removed | reactivation test | snapshot equality: `IsActive False→True`, `MustChangePassword False→True`, `LockoutEnd` cleared, `AccessFailedCount 3→0`, new hash and stamp | snapshot, `IsActive`, password hash, security stamp, `MustChangePassword`, `LockoutEnd`, `AccessFailedCount`, `ConcurrencyStamp`, old password hash check | status 500, no temporary password, failure fired, audit table empty |
| Reactivation: commit instead of discard on failure | reactivation test | same snapshot inequality | same list | same |

- In each mutation run, the tests for the other workflow still passed, as expected.
- Under mutation, the response is still `500` and the audit table is still empty, because the audit insert itself failed. The rollback is therefore proven by the account fields, the password, and (for reset) the session checks.
- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `dotnet test TransportManager.sln`: PASS, 635/635 (632 before, plus 3 new).
- `npm run generate:api` and the frontend build: NOT APPLICABLE. No controller, DTO or frontend change; the generated file is unchanged.
- Artifacts: temporary test databases are deleted on factory dispose, and none remained in the temp folder. The build refreshed the ignored `bin/`, `obj/` and `openapi/` outputs. The mutation scripts, the backup copy and the run logs remain in the session scratchpad, outside the repository.

### Acceptance criteria status

1. Reset: the request does not succeed and returns no temporary password. PASS: `500 UNEXPECTED_ERROR`, no `temporaryPassword`.
2. Reset: password hash, security stamp, `MustChangePassword`, `LockoutEnd` and `AccessFailedCount` unchanged, and a running lockout still running. PASS: snapshot equality in both variants, plus the `LockoutEnd` future check.
3. Reset: the old password still signs in, and an existing session still works. PASS: HTTP sign-in returns `200` without a lockout (with a running lockout, a sign-in is refused by the lockout itself, so the hash check is used instead); the session returns `200` in both variants.
4. Reset: no new audit row. PASS: the audit table is empty.
5. Reactivation: the request does not succeed and returns no temporary password. PASS.
6. Reactivation: `IsActive` still `false`, and hash, stamp, `MustChangePassword`, `LockoutEnd` and `AccessFailedCount` unchanged. PASS: snapshot equality plus explicit `IsActive` and lockout checks.
7. Reactivation: no new audit row. PASS.
8. Removing the transaction, or committing instead of rolling back, makes both tests fail. PASS: 4 of 4 mutations caught (table above).
9. No production code, API contract or generated-type change, and existing tests are not weakened. PASS: the diff touches only the test files and docs, and no existing test was modified.

### Scope check

The change stays inside the slice. Audit-failure tests for create, edit, role change, deactivate and unlock, the Slice 09 implementation record, and the frontend were left untouched.

### Remaining issues

None.

### Git state

- Working branch: `claude/user-management-audit-failure-rollback`, based on `master` at `a7210d9`. HEAD is `a7210d9`.
- The working tree contains only the slice changes listed above.
- No commit, push or merge was done.

### Handoff

Ready for review-slice.
