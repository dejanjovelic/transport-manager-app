# Review record — Infrastructure Slice 03a: Log a pre-migration backup failure once

## Review 1 - 2026-11-04 - ACCEPT

- Base commit: `859325f49c2d6f381236190f033e353d2f986bce` (`master`); HEAD: `859325f49c2d6f381236190f033e353d2f986bce`. The slice is uncommitted in the working tree of branch `claude/infrastructure-fix-duplicate-backup-failure-log`.
- Implementation record reviewed: Pass 1 - 2026-11-04 - initial.

### Verdict

**ACCEPT.** All five acceptance criteria are met.

- `DatabaseMigrator.Fail` now logs the folder and reason at Error without the exception.
- Both callers (`TryMigrateDatabaseAsync` in `Program.cs` and `RecoverAdminCommand.ApplyPendingMigrationsAsync`) are unchanged. They still log the returned `PreMigrationBackupException`, whose inner exception is the original cause, together with the consequence.
- `PreMigrationBackupException` was moved word for word.

I rebuilt the code and ran the full suite, `dotnet format`, and three mutations of my own in an isolated copy. Every mutation was caught by the intended tests. No blocking findings remain.

Limitations:

- The denied-folder process tests return early on Unix when run as root, so they were proven only on Windows.
- The non-backup failure is proven by a process test only for a normal start. `--bootstrap-admin` uses the same unchanged `TryMigrateDatabaseAsync`, so code inspection covers it.

### Findings

Required findings: **None.**

Open decisions: **None.**

Optional improvements:

- **P3 — Fragile slice in a test.** `Normal_start_migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error` uses `output[output.LastIndexOf('\n', failure)..failure]`.
  - If the failure message were on the first line of output, `LastIndexOf` would return `-1` and the range would throw instead of failing the assertion clearly.
  - In practice, start-up log lines precede it, so there is no current impact.

### Acceptance criteria

1. **The exception (with its stack trace) is logged exactly once on a normal start, `--bootstrap-admin`, and `--recover-admin` — PASS.**
   - Implementation: `DatabaseMigrator.cs:117-126`. `Fail` calls `LogError` without the exception.
   - Callers: `Program.cs:129` and `RecoverAdminCommand.cs:145-149` log the wrapper, which carries the cause as its inner exception.
   - Tests: the two-case process theory `Backup_failure_with_an_underlying_exception_logs_that_exception_once` counts `UnauthorizedAccessException` in the Serilog console output. `RecoverAdminCommandTests.Backup_failure_with_an_underlying_exception_logs_that_exception_once` uses `Assert.Single` over all categories' records whose exception chain contains it; `ListLoggerProvider` records every category.
   - Independent evidence: mutation M1 put the exception back in `Fail`, and exactly these three tests failed. This reproduces the reported red run.
   - Missing-folder case: there is no underlying exception, and the caller's single entry is the only trace, before and after the change.
2. **The Error log still has the full folder path, the reason, and the consequence — PASS.**
   - The folder and reason are on `Fail`'s entry; the consequence is on the caller's entry.
   - The existing `DatabaseMigrationTests.AssertSingleBackupError` cases are unchanged and pass. So do the existing missing-folder process tests and the recover test.
   - The new tests also assert the `ERR` folder/reason line and the `ERR` consequence line.
3. **A migration failure that is not a backup failure still logs its exception at Error — PASS.**
   - The process test (a non-SQLite database file) asserts the `ERR` entry, the `SqliteException` after it, and no backup.
   - The recover test asserts exactly one record with an exception: at Error, with reason `MigrationFailed`, carrying the injected `InvalidOperationException`.
   - Mutations M2 (`Program.cs`) and M3 (`RecoverAdminCommand`) removed the exception from each caller. Each was caught by these tests and by the backup tests.
4. **Exit codes, console messages, and no migration after a backup failure are unchanged — PASS.**
   - `Program.cs` and `RecoverAdminCommand.cs` are not in the diff.
   - The existing tests pass unchanged. The new tests assert exit code 1, the `Ažuriranje šeme baze podataka nije uspelo` message, no prompt, and an unchanged migration history.
