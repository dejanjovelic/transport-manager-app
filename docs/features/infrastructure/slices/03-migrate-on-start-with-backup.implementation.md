# Infrastructure Slice 03 — Normal start migrates the database, with a pre-migration backup: implementation record

## Pass 1 - 2026-11-04 - initial

### Implemented

Infrastructure Slice 03, "Normal start migrates the database, with a pre-migration backup". A single migrate-with-backup step (`DatabaseMigrator`) is now used by a normal server start, `--bootstrap-admin`, and `--recover-admin`. It works as follows:

- It reads the pending migrations.
- With pending migrations on a database that already has applied migrations and a plain file data source, it writes a `SqliteConnection.BackupDatabase` copy to `pre-migration-backups` next to the database file, then migrates.
- The backup file is named `<db stem>-<yyyyMMdd-HHmmss>Z-<last applied migration>.db`, using UTC from the registered `TimeProvider`. Its full path is logged at Information.
- It takes no backup when nothing is pending or when the database has no applied migrations.
- When the data source is not a plain file path, it logs the skip at Warning (as proposed in the preview) and migrates.
- If the folder is missing, write access is denied, or the backup cannot be written, it logs an Error that names the full folder path and the reason, applies no migration, and fails. It never creates the folder and never overwrites an existing backup.
- A normal start runs the step before the request pipeline. On failure it logs an Error ("the server was not started") and exits 1.

### Decisions

- Log level for a backup skipped because the data source is not a plain file path. The slice asked for it to be proposed in the preview. Proposed **Warning**; the user approved the preview.
- No other material decisions.

Deviation from the approved preview: the preview said build-time OpenAPI generation stops at `Build()`, so a build would never migrate. That was wrong. `dotnet build` showed that `GetDocument.Insider` runs `Program` past `Build()`, and it ran the step against the ignored dev database. It applied no migration; EF only added and removed its migration-lock row. To keep the behavior the preview promised, the normal-start step is skipped when the entry assembly is `GetDocument.Insider`. This is the documented way to detect build-time document generation. EF design-time tools still stop at `Build()` through `HostAbortedException`.

### Changed files

Production:
- `TransportManager-be/TransportManager.Api/Infrastructure/DatabaseMigrator.cs` (new): the migrate-with-backup step and `PreMigrationBackupException`. It reuses `SqliteDatabaseFile.Resolve` for the data-source check. Migrations are not wrapped in the retry policy.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`: registers `DatabaseMigrator` (scoped). `MigrateDatabaseAsync` now delegates to it, so the bootstrap branch, `LocalSqliteDatabase` (`--recover-admin`), and the test helpers all use the same step.
- `TransportManager-be/TransportManager.Api/Program.cs`: the normal start runs the step before the pipeline, except during build-time OpenAPI generation. The bootstrap branch now reports a step failure with an Error log and exit 1 instead of the generic Fatal handler. Adds the local function `TryMigrateDatabaseAsync`.

Test infrastructure:
- `Tests/TransportManager.Api.Tests/Infrastructure/TestEnvironment.cs`: optional `databaseDirectory`; the default is unchanged.
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`: optional `databaseDirectory`; the default is unchanged.
- `Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs` (new): unpooled helpers that create a database at `InitialIdentitySchema` with a marker role and inspect history, tables, and rows. `MigrationTestFolder` is a per-test folder, optionally containing the backup folder, with a deny-write helper (a Windows deny ACE, or Unix mode 0500).

