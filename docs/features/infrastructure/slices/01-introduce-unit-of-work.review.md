# Review record — Infrastructure Slice 01: Introduce Unit of Work for accepted persistence code

## Review 1 - 2026-10-07 - ACCEPT

- Base commit: `036104d883b53923cd51f895a5adb0e559778a18`
- HEAD reviewed: `036104d883b53923cd51f895a5adb0e559778a18`. The slice changes are uncommitted in the working tree on `codex/infra-unit-of-work`.
- Implementation-record pass reviewed: Pass 2 (Pass 1's production changes, carried forward unchanged)

### Verdict

**ACCEPT.**

`AppDbContext` is gone from `Services/`. `IUnitOfWork` and `UnitOfWork` match `AGENTS.md` §13 and the slice. The bootstrap transaction, rollback, discard and retry behavior are preserved. I independently reproduced the build, the full test suite, format verification and the EF pending-model check. No blocking defect, authoritative violation or material verification gap remains. The observations below are optional and do not block acceptance.

### Findings

#### Required findings

None.

#### Optional improvements

1. **Optional improvement — Rejection-path rollback now honors cancellation**
   - Consequence: The slice requires "no observable change in behavior". At base, a rejected attempt (administrator exists, Identity failure) returned its result and the transaction was rolled back by `await using` disposal, which ignores the cancellation token. Now `AdministratorBootstrapService.cs:65` calls `unitOfWork.RollbackAsync(cancellationToken)`. If cancellation is requested between the rejection decision and the rollback, the caller gets `OperationCanceledException` instead of the rejection result. The `catch` path still disposes the transaction, so no partial state is persisted.
   - Evidence: `AdministratorBootstrapService.cs:60-75`. Compare with the base `BootstrapOnceAsync` (`await using var transaction`, no explicit rollback).
   - Impact: limited to a narrow cancellation race in the local command. Data integrity is unaffected.
   - Smallest boundary: if strict equivalence is wanted, make the rejection rollback ignore the caller's token. Otherwise, accept it as is.

2. **Optional improvement — Existence check now tracks entities and no longer passes the token to the query**
   - Consequence: The base check was one non-tracking projection (`AnyAsync(cancellationToken)`). `UserManager.GetUsersInRoleAsync` (`AdministratorBootstrapService.cs:141-147`) looks up the role and then the member users, and it materializes and tracks them. It accepts no cancellation token, which `ThrowIfCancellationRequested()` only partly offsets. The Pass 1 record discloses the two-query shape but not the tracking or the token change. A probe confirmed that `CanBootstrapAsync` followed by `BootstrapAsync` in the same scope still succeeds when the role exists without an administrator (see Tests and verification). I found no observable consequence.
   - Smallest boundary: none required. The slice explicitly requires the Identity managers for this check.

3. **Optional improvement — No permanent test proves rollback of a partial write on rejection**
   - Consequence: In the password-rejection path, `RoleManager.CreateAsync` has already saved the role inside the transaction when the user creation is rejected. `Bootstrap_rejects_passwords_that_violate_policy` asserts only that `Users` is empty. The rollback of the role is therefore not proven by the permanent suite. (This gap already existed before the slice. The contention tests fail at `BEGIN IMMEDIATE`, before any write.) I verified this with a disposable probe test, so the behavior is confirmed for this review.
   - Smallest boundary: also assert empty `Roles` in the password-rejection test.

4. **Optional improvement — `ServiceDependencyTests` checks constructors only**
   - `No_service_constructor_depends_on_AppDbContext` would not catch `AppDbContext` resolved through `IServiceProvider` or used in a method signature. A source search complements it and found no matches. No action is required for this slice.

### Acceptance criteria

1. **No class under `Services/` references `AppDbContext` — PASS**
   - Implementation: A search of the backend source, excluding migrations, finds `AppDbContext` only in `Infrastructure/AppDbContext.cs`, `Infrastructure/Repositories/UnitOfWork.cs` and `Startup/ServiceCollectionExtensions.cs`.
   - Tests: `ServiceDependencyTests` passed in the independent run. `AdministratorBootstrapService.cs` still imports `TransportManager.Api.Infrastructure`, but only for `SqliteBusyRetryPolicy`, which is not a reference to `AppDbContext`.

2. **`IUnitOfWork` and `UnitOfWork` are at the required paths, and `UnitOfWork` is the only non-repository user of `AppDbContext` apart from startup migration and DI — PASS**
   - Implementation: Both files are at the paths `AGENTS.md` §13 requires. The only other user is `ServiceCollectionExtensions.cs` (`AddDbContext` at line 22, the Identity store at line 40, and `MigrateDatabaseAsync` at lines 111-118).

3. **`IUnitOfWork` exposes only save, begin, commit, rollback and one discard member, and holds no repositories or business logic — PASS**
   - Implementation: The interface has five members: `SaveAsync`, `BeginTransactionAsync`, `CommitAsync`, `RollbackAsync` and `DiscardFailedAttempt`. The implementation holds only the context and the current transaction.
   - Design note: `BeginTransactionAsync` takes no isolation parameter and uses `IsolationLevel.Serializable` internally, as the slice requires. The guards against double begin and against commit without a transaction are technical invariants, not business logic.

4. **No custom repository wraps Identity data, and no generic `Repository<T>` is introduced — PASS**
   - Implementation: `Infrastructure/Repositories/` contains only `UnitOfWork.cs`. The existence check uses `UserManager`.

5. **Bootstrap runs the existence check and the Identity writes in one transaction that commits only on success and rolls back on every rejection or failure — PASS**
   - Implementation: `BootstrapOnceAsync` begins the transaction, runs `CreateAdministratorAsync` (existence check, role, user, role assignment), rolls back explicitly on every non-success result, commits only on success, and discards the transaction on any exception.
   - Tests: The existing rejection and success tests, the new `Rejected_later_bootstrap_leaves_no_transaction_open` and the `UnitOfWorkTests` commit and rollback tests all pass. A review probe confirmed that a password rejection leaves no role and no user in a separate connection, leaves no open transaction, and that a following valid attempt in the same scope succeeds.
   - Limitation: the partial-write rollback is proven only by the disposable probe (see optional improvement 3).

6. **After a SQLite busy failure, the open transaction is disposed and tracked state is cleared before the next attempt — PASS**
   - Implementation: The service's `catch` calls `DiscardFailedAttempt`, and the retry policy's reset hook calls it again. The member is idempotent: it disposes and nulls the transaction, then calls `ChangeTracker.Clear()`.
   - Tests: `UnitOfWorkTests.DiscardFailedAttempt_ends_open_transaction_and_clears_tracked_entities` exercises the member directly against real SQLite.
   - Limitation: In the contention tests, busy occurs at `BEGIN IMMEDIATE`, so no transaction is open yet. A busy failure in the middle of an open transaction is covered only by the member test and by code inspection. With `Serializable` (immediate) transactions, that path is practically unreachable for writer contention.

7. **The SQLite contention tests show unchanged behavior — PASS**
   - Tests: All 5 `SqliteContentionTests` pass unchanged: whole-transaction retry with success after lock release, exactly 2 retries followed by 1 exhaustion log with no partial Identity state, retry of the whole availability read, and no retry for migration contention.

8. **All existing backend tests pass, and existing tests are changed only where they construct replaced internals — PASS**
   - Tests: At base `036104d`, 34 tests passed. In the slice working tree, 41 tests passed: the 34 existing ones plus 7 new ones.
   - Diff: `git diff 036104d -- Tests` contains no removed lines. The only tracked test change is the added test in `AdministratorBootstrapServiceTests.cs`.

9. **No observable change in behavior, command-line workflow, log output, API contract or schema, and no new migration — PASS**
   - Diff: There are no changes under `Controllers/`, `Services/Dtos/`, `LocalCommands/` or `Infrastructure/Migrations/`. The log message templates, operation names and result values in the service are unchanged.
   - Verification: The EF pending-model check reports no changes. The log and command tests pass.
   - Limitation: the cancellation edge case in optional improvement 1 is the one minor runtime difference I found.

### Tests and verification

**What the tests prove**

- `UnitOfWorkTests` prove commit, rollback, discard and the begin/commit guards against a real migrated SQLite file. The commit test checks persistence through a separate context.
- The existing bootstrap, contention, command and controller tests prove that the success, rejection, logging and retry behavior is preserved end to end through DI.

**What the tests do not prove**

- Rollback of a partial write on a rejected attempt. The review probe proved it, but the permanent suite does not.
- Discard of a transaction that is open when a busy failure occurs mid-attempt, through the service.
- Cancellation behavior.

**Checks I reproduced independently**

Run in a disposable copy of the working tree (tracked and untracked non-ignored files, frontend excluded) at `<scratchpad>/review-copy`, with .NET SDK 10.0.401:

- `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
- `dotnet test TransportManager.sln --no-build`: 41 passed, 0 failed, 0 skipped.
- Focused run of `UnitOfWorkTests`, `ServiceDependencyTests`, `AdministratorBootstrapServiceTests`, `SqliteContentionTests` and 2 temporary review probe tests: 23 of 23 passed. The probe file was deleted afterwards.
- `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
- `dotnet tool run dotnet-ef migrations has-pending-model-changes`: "No changes have been made to the model since the last migration."
- Baseline: `git archive 036104d` extracted to `<scratchpad>/base-copy`, then `dotnet test`: 34 passed.
- Source search for `AppDbContext`, and `git diff 036104d` over tests, migrations, controllers, DTOs and local commands.

**Implementer-reported checks**

All Pass 2 checks were reproduced, so none remains unconfirmed.

**Required checks not run**

None.

**Artifacts**

- The isolated copies (including their `bin/` and `obj/` directories and the restored tool cache entries) were deleted after the review.
- Test SQLite databases are created in `%TEMP%` and deleted by `TestEnvironment`. The 15 `transport-manager-tests-*` files currently in `%TEMP%` have timestamps from before this review and were not created by it. I did not touch them.
- No build, test or tool command ran in the repository working tree. The repository's only change from this review is this record.

### Scope assessment

The slice stays within scope.

- Necessary supporting work: the new tests, and extracting `CreateAdministratorAsync` so that rollback happens in one place.
- The implementer disclosed two deviations: the change tracker is also cleared on a non-busy exception, and the existence check goes through `UserManager`. Both are required by the slice or unobservable.
- No real scope expansion: there are no repositories for business entities, no change to `SqliteBusyRetryPolicy` or to startup migration, and no `AGENTS.md` edit.

### Completion-report assessment

Accurate:

- the slice identification;
- the changed-file set: 3 modified files and 4 new source and test files, plus the record, which matches `git status`;
- the test descriptions;
- the 41/41 result and every verification claim, all of which I reproduced;
- the statement that no existing assertion changed;
- the Git state.

Incomplete:

- The record does not mention that the existence check now tracks the Identity entities it loads and no longer passes the cancellation token to the query (optional improvement 2).
- The record does not mention the cancellation difference on the rejection-path rollback (optional improvement 1).
- The criterion 5 evidence lists tests that do not prove rollback of the partial role write on a password rejection (optional improvement 3).

None of these is a contradicted claim.

### Handoff

Ready to accept and proceed.

**Commit proposal**

Include:

- `TransportManager-be/TransportManager.Api/Services/IServices/IUnitOfWork.cs`
- `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/UnitOfWork.cs`
- `TransportManager-be/TransportManager.Api/Services/AdministratorBootstrapService.cs`
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/UnitOfWorkTests.cs`
- `Tests/TransportManager.Api.Tests/Services/ServiceDependencyTests.cs`
- `Tests/TransportManager.Api.Tests/Services/AdministratorBootstrapServiceTests.cs`
- `docs/features/infrastructure/slices/01-introduce-unit-of-work.implementation.md`
- `docs/features/infrastructure/slices/01-introduce-unit-of-work.review.md`

Exclude these ignored build, IDE and runtime artifacts: `.vs/`, `**/bin/`, `**/obj/`, `TransportManager-be/TransportManager.Api/openapi/`, `TransportManager-be/TransportManager.Api/wwwroot/`, `TransportManager-fe/node_modules/` and `docs/conversations/`.

Suggested commit message:

```
refactor(infra): introduce unit of work for bootstrap persistence

Move AdministratorBootstrapService off AppDbContext onto IUnitOfWork
(save, begin, commit, rollback, discard failed attempt), check for an
existing administrator through UserManager, and preserve the serializable
bootstrap transaction and SQLite busy retry behavior.
```