5. **`PreMigrationBackupException` is in `Infrastructure/PreMigrationBackupException.cs` with the same namespace and public shape — PASS.**
   - The new file declares `public sealed class PreMigrationBackupException(string message, Exception? innerException) : Exception(message, innerException)` in `TransportManager.Api.Infrastructure`. This is identical to the removed declaration in the base revision.
   - The build passes, and the existing `ThrowsAsync<PreMigrationBackupException>` tests pass.

### Tests and verification

What the tests prove:

- Through the real Serilog pipeline in a separate process, the denial exception appears exactly once on a normal start and on `--bootstrap-admin`.
- In the recover path, it appears in exactly one log record.
- The folder, reason, and consequence remain at Error.
- Failures that are not backup failures still carry their exception at the caller.

What they do not prove:

- The non-backup failure under `--bootstrap-admin` as a process; it is covered by shared code.
- The denied-folder cases on Unix as root, where they return early.
- The `the backup could not be written` reason, which uses the same `Fail` path and is covered by inspection.

Independently reproduced, in an isolated copy of the repository in the session scratchpad (no `bin`, `obj`, `node_modules`, or `.git`):

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln --no-build` | PASS, 279/279, 0 skipped |
| `dotnet format TransportManager.sln --verify-no-changes` | exit 0 |
| M1: exception put back in `Fail` | 3 failed: both process theory cases and the recover backup test |
| M2: `Program.cs` `Log.Error` without exception | 3 failed: both process backup cases and the process non-backup test |
| M3: `RecoverAdminCommand` `LogError` without exception | 2 failed: the recover backup test and the recover non-backup test |
| The 5 new tests run 3 more times | PASS each time |

- Each mutation run executed 46 tests, and the source files were restored and confirmed byte-identical with `cmp`.
- The 10-run suite repetition was not required: the slice changes no shared fixture, concurrency, or timing infrastructure.

Reported by the implementer but not independently confirmed:

- The red run before the fix on the unmodified base. Mutation M1 reproduces the same failure condition.
- The implementer's runs in the repository working tree.

Required checks not run: none.

Artifacts:

- The isolated copy, with its `bin`/`obj` outputs and Serilog log files under the test output, was deleted after the review.
- No `tm-migration-*` folders remain in `%TEMP%`.
- No file in the repository working tree was created or modified by verification, apart from this record. `git status` is the same as at the start of the review.
- Note: the implementer's own runs in the working tree created ignored `bin/`/`obj/` outputs and Serilog files under `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/`.

### Scope assessment

The change stayed within the slice. It changes one log call, moves one declaration, and adds tests. The `SpyLocalDatabase.InjectedFailureMessage` constant replaces the same string literal; it is a test-only support change. None of the out-of-scope items were touched: the other Slice 03 optional findings, the backup mechanics, `ApiExceptionHandler`, and the content root.

### Completion-report assessment

Accurate claims:

- The changed-file set matches `git status --untracked-files=all` and the diff.
- The description of each change and test matches the code.
- "No existing test was changed" matches the diff: only new tests, two helpers, and the constant were added.
- The build, test, and format results reproduced exactly (279/279).
- The Git state and base SHA are correct. The base branch is the local `master`.

The record discloses that mutation testing was not run separately. It relies on the red run, which this review's M1–M3 now cover. No unsupported or contradicted claims were found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 03a, Review 1

Paths to include:

```
TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs
TransportManager-be/TransportManager.Api/Infrastructure/PreMigrationBackupException.cs
Tests/TransportManager.Api.Tests/LocalCommands/LocalCommandProcessTests.cs
Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs
docs/features/infrastructure/slices/03a-fix-duplicate-backup-failure-log.implementation.md
docs/features/infrastructure/slices/03a-fix-duplicate-backup-failure-log.review.md
```

Do not include:

- the ignored `bin/`/`obj/` build outputs;
- the Serilog files under `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/` (ignored, test data only).

Unexpected items: none. The working tree contains no unrelated or unattributed changes.

Suggested commit message:

```
fix(infrastructure): log a pre-migration backup failure exception once

DatabaseMigrator.Fail keeps the folder and reason at Error but no longer
attaches the exception; the caller's entry logs the PreMigrationBackupException
(with the cause as inner exception) together with the consequence.
PreMigrationBackupException moves to its own file in Infrastructure/.
```
