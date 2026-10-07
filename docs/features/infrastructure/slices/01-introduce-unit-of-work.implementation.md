# Implementation record — Infrastructure Slice 01: Introduce Unit of Work for accepted persistence code

## Pass 1 - 2026-10-07 - initial

### Implemented

Infrastructure Slice 01 — Introduce Unit of Work for accepted persistence code.

- Added `IUnitOfWork` (`SaveAsync`, `BeginTransactionAsync`, `CommitAsync`, `RollbackAsync`, and the single discard member `DiscardFailedAttempt`) and its EF Core implementation `UnitOfWork`. It is registered as scoped, the same lifetime as `AppDbContext`.
- `UnitOfWork.BeginTransactionAsync()` takes no isolation-level parameter. Internally it calls `dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, ...)`, the same call the bootstrap service used before.
- `CommitAsync` and `RollbackAsync` commit or roll back, then dispose the transaction. Disposing an already committed transaction runs no SQL, so no SQLite operation follows a successful commit.
- `DiscardFailedAttempt()` is synchronous. It disposes any open transaction (which rolls it back) and clears the change tracker. Being synchronous lets it be passed unchanged as the existing `Action` reset hook of `SqliteBusyRetryPolicy`, whose signature and behavior are untouched.
- `AdministratorBootstrapService` no longer references `AppDbContext`:
  - the availability read and the whole bootstrap transaction still run under the same retry operation names, with `unitOfWork.DiscardFailedAttempt` as the reset hook (it previously was `dbContext.ChangeTracker.Clear`);
  - each bootstrap attempt begins the transaction through the unit of work, explicitly rolls back on every rejection (administrator already exists, Identity role, user, or role-assignment failure), and commits only on success;
  - when an attempt throws, the service discards it (disposing the open transaction and clearing tracked state) before rethrowing to the retry policy, which discards again (idempotent) before the next attempt;
  - the administrator-existence check now uses `UserManager.GetUsersInRoleAsync(UserRoles.Administrator)` instead of a direct join on the Identity tables. It runs inside the same serializable transaction during bootstrap.
- Confirmed by inspection: `AuthenticationService` and `AuthenticationClaimsPrincipalFactory` use only the Identity managers and needed no change.

### Changed files

