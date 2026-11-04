# Infrastructure Slice 03 — Normal start migrates the database, with a pre-migration backup: review record

## Review 1 - 2026-11-04 - ACCEPT

- Base commit: `20b53cc689b7f3c27f2fa5cf718f0c7736051fb9` (`master`). HEAD: `20b53cc689b7f3c27f2fa5cf718f0c7736051fb9`. The slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 1 (2026-11-04, initial), plus the user's manual test after Pass 1, which was supplied with the review request.

### Verdict

**ACCEPT.** There are no defects, authoritative violations, or material verification gaps. All ten acceptance criteria are met by the code and backed by tests that fail when the behavior is broken. I confirmed this with my own mutations. The build, the full suite (11 runs), and the format check pass on an isolated copy of the final code. Real-process behavior on Windows (`dotnet run`) is covered by the user's manual test after Pass 1 and by the real-process tests. One thing is verified by code inspection only: that the copy uses `SqliteConnection.BackupDatabase` and not a plain file copy. No test can tell the two apart on a database at rest.

### Findings

Required findings: **None.**

Open decisions: **None.**

Optional improvements:

1. **A backup failure is logged twice at Error with the same exception.** `DatabaseMigrator.Fail` ([DatabaseMigrator.cs:117](../../../../TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs#L117)) logs the folder and the reason with the exception. `TryMigrateDatabaseAsync` ([Program.cs:127](../../../../TransportManager-be/TransportManager.Api/Program.cs#L127)) then logs the same exception again, and so does the existing `MigrationFailed` log in `RecoverAdminCommand`. The second log adds the consequence ("the server was not started"), which is useful. The repeated stack trace is not, and AGENTS §15 says to avoid it. Smallest change, if wanted: keep the exception on one of the two logs.
2. **No automated test covers the build-time guard** ([Program.cs:65-74](../../../../TransportManager-be/TransportManager.Api/Program.cs#L65-L74)). Mutation R6 confirmed that the guard is needed: without it, `dotnet build` created and migrated a `transport-manager.db` in the isolated copy. If the guard broke, every build would quietly migrate (and back up) the developer database. A test is optional because the slice does not require the guard. The record discloses it as a deviation from the preview.
3. **A cancellation during the backup leaves an empty backup file.** `TryDelete` runs only for `SqliteException`, `IOException`, and `UnauthorizedAccessException` ([DatabaseMigrator.cs:106](../../../../TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs#L106)). No current caller passes a cancellable token, so this cannot happen today.

### Acceptance criteria

1. **Normal start backs up, then migrates; schema current before the first request — PASS.** The step runs after `Build()` and before the pipeline and `RunAsync` ([Program.cs:63-74](../../../../TransportManager-be/TransportManager.Api/Program.cs#L63-L74)). Evidence: `StartupMigrationTests` checks the schema and the backup after the host starts and before any request is sent. Mutation R4 (start ignores a failure) was caught by that test and by the normal-start process test. The user's manual `dotnet run` confirms it in a real process.
2. **Made with `BackupDatabase`, opens as SQLite, has the pre-migration schema and data — PASS.** Implementation: [DatabaseMigrator.cs:93-105](../../../../TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs#L93-L105). Tests open the backup in ReadWrite mode (never create) and check the old history, the missing `AuditEntries` table, and the marker row. Mutation R1 (migrate before the backup) failed 9 tests. The user opened a real backup and found only `InitialIdentitySchema`, no `AuditEntries`, and the existing user. Limitation: the use of `BackupDatabase` rather than a file copy is verified by inspection only.
3. **Name has the timestamp and the last applied migration; full path logged at Information — PASS.** An exact-name assertion with zero-padded fields uses the registered `TimeProvider`, and the log level is checked. Mutations R2 (Debug level) and R3 (wall clock) were caught. The user saw the path logged at Information.
4. **No pending migrations, no backup — PASS.** Tested by `Up_to_date_database_creates_no_backup`. The user's second start created no new backup.
5. **No applied migrations: no backup, migrations applied — PASS.** Covered by the empty-history and missing-file tests, both without the folder.
6. **Data source not a plain file path: no backup, skip logged, migrated — PASS.** Tested with a shared in-memory database. The skip is logged at Warning, the level approved in the preview. The check reuses `SqliteDatabaseFile.Resolve`, which already has tests.
7. **Backup failure: no migration, Error with the full folder path and the reason, start-up or command fails (non-zero) — PASS.** The missing-folder, denied-folder (Windows deny ACE), and existing-name tests cover the step. The process tests cover a normal start (exit 1, `ERR` line with the path and `missing`) and `--bootstrap-admin` (non-zero, no prompt, no user). The recover test checks non-zero, no prompt, unchanged accounts, and no migration. Mutation R5 (bootstrap back to a plain migration) was caught. Limitation: on Unix the denied-folder test returns early when run as root. On Windows it ran fully.
8. **The application does not create the folder — PASS.** Code: [DatabaseMigrator.cs:62-65](../../../../TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs#L62-L65). Every folder-less test asserts that the folder is still absent.
9. **Both commands use the step; `--recover-admin` order and refusals unchanged — PASS.** `MigrateDatabaseAsync` delegates to `DatabaseMigrator`. `LocalSqliteDatabase` and the bootstrap branch call it. `RecoverAdminCommand.cs` is not in the diff, so its order and refusal rules are unchanged. The existing recover and bootstrap tests pass. The one changed pre-existing test kept all its earlier assertions; only its setup changed (its own folder with a backup folder), and it gained a backup assertion.
10. **Isolated temporary databases; the existing contention test still passes — PASS.** The defaults of `TestEnvironment` and `AuthenticationWebApplicationFactory` are unchanged. `Migration_contention_is_not_retried_by_the_bootstrap_retry_policy` passed in all 11 runs. The step is not wrapped in the retry policy.

### Tests and verification

- **What the tests prove:** the observable behavior of the step on real SQLite files: backup content, file name, log levels, and persisted schema and data in the source database. Failure paths leave the database un-migrated and the folder absent. The process tests prove exit codes and console output of the real executable for a normal start and `--bootstrap-admin`.
- **What they do not prove:** that `BackupDatabase` is used instead of a file copy (inspection only); the build-time guard (no test; see optional improvement 2); Unix permission denial as root; running as a Windows service.
- **Independently reproduced** (in an isolated copy of the working tree under the session scratchpad):
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet test TransportManager.sln`: 262/262, then 10 more full runs, all 262/262 with 0 failures.
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
  - My own mutations, each caught by the targeted tests (47 tests run each time) and each file restored with a matching SHA-256 prefix (`921649a0bb6b32c5`, `fb1a296916ccc32e`):
    - R1, migrate before the backup: 9 failures.
    - R2, path logged at Debug: 1 failure.
    - R3, wall clock instead of `TimeProvider`: 2 failures.
    - R4, normal start ignores a failure: 2 failures.
    - R5, bootstrap uses a plain migration: 1 failure.
  - R6, guard removed: a build created and migrated a database in the copy. This confirms the record's deviation claim.
  - Build-time generation with the guard in place created no database in the copy.
- **User-reported, not independently confirmed:** the manual `dotnet run` test after Pass 1. The dev `pre-migration-backups` folder is empty at the time of review; this does not contradict the report, because the backup may have been removed after it was inspected.
- **Implementer-reported, not independently confirmed:** the implementer's mutations M1-M5 (mine overlap with M4 and M5 in purpose) and the dev-database timestamp changes during their builds.
- **Required checks not run:** none.
- **Artifacts:** the isolated copies (build outputs, `Logs/` folders, OpenAPI documents, the R6 database) were deleted after review. The run, mutation, and build logs remain in the session scratchpad. No `tm-*` or test database files remain in `%TEMP%`. The real repository was not built or tested. Its working tree is unchanged, and the dev database timestamp (11:53) is unchanged.

### Scope assessment

The change stays within the slice. Supporting work that the slice needs:
- the optional `databaseDirectory` parameters on the shared fixtures;
- `MigrationTestDatabase` / `MigrationTestFolder`;
- the bootstrap failure path changing from Fatal to Error with exit 1, which the slice's "stops with an Error log" requires;
- the build-time guard, which keeps builds from touching databases.

None of the out-of-scope items appear: production seed, daily backup and retention, automatic deletion, documentation, the Slice 07 wrong-folder item, and the recover non-file refusal.

### Completion-report assessment

The implementation record is accurate:
- The changed-file list matches `git status`.
- The test descriptions match the code.
- The single changed pre-existing test is disclosed correctly.
- The mutation checksums match the files.
- The deviation and its evidence were reproduced (R6).
- The Git state is correct: base `master` @ `20b53cc`, no commits.
- Limitations are disclosed: the root early return and the console text in `--recover-admin`.

No overstated claims were found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 03, Review 1

Include:

```
TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs
TransportManager-be/TransportManager.Api/Program.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs
Tests/TransportManager.Api.Tests/Infrastructure/TestEnvironment.cs
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
Tests/TransportManager.Api.Tests/LocalCommands/LocalCommandProcessTests.cs
Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs
docs/features/infrastructure/slices/03-migrate-on-start-with-backup.implementation.md
docs/features/infrastructure/slices/03-migrate-on-start-with-backup.review.md
```

Do not include:
- `TransportManager-be/TransportManager.Api/transport-manager.db`, `-shm`, `-wal`: the dev database, ignored by `*.db`.
- `TransportManager-be/TransportManager.Api/pre-migration-backups/`: the empty dev folder the user created for the manual test. Git does not track empty folders, and any backup file in it is ignored by `*.db`.
- `openapi/`, `wwwroot/`, `bin/`, `obj/`, `.vs/`, `*.csproj.user`, `.claude/settings.local.json`: ignored build and local artifacts.

Unexpected items: none.

Suggested commit message:

```
feat(infrastructure): migrate on start with a pre-migration backup

A normal start, --bootstrap-admin, and --recover-admin share one
migrate-with-backup step. With pending migrations on a database that
already has applied migrations, it writes a SqliteConnection.BackupDatabase
copy to pre-migration-backups next to the database file, named with a UTC
timestamp and the last applied migration, and logs its path. A missing or
denied folder, or any backup failure, applies no migration and stops the
start-up or command with an Error. The application never creates the
folder. Build-time OpenAPI generation skips the step.
```
