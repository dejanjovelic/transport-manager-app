# Slice 04 — Log out securely

## Goal

Allow a user in either a normal or restricted session to end the session without leaving private client state visible or reusable.

## What to build

Provide explicit logout from every authenticated session state. Logout ends the server-recognized session, returns the application to the login experience, and removes all user-private state held by the frontend so that a later user cannot inherit it.

## Acceptance criteria

- A user can log out from a normal authenticated session.
- A user can log out from a restricted mandatory-password-change session.
- Logout invalidates the current authentication session and prevents its further use for protected API behavior.
- After logout, the frontend removes authenticated identity state, all private TanStack Query data, other private in-memory data, and unsaved private form drafts.
- Private content is hidden immediately and the login experience is displayed.
- A later login does not restore private data or drafts belonging to the previous user.
- The logout request uses the established anti-forgery protection.

## Affected boundaries

- Authentication and identity
- API
- Frontend authentication state and private caches

This is not an implementation checklist.

## Blocked by

- Slice 02 — Sign in and establish the correct session state

## Out of scope

- Automatic session expiry
- Password-change-driven revocation of all sessions
- Administrator-driven deactivation or password reset
- Persistence of private drafts across authentication boundaries

## Verification

- Exercise logout from both normal and restricted sessions and verify that the prior session can no longer access protected API behavior.
- Populate private query data and an unsaved private form before logout, then verify that both are removed.
- Log in as a different test user and verify that no data or draft from the previous user is visible.
- Verify anti-forgery enforcement for the logout request.
- Run relevant backend integration tests, frontend authentication-state tests, and the backend and frontend builds required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici
- `CONTEXT.md` — Ograničena sesija
- `docs/adr/0002-same-origin-cookie-authentication.md` — cookie and anti-forgery decisions
- `AGENTS.md` — Frontend Technology Stack; Context; Verification