- `TransportManager-be/TransportManager.Api/Services/IServices/IUnitOfWork.cs` (new): the Unit of Work abstraction required by `AGENTS.md` §13.
- `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/UnitOfWork.cs` (new): the EF Core implementation. It is the only non-repository class using `AppDbContext`, apart from startup migration and DI registration.
- `TransportManager-be/TransportManager.Api/Services/AdministratorBootstrapService.cs` (modified): replaced the `AppDbContext` dependency with `IUnitOfWork`, moved the transaction and discard handling onto it, and switched the administrator-existence check to `UserManager`. The body that runs inside the transaction was extracted unchanged into the private `CreateAdministratorAsync` so that rollback happens in one place. Log messages, result values and operation names are unchanged.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs` (modified): registers `IUnitOfWork` → `UnitOfWork` as scoped.

Workflow record:

- `docs/features/infrastructure/slices/01-introduce-unit-of-work.implementation.md` (new): this record.

No generated files. No migrations. No design-record update.

### Tests added or changed

None.

- No test constructs `AdministratorBootstrapService` or its dependencies directly. All tests resolve it through DI (`TestEnvironment` calls `AddTransportManager`), so no test construction had to change, and no assertion was touched.
- No new test was added because the slice introduces no new behavior. Its contract is that existing behavior stays identical, which the existing `AdministratorBootstrapServiceTests`, `SqliteContentionTests`, `BootstrapAdminCommandTests` and authentication controller tests already cover.
- Test code still resolves `AppDbContext` for assertions. That is allowed: the rule applies to classes under `Services/`.

### Verification performed

Ran on the repository working tree through the linked computer's Linux shell. No build outputs, logs or databases were created.

- Search for `AppDbContext` in backend source, excluding migrations: PASS. Matches only in `Infrastructure/AppDbContext.cs`, `Infrastructure/Repositories/UnitOfWork.cs`, and `Startup/ServiceCollectionExtensions.cs` (registration and `MigrateDatabaseAsync`). There are no matches under `Services/`.
- `git diff --ignore-cr-at-eol` review: PASS. Only the two modified source files above changed. No controller, DTO, route, log-message text, command-line output, migration, or model snapshot changed.
- `git diff HEAD -- .../Infrastructure/Migrations Tests`: PASS (empty).
- `dotnet build`: NOT RUN. No .NET SDK is installed in the available shell, and neither that shell nor the cloud workspace can reach `dot.net`, `builds.dotnet.microsoft.com` or `api.nuget.org` (the proxy rejects the connection).
- `dotnet test` (full backend suite, including `SqliteContentionTests` and `AdministratorBootstrapServiceTests`): NOT RUN, for the same reason.
- `dotnet format --verify-no-changes`: NOT RUN, for the same reason.
- `dotnet ef migrations has-pending-model-changes`: NOT RUN, for the same reason. No entity, `AppDbContext` or model configuration was changed.

### Acceptance criteria status

1. No class under `Services/` references `AppDbContext`: PASS (source search).
2. `IUnitOfWork` is at `Services/IServices/IUnitOfWork.cs` and `UnitOfWork` at `Infrastructure/Repositories/UnitOfWork.cs`; `UnitOfWork` is the only non-repository class using `AppDbContext`, apart from startup migration and DI: PASS (file inspection and source search).
3. `IUnitOfWork` exposes only save, begin, commit, rollback and one discard member, and holds no repositories or business logic: PASS (file inspection).
4. No custom repository wraps Identity data and no generic `Repository<T>` exists: PASS (source inspection; the existence check uses `UserManager`).
5. Bootstrap still runs the existence check and the Identity writes in one transaction that commits only on success and rolls back on every rejection or failure: NOT VERIFIED. Implemented as described, but the existing tests that demonstrate it were not run.
6. After a SQLite busy failure, the open transaction is disposed and tracked state is cleared before the next attempt: NOT VERIFIED. Implemented through `DiscardFailedAttempt` in both the service's failure path and the retry policy's reset hook; `SqliteContentionTests` were not run.
7. The SQLite contention tests show unchanged behavior: NOT VERIFIED (not run).
8. All existing backend tests pass, and tests changed only where they construct internals this slice replaces: NOT VERIFIED. No test was changed, but the suite was not run.
9. No observable change in behavior, command-line workflow, log output, API contract or schema, and no new migration: PASS for the static part (diff review: no log text, output, contract, migration or snapshot changes); runtime equivalence is NOT VERIFIED until the tests run.

### Scope check

The change stayed inside the approved slice. Intentionally left out: repositories for business entities, any change to `SqliteBusyRetryPolicy`, any change to startup migration, Authentication Slices 03–07, and `AGENTS.md`.

Two deviations from a purely mechanical move, disclosed for review:

- On a non-busy exception during a bootstrap attempt, the change tracker is now also cleared (previously the transaction was only disposed). Nothing reads tracked state after such a failure, so this is not observable.
- The existence check now goes through `UserManager.GetUsersInRoleAsync`, as the slice requires. It issues a role lookup followed by a role-membership query instead of one joined query. Both run inside the same serializable transaction, and a missing role yields an empty result.

### Remaining issues

- Build, the full test suite, format verification and the pending-model-changes check have not been run because no .NET SDK or NuGet access is available in this environment. They must be run on a machine with the .NET 10 SDK before review.

### Git state

- Working branch: `codex/infra-unit-of-work`
- Base branch: `master`, base commit `036104d883b53923cd51f895a5adb0e559778a18` (036104d)
- HEAD: `036104d883b53923cd51f895a5adb0e559778a18` (no commit made on the slice branch)
- The working tree contains only the reported slice changes: 2 modified files, 2 new source files, and this record. No unrelated changes are present.
- In a shell without `core.autocrlf`, git reports whole-file diffs for the modified files because the working tree is CRLF and the committed blobs are LF. With CR at end of line ignored, the diff is +37/−21 across the 2 modified files.
- No commit, push, merge or rebase was performed.

### Handoff

Not ready for review-slice. Blockers:

- `dotnet build` of the solution has not been run.
- `dotnet test` of the full backend suite (including `SqliteContentionTests` and `AdministratorBootstrapServiceTests`) has not been run.

## Pass 2 - 2026-10-07 - initial (continuation)

Continuation of Pass 1 in another session. Pass 1's production changes were inspected and kept unchanged. This pass adds the tests that were in the approved implementation preview but missing from Pass 1, and runs the verification that Pass 1 could not run.

### Implemented

Infrastructure Slice 01 — Introduce Unit of Work for accepted persistence code. The behavior delivered is as described in Pass 1. No production code changed in this pass.

### Changed files

Changed in this pass:

- `Tests/TransportManager.Api.Tests/Infrastructure/UnitOfWorkTests.cs` (new): integration tests for `UnitOfWork` against a real migrated SQLite database.
- `Tests/TransportManager.Api.Tests/Services/AdministratorBootstrapServiceTests.cs` (modified): one test added; no existing test or assertion changed.
- `Tests/TransportManager.Api.Tests/Services/ServiceDependencyTests.cs` (new): a reflection test of the rule that services do not depend on `AppDbContext`.

Unchanged since Pass 1 and still part of the slice:

- `TransportManager-be/TransportManager.Api/Services/IServices/IUnitOfWork.cs` (new)
- `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/UnitOfWork.cs` (new)
- `TransportManager-be/TransportManager.Api/Services/AdministratorBootstrapService.cs` (modified)
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs` (modified)

Workflow record:

- `docs/features/infrastructure/slices/01-introduce-unit-of-work.implementation.md` (modified): Pass 2 appended.

No generated files. No migrations. No design-record update.

### Tests added or changed

