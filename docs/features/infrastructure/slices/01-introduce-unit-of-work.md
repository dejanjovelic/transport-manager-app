# Slice 01 — Introduce Unit of Work for accepted persistence code

## Goal

Make the already accepted bootstrap and authentication code follow the repository and Unit of Work rules in `AGENTS.md` §13, without any observable change in behavior.

## What to build

Add the `IUnitOfWork` abstraction in `Services/IServices/IUnitOfWork.cs` and its implementation `UnitOfWork` in `Infrastructure/Repositories/UnitOfWork.cs`, registered with the same scope as `AppDbContext`. `IUnitOfWork` has the members listed in `AGENTS.md` §13 (`SaveAsync`, `BeginTransactionAsync`, `CommitAsync`, `RollbackAsync`) plus one member that discards a failed attempt: it disposes any open transaction and clears tracked state. It does not hold repositories and contains no business logic.

Move every service that currently uses `AppDbContext` onto `IUnitOfWork`. Inspection at planning time found one: the administrator bootstrap service from authentication Slice 01. It uses `AppDbContext` for:

- clearing tracked state between SQLite busy retries;
- the serializable transaction that makes the bootstrap check and the Identity writes atomic;
- the "an administrator already exists" check, which reads Identity role-membership data directly.

The authentication service and claims principal factory from authentication Slice 02 already use only the Identity managers. Confirm this at implementation time.

The existing SQLite busy retry behavior must be preserved exactly:

- the availability read and the complete bootstrap transaction are each retried as a whole, with the same operation names, retry budget, delays and log messages;
- after each busy failure, any open transaction is disposed and failed tracked state is cleared before the next attempt;
- a rejected bootstrap (administrator already exists, Identity failure) still rolls back without committing;
- no SQLite operation follows a successful commit, which keeps the retry-safety guarantee documented in the service.

The transaction keeps semantics equivalent to the current `IsolationLevel.Serializable` transaction. `UnitOfWork.BeginTransactionAsync()` takes no isolation-level parameter. Internally it uses the same `BeginTransactionAsync(IsolationLevel.Serializable)` call the bootstrap service uses today, so SQLite locking and busy behavior stay identical.

Identity data (users, roles, role membership, passwords, sign-in) continues to be accessed only through `UserManager`, `RoleManager` and `SignInManager`. That includes the administrator-existence check. Do not add custom repositories for Identity data.

## Acceptance criteria

- No class under `Services/` references `AppDbContext`.
- `IUnitOfWork` exists at `Services/IServices/IUnitOfWork.cs` and `UnitOfWork` at `Infrastructure/Repositories/UnitOfWork.cs`. `UnitOfWork` is the only non-repository class that uses `AppDbContext`, apart from the existing startup migration and DI registration.
- `IUnitOfWork` exposes only save, begin, commit, rollback and the single discard member. It holds no repositories and no business logic.
- No custom repository wraps Identity data, and no generic `Repository<T>` is introduced.
- Bootstrap still runs its existence check and Identity writes in one transaction that commits only on success and rolls back on every rejection or failure.
- After a SQLite busy failure, the open transaction is disposed and tracked state is cleared before the next attempt.
- The SQLite contention tests still show the same behavior: the whole transaction is retried and then succeeds once the lock is released; exactly two retries are made, followed by one exhaustion log, with no partial Identity state persisted; the availability read is retried as a whole; and migration contention is not retried.
- All existing backend tests pass. Existing tests are changed only where they construct or resolve internals that this slice replaces, never to weaken an assertion.
- There is no observable change in behavior, command-line workflow, log output, API contract, or database schema, and no new migration.

## Affected boundaries

- Application services (administrator bootstrap)
- Persistence and infrastructure (Unit of Work, transactions, SQLite retry integration)
- Dependency registration

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- New features or behavior changes of any kind
- Repositories for business entities
- Repositories that wrap ASP.NET Core Identity data
- Changes to the behavior of `SqliteBusyRetryPolicy` (retry budget, delays, busy detection, logging)
- Changes to database migration at startup
- Authentication Slices 03–07 and their planned behavior
- Editing `AGENTS.md`

## Verification

- Search the backend source and confirm that no service references `AppDbContext`.
- Run the full backend test suite, including `SqliteContentionTests` and `AdministratorBootstrapServiceTests`, and confirm that every test passes with unchanged assertions.
- Run the backend build required by `AGENTS.md`.
- Confirm that no migration was added and that the model snapshot is unchanged.
- Review the diff and confirm that no controller, DTO, API route, log message, or command-line output changed.

## Source decisions

- `AGENTS.md` §13 — Entity Framework Core and SQLite (repository and Unit of Work rules, Identity managers)
- `AGENTS.md` §6, §7 — service and repository responsibilities
- `docs/features/authentication/slices/01-bootstrap-first-administrator.md` — accepted bootstrap behavior to preserve
- `docs/features/authentication/slices/02-sign-in-and-establish-session-state.md` — accepted sign-in behavior to preserve
- `docs/adr/0004-use-sqlite-for-lan-edition.md` — SQLite persistence
- Planning decision (user, 2026-10-07): `IUnitOfWork` gets one discard member for resetting a failed attempt
