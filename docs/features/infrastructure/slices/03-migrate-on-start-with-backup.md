# Slice 03 — Normal start migrates the database, with a pre-migration backup

## Goal

An upgraded application brings its database schema up to date on start-up by itself, and an administrator always has a consistent copy of the database from just before the upgrade to restore.

## What to build

A normal server start does not apply migrations today; only `--bootstrap-admin` and `--recover-admin` do. Add one migrate-with-backup step used by all three:

1. Read the pending migrations with `GetPendingMigrationsAsync()`.
2. With no pending migrations, do nothing more: no backup is taken.
3. With pending migrations on a database that has no applied migrations (for example the empty database of a first bootstrap), there is nothing to back up: skip the backup and migrate.
4. Otherwise, copy the database with `SqliteConnection.BackupDatabase` (not a plain file copy) into the `pre-migration-backups` folder next to the database file. The file name contains a timestamp and the name of the last applied migration. Log the backup's full path at Information.
5. Apply the pending migrations.

When the configured data source is not a plain file path (for example an in-memory database), the backup is skipped, the skip is logged, and the pending migrations are applied. The log level is proposed in the implementation preview.

If the backup fails, no migration is applied, and the start-up or command stops with an Error log. If a backup is needed and the folder is missing or not writable, the Error log names the full folder path and the reason (missing or access denied). The application never creates this folder; installation creates it.

On a normal start, the step runs before the server takes requests; any failure is logged at Error and stops the start-up. In `--recover-admin`, it keeps its existing place in the command order (after the elevation and database file checks, before the account list), and a failure still ends the command non-zero without a recovery attempt. In `--bootstrap-admin`, it replaces the current plain migration.

Migrations are not wrapped in the SQLite busy retry policy.

## Acceptance criteria

- A normal server start on a database with pending migrations writes a backup file into `pre-migration-backups` next to the database file and then applies the migrations; the schema is up to date before the first request is answered.
- The backup is made with `SqliteConnection.BackupDatabase`, can be opened as a SQLite database, and contains the pre-migration schema and data.
- The backup file name contains a timestamp and the name of the last applied migration, and its full path is logged at Information.
- With no pending migrations, no backup file is created.
- On a database without applied migrations, no backup is attempted and migrations are applied.
- On a data source that is not a plain file path, with pending migrations, no backup is attempted, the skip is logged, and migrations are applied.
- When the backup fails, including a missing or non-writable `pre-migration-backups` folder, no migration is applied, an Error log names the full folder path and the reason, and the start-up or command fails (non-zero exit for the local commands).
- The application does not create the `pre-migration-backups` folder.
- `--bootstrap-admin` and `--recover-admin` use the same step; the existing `--recover-admin` order and its refusal rules for a missing or unsupported database file are unchanged.
- Existing tests keep using isolated temporary databases, and the existing contention test that shows migrations are not retried still passes.

## Affected boundaries

- Infrastructure (start-up, database migration, file system)
- Local commands (`--bootstrap-admin`, `--recover-admin`)
- Logging

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- The production seed; it runs after this step and belongs to user-management Slice 01
- Daily backup, retention, secondary copy, and test restore
- Automatic deletion of pre-migration backups
- The installation and operations documentation, including the restore procedure and creating the folder with service-identity access; DESIGN requires it, but it is separate work
- The open Slice 07 item that `--bootstrap-admin` can create a database silently in the wrong folder
- Changing `--recover-admin`'s refusal of a data source that is not a plain file path; that refusal happens before this step

## Verification

- Tests from `docs/DESIGN.md`: a pending migration produces a backup file and an updated schema; no pending migrations produce no backup file; a backup failure applies no migration and the start-up fails.
- Additional tests for a missing folder (the Error log contains the full path and the reason, and the folder is still missing afterwards), for an empty database (no backup, schema created), for a data source that is not a plain file path (no backup, the skip logged, schema updated), and for the backup file name and Information log.
- Show that the existing `--bootstrap-admin` and `--recover-admin` tests still pass, and add one test per command that a backup failure ends it non-zero without reading or writing accounts.
- Run the full backend test suite, the backend build, and `dotnet format --verify-no-changes`.

## Source decisions

- `docs/DESIGN.md` — "Database migration on start-up", including the folder name `pre-migration-backups` and the skipped backup for a data source that is not a plain file (both confirmed by the user on 2026-11-03)
- `docs/DESIGN.md` — "Administrator recovery implementation" (command order)
- `docs/DESIGN.md` — "Database" (SQLite file local to the backend)
- `AGENTS.md` §13 — migrations are not wrapped in the retry policy
- `docs/adr/0004-use-sqlite-for-lan-edition.md`
