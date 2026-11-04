# Slice 03a — Log a pre-migration backup failure once

## Goal

When the pre-migration backup fails, the log still shows the backup folder, the reason, and the consequence, but the exception and its stack trace appear only once.

## Problem

Defect introduced in Infrastructure Slice 03 and reported as optional finding 1 in its review:

- `DatabaseMigrator.Fail` logs the backup failure at Error with the folder path, the reason, and the exception.
- The caller then logs the same exception at Error again:
  - normal start and `--bootstrap-admin`: `TryMigrateDatabaseAsync` in `Program.cs` ("Database migration failed; {Consequence}");
  - `--recover-admin`: `RecoverAdminCommand.ApplyPendingMigrationsAsync` (reason `MigrationFailed`).
- The second entry adds a useful consequence (for example "the server was not started"), but the repeated stack trace does not. `AGENTS.md` §15 says to avoid duplicate exception logging.

In the same file, `PreMigrationBackupException` is declared at the bottom of `Infrastructure/DatabaseMigrator.cs`. It moves to its own file in the same folder and namespace. It stays in `Infrastructure/` and does not move to `Services/Exceptions/`: it is a technical start-up failure, not an expected rejection reported to a user (user decision, 2026-11-04).

## What to build

Make each backup failure produce exactly one log entry that carries the exception, on each of the three paths (normal start, `--bootstrap-admin`, `--recover-admin`). The folder path, the reason, and the consequence remain in the Error log. Which of the two entries keeps the exception is an implementation choice. A migration failure that is not a backup failure keeps its exception in the caller's log, because `DatabaseMigrator` does not log it.

## Acceptance criteria

- A backup failure on a normal start, `--bootstrap-admin`, and `--recover-admin` logs the exception (with its stack trace) exactly once.
- After a backup failure, the Error log still contains the full backup folder path, the reason (for example `missing`), and the consequence of the path (for example "the server was not started").
- A migration failure that is not a backup failure still logs its exception at Error.
- Exit codes, console messages (including `Ažuriranje šeme baze podataka nije uspelo.` for `--recover-admin`), and the rule that nothing is migrated after a backup failure are unchanged.
- `PreMigrationBackupException` is in its own file, `Infrastructure/PreMigrationBackupException.cs`, with the same namespace and the same public shape.

## Affected boundaries

- Infrastructure (migration step and its exception)
- Application start-up (`Program.cs`) and local commands (logging only)
- Tests

This is not an implementation checklist.

## Blocked by

- Infrastructure Slice 03 — Normal start migrates the database, with a backup before migration (defect origin; merged)

## Out of scope

- The other optional findings of the Infrastructure Slice 03 review: a test for the build-time guard, an empty backup file after cancellation, the generic `--recover-admin` console message
- Any change to when or how the backup is made, the backup name, or the folder rule
- The HTTP exception handler (`ApiExceptionHandler`) and `Services/Exceptions/`
- The content-root behaviour of the local commands

## Verification

- For each of the three paths, a test that counts log entries carrying the exception after a backup failure and expects exactly one. Show it failing on the current code before the fix (the red run). The normal start and `--bootstrap-admin` paths log through Serilog in `Program.cs`, so they need a process-level check of the output.
- The existing tests for the full folder path, the reason, exit codes, and "no migration after a backup failure" keep passing unchanged.
- A test or check that a non-backup migration failure still logs its exception.
- Run the full backend build, test suite, and `dotnet format --verify-no-changes`.

## Source decisions

- `docs/features/infrastructure/slices/03-migrate-on-start-with-backup.review.md` — optional finding 1
- `AGENTS.md` §15 — Logging (avoid duplicate exception logging)
- User decision, 2026-11-04: `PreMigrationBackupException` stays in `Infrastructure/`, in its own file