Record:
- `docs/features/infrastructure/slices/03-migrate-on-start-with-backup.implementation.md` (this file).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs` (new, 8 tests):
  - A pending migration writes a backup with the exact name, padded timestamp, and last applied migration. The backup has the old history, no `AuditEntries`, and the marker row. The database is migrated. The Information log contains the full path, and there are no warnings.
  - Up to date: no backup.
  - Empty history: migrated, no backup, folder not needed.
  - Missing database file: created and migrated, no backup.
  - In-memory shared database: Warning about the skip, then migrated.
  - Missing folder: throws, Error with the full folder path and `missing`, no migration, folder still absent.
  - Denied folder: throws, Error with `access denied`, no migration, no file.
  - An existing backup with the same name is not overwritten: Error, no migration.
- `Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs` (new): a normal start through `WebApplicationFactory` backs up and migrates before any request is sent; the backup content is checked; the first request is answered.
- `Tests/TransportManager.Api.Tests/LocalCommands/LocalCommandProcessTests.cs`: two new real-process tests.
  - Normal start with a missing folder: exits 1 without serving; the console `ERR` line contains the full folder path and `missing`; no migration; folder absent.
  - `--bootstrap-admin` with a missing folder: non-zero exit, no prompt, no user, no migration, folder absent.
- `Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs`:
  - **Changed pre-existing test** `Database_without_the_audit_migration_is_migrated_and_recovered`: it now runs in its own folder that contains `pre-migration-backups`, because the shared step now needs a backup for this database. All earlier assertions are kept, and it also asserts one backup at the old history.
  - New test `Backup_failure_ends_the_command_before_any_prompt_without_migrating_or_changing_accounts`.

### Verification performed

All checks ran in the repository working tree.

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors. Final run after the last change.
- `dotnet test TransportManager.sln`: PASS, 262/262.
- Full suite repeated 10 times on one build, because shared fixtures changed: PASS, 10/10 runs at 262/262 each, 0 failures. Per-run TRX and console output are in the session scratchpad (`runs/run-N.trx|txt`).
- `dotnet format TransportManager.sln --verify-no-changes`: PASS (exit 0), re-run after the mutation restores.
- Build-time check: after adding the guard, a rebuild regenerated `openapi/TransportManager.Api.json` without touching the dev database and logged no migration lines. The dev database's timestamp did not change during the final builds.
- Mutation evidence. Files were restored with `cp` and checked by SHA-256 (`921649a0bb6b32c5`, `fb1a296916ccc32e` before and after).
  - M1, missing folder logs and continues: caught by the missing-folder step test, the recover backup-failure test, and both process tests.
  - M2, back up even when nothing is pending: caught by `Up_to_date_database_creates_no_backup`.
  - M3, drop the no-applied-migrations skip: caught by `Database_without_applied_migrations...` and `Missing_database_file...`.
  - M4, the application creates the folder: caught by `Missing_backup_folder...`.
  - M5, the normal start skips the step: caught by `StartupMigrationTests` and the normal-start process test.

Artifacts:
- The test runs appended to `Logs/` under the test and API `bin` folders (ignored; test data only).
- Before the guard existed, the first `dotnet build` ran the step on the ignored dev database `TransportManager-be/TransportManager.Api/transport-manager.db` at 09:34. During M5 (guard inverted on purpose) the build did so again at 09:43. Each time: "No migrations were applied"; EF added and removed its migration-lock row; size unchanged; timestamp changed.
- M5 left an empty `%TEMP%\tm-process-*` folder; the killed server held it as its working directory. It was deleted. No other `tm-*` or test database files remain in `%TEMP%`.

### Acceptance criteria status

1. Normal start backs up and migrates; schema current before the first request: PASS (`StartupMigrationTests`).
2. Backup made with `BackupDatabase`, can be opened, has the pre-migration schema and data: PASS (`DatabaseMigrationTests` pending test, `StartupMigrationTests`).
3. File name has the timestamp and last migration; full path logged at Information: PASS (exact-name and level assertions).
4. No pending migrations, no backup: PASS (`Up_to_date_database_creates_no_backup`).
5. No applied migrations, no backup, migrated: PASS (empty-history and missing-file tests).
6. Data source not a plain file path: no backup, skip logged, migrated: PASS (in-memory test, Warning).
7. Backup failure: no migration, Error with full folder path and reason, failure with non-zero exit for commands: PASS (missing, denied, and existing-file step tests; recover command test; process tests for normal start, exit 1, and bootstrap, non-zero).
8. The application does not create the folder: PASS (folder-absent assertions; M4 caught).
9. Both commands use the step; `--recover-admin` order and refusals unchanged: PASS (delegation through `MigrateDatabaseAsync`; existing recover and bootstrap tests pass unchanged except the one reported above; new per-command failure tests).
10. Isolated temporary databases; the existing contention test still passes: PASS (`Migration_contention_is_not_retried_by_the_bootstrap_retry_policy` is green in all runs, because the step still calls `MigrateAsync` when nothing is pending).

### Scope check

The change stayed inside the slice. Left out:
- production seed;
- daily backup, retention, secondary copy, and test restore;
- automatic deletion of pre-migration backups;
- installation documentation and the restore procedure;
- the Slice 07 wrong-folder item;
- `--recover-admin`'s non-file refusal.

The deviation is the build-time guard described under Decisions.

### Remaining issues

- On a backup failure, `--recover-admin` still prints its existing Serbian console message "Ažuriranje šeme baze podataka nije uspelo." The Error log, which the console sink also shows, names the folder and the reason. The slice requires no new console text.
- The denied-folder test returns early (passes without asserting) when it runs as root on Linux or macOS, because root ignores Unix permissions. On Windows it runs fully.
- The dev database `TransportManager-be/TransportManager.Api/transport-manager.db` needs a `pre-migration-backups` folder next to it the next time `dotnet run` finds pending migrations. This is intended behavior.
- The empty `tm-process-*` folder left by M5 comes from the existing `TemporaryDirectory.Dispose`, which runs while a killed child process can still hold its working directory. It occurs only when a server actually started. That is pre-existing behavior and was not changed.

### Git state

- Branch: `claude/infrastructure-migrate-on-start-with-backup`.
- Base: `master` @ `20b53cc689b7f3c27f2fa5cf718f0c7736051fb9`. HEAD is the same commit.
- The working tree contains only the slice changes listed above. There are no unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice.
