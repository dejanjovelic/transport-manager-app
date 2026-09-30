# Slice 07 — Recover administrator access locally

## Goal

Allow an elevated Windows administrator at the server to restore access to an existing TransportManager administrator without exposing the operation over the network or creating a hidden replacement administrator.

## What to build

Provide the local interactive `TransportManager.Api.exe --recover-admin` workflow. It allows the server operator to choose an existing administrator and enter a hidden, confirmed temporary password. When necessary, recovery reactivates or unlocks the selected account, revokes all existing sessions, and requires the established restricted-session password-change flow at the next login.

Recovery is available only as an elevated local server operation. It is not a web endpoint and does not reveal the old password.

## Acceptance criteria

- The recovery command requires an elevated Windows administrative process on the server.
- Recovery is not exposed through a web or other network endpoint.
- The operator selects an existing account that already has the `Administrator` role; recovery does not create another administrator.
- The new temporary password is entered interactively with hidden input and confirmation and must satisfy the established password policy.
- The command never reveals the current password.
- When needed, recovery reactivates or unlocks the selected administrator.
- Successful recovery updates the account's authentication security state and invalidates every existing session belonging to that administrator.
- The recovered administrator's next successful login produces the established restricted session and requires replacement of the temporary password.
- After completing that password-change flow, the administrator must sign in again with the new password.
- The recovery event is recorded as a local system operation in protected technical and audit records without recording either password.
- Invalid selection or invalid password input does not partially recover or modify an account.

## Affected boundaries

- Local elevated server command
- Authentication and identity
- Persistence
- Session revocation
- Technical logging and audit

This is not an implementation checklist.

## Blocked by

- Slice 03 — Replace a temporary password

## Out of scope

- A network-accessible recovery endpoint
- Email or self-service password recovery
- Creation of an additional administrator
- Routine administrator password resets and account management
- General Windows Service deployment procedures

## Verification

- Exercise recovery against isolated active, locked, and deactivated administrator accounts and verify the resulting account state.
- Verify that a non-administrator account cannot be selected for administrator recovery and that no new account is created.
- Establish existing sessions before recovery and verify that all are invalid afterward.
- Sign in with the temporary recovery password and verify the restricted session, mandatory password-change flow, and subsequent required re-login.
- Verify refusal without the required elevation and verify that no network endpoint exposes the operation.
- Inspect technical and audit records to verify the local recovery event without credential disclosure.
- Run relevant backend automated tests and backend build required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici
- `CONTEXT.md` — Admin recovery; Ograničena sesija; Administrator
- `AGENTS.md` — Users and Authentication; Logging; Verification
- `docs/adr/0002-same-origin-cookie-authentication.md` — session and authentication model
