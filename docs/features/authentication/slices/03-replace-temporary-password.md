# Slice 03 — Replace a temporary password

## Goal

Allow a user in a restricted session to replace a temporary password, revoke that session, and then sign in normally with the new password.

## What to build

Provide the mandatory password-change flow shown after a successful login with a temporary password. While the restriction is active, the user may only view the password-change requirement, submit a new password with confirmation, or log out.

Because the temporary password was just verified during login, this flow does not ask for it again. A successful change revokes every session belonging to the user, including the session performing the change, and requires a new login.

## Acceptance criteria

- A user in a restricted session is directed to the mandatory password-change experience.
- The restricted user cannot access business data or any application function other than the mandatory password change and logout.
- The form requires a new password and matching confirmation but does not require the temporary password to be entered again.
- The new password must satisfy the same established password policy used for temporary passwords.
- Invalid or mismatched values are rejected without changing the password or lifting the restriction.
- A successful change removes the mandatory-password-change requirement.
- A successful change revokes every existing session for that user, including the session that submitted the change.
- After success, the user must sign in again and can obtain a normal session using the new password.
- The former temporary password can no longer be used to authenticate.
- The password-change request uses the established anti-forgery protection.

## Affected boundaries

- Authentication and identity
- Application/backend
- API
- Frontend form and routing
- Persistence

This is not an implementation checklist.

## Blocked by

- Slice 02 — Sign in and establish the correct session state

## Out of scope

- Voluntary password changes from a normal session
- Administrator password reset and other user-management operations
- Local administrator recovery
- General session-expiry warnings

## Verification

- Verify that a temporary-password login reaches a restricted session and that private business access remains denied.
- Verify successful and rejected password-change submissions, including password policy and confirmation behavior.
- Verify that the temporary password is not requested again by this flow.
- Verify that all existing sessions, including the initiating session, become invalid after a successful change.
- Sign in again with the new password and verify a normal session; verify that the old temporary password fails.
- Run relevant backend integration tests, frontend form and routing tests, and the backend and frontend builds required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici
- `CONTEXT.md` — Ograničena sesija
- `docs/adr/0002-same-origin-cookie-authentication.md` — cookie session model
- `AGENTS.md` — Users and Authentication; Forms; Verification

