# Slice 05 — Change a password voluntarily

## Goal

Allow a normally authenticated user to replace their password after proving knowledge of the current password.

## What to build

Provide a voluntary password-change flow available from a normal authenticated session. The user supplies the current password, a new password, and confirmation of the new password. A successful change revokes all of that user's sessions, including the initiating session, and requires authentication with the new password.

## Acceptance criteria

- A user with a normal authenticated session can open and submit the voluntary password-change form.
- The form requires the current password, a new password, and matching confirmation.
- The current password must be verified before the password is changed.
- The new password must satisfy the established password policy.
- An incorrect current password, policy violation, or confirmation mismatch leaves the existing password unchanged.
- A successful change revokes every existing session for that user, including the session that submitted the change.
- After success, protected content is no longer available until the user signs in again with the new password.
- The previous password can no longer be used to authenticate.
- The password-change request uses the established anti-forgery protection.

## Affected boundaries

- Authentication and identity
- Application/backend
- API
- Frontend form and authentication state
- Persistence

This is not an implementation checklist.

## Blocked by

- Slice 02 — Sign in and establish the correct session state

## Out of scope

- Mandatory replacement of a temporary password
- Administrator-initiated password reset
- Local administrator recovery
- Periodic password expiration

## Verification

- Verify successful password change from a normal authenticated session.
- Verify rejection for an incorrect current password, a noncompliant new password, and mismatched confirmation.
- Establish multiple sessions for the same test user and verify that all become invalid after the change.
- Verify that the old password fails and the new password succeeds on a later login.
- Verify anti-forgery enforcement for the password-change request.
- Run relevant backend integration tests, frontend form tests, and the backend and frontend builds required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici
- `docs/adr/0002-same-origin-cookie-authentication.md` — cookie and anti-forgery decisions
- `AGENTS.md` — Users and Authentication; Forms; Verification