- `UnitOfWorkTests` (resolves `IUnitOfWork` and `AppDbContext` from `TestEnvironment`; uses `IdentityRole` rows as data):
  - `Commit_persists_saved_changes`: a separate `AppDbContext` on the same database file sees the committed row.
  - `Rollback_discards_saved_changes`: after rollback and clearing the tracker, the saved row is not present.
  - `DiscardFailedAttempt_ends_open_transaction_and_clears_tracked_entities`: after the discard, `Database.CurrentTransaction` is null, the change tracker has no entries, and the row is not persisted. A new begin → save → commit then succeeds and persists.
  - `Begin_throws_when_a_transaction_is_already_open`: `InvalidOperationException`.
  - `Commit_throws_when_no_transaction_is_open`: `InvalidOperationException`.
- `AdministratorBootstrapServiceTests.Rejected_later_bootstrap_leaves_no_transaction_open`: after a successful bootstrap, a later bootstrap returns `AdministratorAlreadyExists` and the scoped `AppDbContext` has no current transaction.
- `ServiceDependencyTests.No_service_constructor_depends_on_AppDbContext`: for every type in the API assembly whose namespace starts with `TransportManager.Api.Services`, no public or non-public instance constructor has a parameter assignable to `AppDbContext`.

### Verification performed

Ran on the repository working tree on the local Windows machine (.NET SDK 10.0.401). Build outputs under `bin/` and `obj/` and test log files were created or overwritten. Test SQLite databases are temporary files that `TestEnvironment` deletes.

- `dotnet build TransportManager.sln`: PASS (0 warnings, 0 errors).
- `dotnet test TransportManager.sln --no-build`: PASS (41 passed, 0 failed, 0 skipped).
- Focused run of `UnitOfWorkTests`, `ServiceDependencyTests`, `AdministratorBootstrapServiceTests` and `SqliteContentionTests` (`--filter`, normal verbosity): PASS (21 of 21). The run confirmed that all 7 new tests executed.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS (exit 0).
- `dotnet tool run dotnet-ef migrations has-pending-model-changes --project TransportManager-be/TransportManager.Api` (repository-local `dotnet-ef` 10.0.10): PASS ("No changes have been made to the model since the last migration.", exit 0).
- `grep -rn "AppDbContext" TransportManager-be/TransportManager.Api/Services/`: PASS (no matches, exit 1).
- `git diff --stat HEAD -- TransportManager-be/TransportManager.Api/Infrastructure/Migrations`: PASS (empty; no migration or snapshot change).
- `git status --short`: only the slice files listed above.

### Acceptance criteria status

1. No class under `Services/` references `AppDbContext`: PASS (`grep` with no matches; `ServiceDependencyTests`).
2. `IUnitOfWork` and `UnitOfWork` are at the required paths, and `UnitOfWork` is the only non-repository class using `AppDbContext` apart from startup migration and DI: PASS (file inspection and the Pass 1 source search; no production change since).
3. `IUnitOfWork` exposes only save, begin, commit, rollback and one discard member, and holds no repositories or business logic: PASS (file inspection).
4. No custom repository wraps Identity data and no generic `Repository<T>` exists: PASS (source inspection).
5. Bootstrap runs its existence check and Identity writes in one transaction that commits only on success and rolls back on every rejection or failure: PASS (`AdministratorBootstrapServiceTests`, including `Rejected_later_bootstrap_leaves_no_transaction_open`; `SqliteContentionTests.Bootstrap_stops_after_two_retries_and_persists_no_partial_identity_state`; `UnitOfWorkTests` commit and rollback).
6. After a SQLite busy failure, the open transaction is disposed and tracked state is cleared before the next attempt: PASS (`UnitOfWorkTests.DiscardFailedAttempt_...`; `SqliteContentionTests.Bootstrap_retries_the_complete_transaction_and_succeeds_after_lock_release`).
7. The SQLite contention tests show unchanged behavior: PASS (all 5 `SqliteContentionTests` pass with unchanged assertions).
8. All existing backend tests pass, and tests changed only where they construct internals this slice replaces: PASS (41/41; no existing test or assertion modified, only additions).
9. No observable change in behavior, command-line workflow, log output, API contract or schema, and no new migration: PASS (full suite including log and command tests; EF pending-model check; empty migrations diff; Pass 1 diff review).

### Scope check

This pass stayed inside the approved slice and added tests only. The two deviations disclosed in Pass 1 still apply. No further deviations.

### Remaining issues

None.

### Git state

- Working branch: `codex/infra-unit-of-work`
- Base branch: `master`, base commit `036104d883b53923cd51f895a5adb0e559778a18`
- HEAD: `036104d883b53923cd51f895a5adb0e559778a18` (no commit on the slice branch)
- The working tree contains only the slice changes: 3 modified files, 4 new files (`Infrastructure/Repositories/UnitOfWork.cs`, `IUnitOfWork.cs`, `UnitOfWorkTests.cs`, `ServiceDependencyTests.cs`), and this record. No unrelated changes.
- No commit, push, merge or rebase was performed.

### Handoff

Ready for review-slice. Hand off this slice document, the working-tree diff on `codex/infra-unit-of-work`, and this record.
