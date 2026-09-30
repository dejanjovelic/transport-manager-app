# Slice 01 — Bootstrap the first administrator

## Goal

Allow an authorized server operator to create the first TransportManager administrator securely before the service is first used.

## What to build

Provide the local interactive `TransportManager.Api.exe --bootstrap-admin` workflow. It creates the first individual ASP.NET Core Identity administrator with a unique username and a temporary password that must be changed at the first login.

The workflow accepts the username and hidden password confirmation interactively on the server. It may run only while no administrator account exists. Credentials must not be accepted from command-line arguments or stored in configuration, environment files, or logs.

## Acceptance criteria

- Running the bootstrap command when no administrator exists creates one active user with the `Administrator` role and exactly one required role.
- The operator enters the username and temporary password interactively, and the password input is hidden and confirmed.
- The temporary password is accepted only when it satisfies the established password policy.
- The created administrator is required to change the temporary password at the first login.
- A later bootstrap attempt is rejected when an administrator already exists and does not create or modify an account.
- Successful and rejected bootstrap attempts are recorded without recording a password or other authentication secret.
- The temporary password is never supplied through a command-line argument, hardcoded value, `.env` value, application configuration value, or log entry.
- ASP.NET Core Identity stores the password as a hash rather than plaintext.

## Affected boundaries

- Local server command
- Authentication and identity
- Persistence
- Technical logging

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Signing in through the web application
- Changing the temporary password
- Creating later user accounts through administrator user management
- Recovering an existing administrator
- Production Windows Service and HTTPS deployment

## Verification

- Exercise the command against an isolated empty database and verify the resulting administrator, role, and mandatory-password-change state.
- Verify that password-policy violations and mismatched confirmation are rejected without creating an account.
- Exercise a second bootstrap attempt and verify that it is rejected without changing persisted identity data.
- Inspect captured arguments, configuration, environment usage, and logs to verify that the password is not exposed.
- Run the relevant backend automated tests and backend build required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici
- `CONTEXT.md` — Admin bootstrap; Administrator
- `AGENTS.md` — Users and Authentication; Seed Data; Logging
- `docs/adr/0001-modular-monolith-and-source-layout.md` — confirmed application structure

