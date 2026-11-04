# Implementation record — Slice 03a: Log a pre-migration backup failure once

## Pass 1 - 2026-11-04 - initial

### Implemented

Infrastructure Slice 03a — Log a pre-migration backup failure once. A backup failure now produces exactly one log entry carrying the exception on a normal start, `--bootstrap-admin`, and `--recover-admin`. `DatabaseMigrator.Fail` still logs at Error with the full folder path, the reason, and "no migration was applied", but without the exception. The caller's existing Error entry (`TryMigrateDatabaseAsync` in `Program.cs`, `MigrationFailed` in `RecoverAdminCommand`) keeps the exception and the consequence. That exception is the `PreMigrationBackupException`, whose inner exception carries the original cause and stack trace. `PreMigrationBackupException` moved unchanged to its own file.

Why the exception stays on the caller's entry (the slice leaves this to the implementation): when the folder is missing, `Directory.Exists` finds it without any underlying exception, so the caller's wrapper is the only stack trace in that case. The callers also already log failures that are not backup failures. Neither caller changed.

### Decisions

None. The slice made which entry keeps the exception an implementation choice. The move of the exception class was a user decision recorded in the slice (2026-11-04).

### Changed files

- `TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs` — `Fail` no longer passes the exception to `LogError` (it is still the inner exception of the returned `PreMigrationBackupException`), with a comment saying why. The `PreMigrationBackupException` declaration was removed from the bottom of the file.
- `TransportManager-be/TransportManager.Api/Infrastructure/PreMigrationBackupException.cs` (new) — the same declaration, namespace `TransportManager.Api.Infrastructure`, same public shape.
- `Tests/TransportManager.Api.Tests/LocalCommands/LocalCommandProcessTests.cs` — new process-level tests (see below) and a private `CountOccurrences` helper.
- `Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs` — two new tests, a private `ExceptionChain` helper, and `SpyLocalDatabase.InjectedFailureMessage`, a constant for the existing injected failure message (same text, so existing tests behave the same).
- `docs/features/infrastructure/slices/03a-fix-duplicate-backup-failure-log.implementation.md` — this record.

No generated files. No design-record change.

### Tests added or changed

- `LocalCommandProcessTests.Backup_failure_with_an_underlying_exception_logs_that_exception_once` (theory: normal start, `--bootstrap-admin`). Runs the built application as a process with a denied backup folder (`MigrationTestFolder.DenyWritingBackups`) and checks:
  - exit code 1;
  - an `ERR` line with the full folder path and `with reason access denied`;
  - an `ERR` line with the consequence of the path;
  - `UnauthorizedAccessException` exactly once in the console output;
  - no prompt and no migration.

  It returns early on Unix when run as root, like the existing denied-folder test.
- `LocalCommandProcessTests.Normal_start_migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error`. A database file that is not SQLite makes the normal start exit 1 with the `ERR` entry "Database migration failed; the server was not started", followed by the `SqliteException`. No backup file is written.
- `RecoverAdminCommandTests.Backup_failure_with_an_underlying_exception_logs_that_exception_once`. With a denied backup folder:
  - exit code 1, and the `Ažuriranje šeme baze podataka nije uspelo` message is shown;
  - no prompt and no migration;
  - one Error entry has the folder and `access denied`, and one Error entry has `MigrationFailed`;
  - exactly one log record has an exception chain that contains `UnauthorizedAccessException`.
- `RecoverAdminCommandTests.Migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error`. The injected failure gives exit 1 and exactly one record with an exception: at Error, with reason `MigrationFailed`, carrying the injected `InvalidOperationException`.
- No existing test was changed.

### Verification performed

All of it ran in the repository working tree.

**Red run, before the fix.** Command: `dotnet test Tests/TransportManager.Api.Tests --filter "...Backup_failure_with_an_underlying_exception_logs_that_exception_once|...that_is_not_a_backup_failure"`. Result: 5 tests, 3 failed and 2 passed, as expected.
- The two process theory cases failed with `Assert.Equal() Failure: Expected: 1, Actual: 2`.
- The recover test failed with `Assert.Single() Failure: The collection contained 2 matching items`.
- In all three, every assertion before the count passed.
- The two tests for failures that are not backup failures passed. They guard behaviour that must not change.

**After the fix:**

| Check | Result |
|---|---|
| Focused run: `DatabaseMigrationTests`, `LocalCommandProcessTests`, `RecoverAdminCommandTests`, and the new tests | PASS (46/46) |
| `dotnet build TransportManager.sln` | PASS (0 warnings, 0 errors) |
| `dotnet test TransportManager.sln --no-build` | PASS (279/279, 0 skipped) |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS (exit 0) |

All checks above ran on the final state of the code.

**Mutation testing.** NOT RUN as a separate step. The red run on the unfixed code already shows that each new count test fails when the duplicate entry is present. This logging behaviour is not high-consequence in the sense of §14 of the workflow.

**Artifacts.**
- Build outputs under `bin/` and `obj/` (ignored).
- Serilog entries appended to `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/` by the process tests (ignored by `bin/`). They contain only test data: temporary paths and exception traces.
- Temporary `tm-migration-*` folders were removed by the tests. None were left in `%TEMP%` after the runs.

### Acceptance criteria status

1. **The exception is logged exactly once on a normal start, `--bootstrap-admin` and `--recover-admin` — PASS.** Evidence: the two process theory cases and the new recover test. They were red before the fix (count 2) and are green after it (count 1).
2. **The Error log still has the full folder path, the reason and the consequence — PASS.**
   - The existing tests are unchanged and pass: `DatabaseMigrationTests` (`AssertSingleBackupError`), the normal-start and bootstrap missing-folder process tests, and the recover backup-failure test.
   - The new tests also check the `ERR` lines with the folder, `access denied` and the consequence.
3. **A migration failure that is not a backup failure still logs its exception at Error — PASS.** Evidence: `Normal_start_migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error` (process, `SqliteException`) and `Migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error` (recover).
4. **Exit codes, console messages and no migration after a backup failure are unchanged — PASS.**
   - `Program.cs` and `RecoverAdminCommand.cs` are not in the diff.
   - The existing process and recover tests pass unchanged.
   - The new tests check exit code 1, the `Ažuriranje šeme…` message, no prompt and the unchanged migration history.
5. **`PreMigrationBackupException` is in `Infrastructure/PreMigrationBackupException.cs` with the same namespace and public shape — PASS.** The declaration was moved word for word. The build passes and the existing `Assert.ThrowsAsync<PreMigrationBackupException>` tests pass.

### Scope check

The change stayed inside the approved slice. These were intentionally left out:
- the other optional findings from the Slice 03 review (build-time guard test, empty backup file after cancellation, the generic `--recover-admin` message);
- any change to the backup itself or the folder rule;
- `ApiExceptionHandler` and `Services/Exceptions/`;
- the content root of the local commands.

There were no deviations from the preview.

### Remaining issues

None. Limitation: on Unix the denied-folder tests return early when run as root. They ran fully here, on Windows.

### Git state

- Working branch: `claude/infrastructure-fix-duplicate-backup-failure-log`.
- Base: `master` at `859325f49c2d6f381236190f033e353d2f986bce`.
- HEAD: `859325f49c2d6f381236190f033e353d2f986bce` (no commits on the branch).
- The working tree contains only the slice changes listed above. There are no unrelated changes.
- No commit, push or merge was made.

### Handoff

Ready for review-slice. Record: `docs/features/infrastructure/slices/03a-fix-duplicate-backup-failure-log.implementation.md`.
