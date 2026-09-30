# Slice 02 — Sign in and establish the correct session state

## Goal

Allow a user to sign in with a username and password and establish either a normal authenticated session or a restricted session that requires a password change.

## What to build

Provide the web login flow using same-origin ASP.NET Core Identity cookie authentication. After successful credential verification, the application exposes the current authenticated identity, its single assigned role, and whether the session is restricted because a temporary password must be changed.

Private application content and protected API behavior are available only through a valid normal session. A restricted session is recognized but cannot access business data or ordinary application functions. Invalid credentials, deactivated accounts, and locked accounts do not establish a usable session.

The login flow enforces the established lockout policy, does not offer `Remember me`, and does not introduce public registration or email-based authentication or recovery.

## Acceptance criteria

- A user can submit a username and password from the login page.
- Valid credentials for an active user establish a protected same-origin `HttpOnly` cookie session without exposing an authentication secret to frontend JavaScript.
- The current-session result identifies the signed-in user, exactly one assigned role, and whether a mandatory password change restricts the session.
- A user whose temporary password must be changed receives a restricted session and cannot access private business data or ordinary application functionality.
- A user who does not require a password change receives a normal session and can cross the authenticated application boundary.
- Unauthenticated requests cannot access protected API behavior or private frontend routes.
- Invalid credentials and deactivated accounts do not establish a usable authenticated session.
- After five consecutive failed login attempts, the account is locked for 15 minutes; attempts during that period do not establish a session.
- A successful login resets the consecutive-failure counter.
- Failed attempts and lockout events are recorded without logging the attempted password.
- The login flow has no `Remember me`, public registration, email login, or email password-reset option.
- Authentication state-changing requests in this flow use the established anti-forgery protection.
- The frontend and API use the same-origin cookie model; no browser-stored JWT is introduced.

## Affected boundaries

- Authentication and identity
- Application/backend
- API
- Frontend routing and authentication state
- Persistence
- Technical logging

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Creating the first administrator through the production bootstrap path
- Performing the mandatory temporary-password change
- Explicit logout
- Session-expiry warnings and continuation
- Administrator user-management operations
- Authorization rules for individual business features

## Verification

- Use isolated test users to verify normal and restricted successful-login outcomes independently of the production bootstrap workflow.
- Verify invalid credentials, deactivated accounts, the five-attempt lockout threshold, the 15-minute lockout, and failure-counter reset after a successful login.
- Verify that protected API behavior and private routes reject an unauthenticated user and reject a restricted session where normal access is required.
- Verify the current-session identity, single role, and restriction state returned for authenticated users.
- Verify cookie security behavior, anti-forgery enforcement, and the absence of a browser-stored JWT or `Remember me` behavior.
- Run relevant backend integration tests, frontend tests, and the backend and frontend builds required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici; Uloge i dozvole; Testiranje
- `CONTEXT.md` — Ograničena sesija; Administrator; Operator; Viewer
- `docs/adr/0002-same-origin-cookie-authentication.md` — accepted authentication model
- `AGENTS.md` — Users and Authentication; Backend-to-Frontend Contract; Verification

