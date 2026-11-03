# Slice 01 — Production seed creates the three roles

## Goal

Every database used by the application contains the `Administrator`, `Operator`, and `Viewer` roles, so an administrator can later create and manage accounts with any of them.

## What to build

Add one dedicated, idempotent production seed class. It creates `Administrator`, `Operator`, and `Viewer` when they are missing, looked up by name through `RoleManager`. It never changes or removes an existing role, so an `Administrator` role created earlier with a random Id is kept, not duplicated.

The seed runs:

- on every normal server start, after the migrate-with-backup step and before the server takes requests;
- in `--bootstrap-admin` and `--recover-admin`, right after they apply migrations.

A seed failure is logged at Error and stops the start-up or the command with a non-zero exit, before any account is read or written. A database is therefore complete after bootstrap even if the server has never started.

`AdministratorBootstrapService` no longer creates the `Administrator` role itself; it relies on the seed having run.

The seed writes follow the SQLite busy rules in `AGENTS.md` §13.

## Acceptance criteria

- After a normal start, the database contains exactly the roles `Administrator`, `Operator`, and `Viewer`.
- Starting twice leaves exactly three roles.
- An existing `Administrator` role with a random Id is kept with the same Id, and no second `Administrator` role is created.
- Bootstrap on an empty database creates all three roles and the administrator, who has the `Administrator` role.
- `AdministratorBootstrapService` does not create roles.
- `--recover-admin` runs the seed after migrations and before the account list.
- A seed failure on a normal start is logged at Error and stops the start-up; in either local command it is logged at Error and ends the command with a non-zero exit, before any account is read or written.
- The seed never renames, changes, or removes an existing role.

## Affected boundaries

- Infrastructure (start-up sequence, seed)
- Local commands (`--bootstrap-admin`, `--recover-admin`)
- Application services (administrator bootstrap)
- Persistence (Identity roles)

This is not an implementation checklist.

## Blocked by

- Infrastructure Slice 03 — Normal start migrates the database, with a pre-migration backup

## Out of scope

- VAT rates, vehicle statuses, expense categories, and the initial country. Their seed rules are decided per data type when that data is added
- Demonstration data and its local command
- Assigning roles to existing accounts or repairing accounts without exactly one role
- Users, vehicles, drivers, trips, or expenses

## Verification

- The tests from `docs/DESIGN.md`: two starts leave exactly three roles; an existing `Administrator` role with a random Id is kept, not duplicated; bootstrap on an empty database creates all three roles.
- Tests that a seed failure stops the normal start and ends each local command non-zero without reading or writing an account.
- Existing `AdministratorBootstrapServiceTests`, `BootstrapAdminCommandTests`, and `RecoverAdminCommandTests` still pass. They change only where they relied on bootstrap creating the role.
- Run the full backend test suite and the backend build.

## Source decisions

- `docs/DESIGN.md` — "Production seed mechanism" and its role rules, including that a seed failure stops `--bootstrap-admin` and `--recover-admin` (confirmed by the user on 2026-11-03)
- `docs/DESIGN.md` — "Administrator recovery implementation" (command order)
- `docs/DESIGN.md` — "Database migration on start-up" (seed after migrations)
- `AGENTS.md` §13, §17 — SQLite busy rules and seed data
