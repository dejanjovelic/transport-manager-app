# Slice 06 — Enforce and communicate session lifetime

## Goal

Ensure that authenticated sessions expire according to the established idle and absolute limits while giving users accurate warnings and handling confirmed authentication loss differently from temporary connectivity failures.

## What to build

Enforce a sliding 30-minute inactivity period based on genuine authenticated user activity and a nonextendable eight-hour absolute lifetime from login. Warn the user five minutes before either applicable deadline. An idle warning allows explicit continuation only while the session is still valid; an absolute-expiry warning tells the user to save work and cannot extend the session.

When the server confirms that authentication is no longer valid, remove the user's private client state and return to login with an accurate explanation. A temporary network interruption or unavailable server is not treated as confirmed authentication loss: current state and unsaved input remain in memory, and the user can retry without automatic duplication of a state-changing request.

## Acceptance criteria

- A normal or restricted session expires after 30 minutes without genuine authenticated user activity.
- Genuine authenticated user activity renews the idle period while the session remains within its absolute lifetime.
- Merely leaving a tab open and passive background refresh do not renew the idle period.
- Every session expires no later than eight hours after login regardless of activity or prior idle continuation.
- Five minutes before idle expiry, the user sees a countdown and can explicitly choose `Continue session` while the server still considers the session valid.
- Continuing an idle session renews only the idle period and never moves the eight-hour absolute deadline.
- Five minutes before absolute expiry, the user sees a countdown and a prompt to save work, with no option to extend the absolute deadline.
- If continuation reaches the server after the session has expired, no new authenticated session is silently created and the confirmed-loss behavior applies.
- When the server confirms that authentication is invalid, the frontend immediately hides private content, clears authenticated identity, all private TanStack Query data, other private in-memory data, and unsaved private forms.
- Confirmed authentication loss returns the user to login with a clear message that the session expired or became invalid and that unsaved changes were not saved.
- Private data and drafts are not carried through the next login because another user may authenticate.
- A temporary network interruption or unavailable server preserves the current authenticated state and unsaved form in memory, displays a connection problem, and permits an explicit retry.
- Retrying after a connectivity failure does not automatically duplicate a state-changing request.
- The complete idle, absolute-expiry, continuation, confirmed-loss, and connectivity behavior is independently verifiable as one session-lifecycle slice.

## Affected boundaries

- Authentication and session lifecycle
- Application/backend
- API
- Frontend warnings, authentication state, private caches, and forms

This is not an implementation checklist.

## Blocked by

- Slice 02 — Sign in and establish the correct session state
- Slice 04 — Log out securely

## Out of scope

- Extending the eight-hour absolute limit
- Remember-me sessions
- Persisting private drafts across confirmed authentication loss or another user's login
- Offline operation or automatic replay of failed mutations
- Administrator-driven session revocation through user management

## Verification

- Use controllable time in backend and frontend automated tests to verify idle renewal, idle expiry, the absolute deadline, both five-minute warnings, and continuation at the validity boundary.
- Verify that genuine activity renews idle time while passive polling and an open tab do not.
- Verify that an absolute-expiry warning has no continuation action and that no activity extends the absolute deadline.
- Populate private query data and an unsaved form, confirm authentication loss, and verify complete private-state removal and the resulting login message.
- Simulate a network interruption and unavailable server separately from an authentication rejection; verify that private state and unsaved input remain available for retry.
- Verify that recovery from a connectivity failure does not automatically resubmit a state-changing request.
- Run relevant backend integration tests, frontend timer/state tests, end-to-end session tests, and the backend and frontend builds required by `AGENTS.md`.

## Source decisions

- `docs/DESIGN.md` — Autentifikacija, sesije i korisnici; Testiranje
- `CONTEXT.md` — Period neaktivnosti sesije; Apsolutno trajanje sesije; Ograničena sesija
- `docs/adr/0002-same-origin-cookie-authentication.md` — session duration and same-origin cookie model
- `AGENTS.md` — Frontend Technology Stack; HTTP Requests; Verification

