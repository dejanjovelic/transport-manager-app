# Slice 06a — Fix session request failures

## Goal

A server error on a session request is not reported as a lost connection, and a successful password change always ends with the password-changed notice. The Slice 06 tests also prove that Retry on the session-check screen re-evaluates the warning timing.

## Problem

Three follow-ups from the Slice 06 review (`06-enforce-and-communicate-session-lifetime.review.md`, Review 1 O2 and O3, Review 2 O6):

- **O2.** `settleFailure` in `TransportManager-fe/src/context/AuthContext.tsx` treats every non-`401` failure of the heartbeat, `Nastavi sesiju` and the passive session re-check as a connection problem. A `500`, `400` (for example a stale anti-forgery token) or `403` therefore shows „Veza sa serverom nije dostupna…“. This contradicts `docs/DESIGN.md`, which defines connectivity failures as no response, a timeout, `502`, `503` and `504`, and keeps a `500` without the global connection notice. `isConnectivityFailure` already encodes the correct list but is not used there.
- **O3.** The pointerdown or keydown that submits a password form can also start an activity renewal. If the server commits the password change first and the renewal's `401` reaches the browser before the change's `204`, the interceptor confirms a loss with `sessionExpired`. The user then sees "session expired, unsaved changes lost" instead of „Lozinka je uspešno promenjena. Prijavite se novom lozinkom.“ Note that the pointerdown happens before the form's submit handler runs.
- **O6.** On the session-check screen, Retry refreshes the evaluation time after its answer. This is covered only indirectly (mutation MR1 was killed by the end-state test only). The consequence that is not tested directly: without the refresh, an answer that places the session inside the warning window is evaluated as `active`, and the warning is skipped.

## What to build

Classify non-`401` failures of session requests correctly, show a clear message where the user asked for something, and make a successful password change win over a concurrent session request that fails with `401`.

## Acceptance criteria

Server errors (any response other than `401` that is not a connectivity failure, for example `500`, `400`, `403`):

- A heartbeat (activity renewal triggered by interaction) that fails with a server error shows nothing, does not show the connection notice, is not a loss, and is not retried automatically.
- A passive session re-check (before a warning, on visibility, on `online`, after waking) that fails with a server error does not show the connection notice and is not a loss. A failed check before a warning still shows the warning from the local deadline.
- `Nastavi sesiju` that fails with a server error keeps the warning open and shows inside it: `Sesija nije produžena zbog greške na serveru. Pokušajte ponovo.` The user can click `Nastavi sesiju` again. The message disappears when a later renewal succeeds or the warning closes. (Confirmed by the user on 2026-10-21.)
- At local zero, when the session check fails with a server error, the session-check screen shows `Server trenutno ne može da potvrdi da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.` and `Pokušaj ponovo`. Content stays hidden, mounted and inert, and input is preserved. (Confirmed by the user on 2026-10-21.) This replaces the behavior accepted in Slice 06 (connection text after a `500` at zero).
- Connectivity failures (no response, timeout, `502`, `503`, `504`) behave exactly as in Slice 06, including the connection notice and the connection text on the session-check screen.
- A `401` behaves exactly as in Slice 06 (confirmed loss).

Password change and concurrent session requests:

- When a mandatory or voluntary password change succeeds (`204`), the login page shows `Lozinka je uspešno promenjena. Prijavite se novom lozinkom.`, even if a heartbeat or session re-check started by the same interaction, or running at the same time, received `401` before the `204` arrived.
- When the change does not succeed, a `401` received meanwhile still ends the session with the notice it would have had in Slice 06 (including `sessionEndedPasswordMaybeChanged` after an uncertain outcome).
- The session is cleared exactly once, and nothing carries over to the next sign-in.

Retry evaluation time:

- A test proves that after Retry on the session-check screen, an answer that places the session inside the warning window shows the warning (the evaluation time is refreshed), and fails when the refresh is removed.

General:

- No backend change, and no API contract or generated-type change.
- Existing Slice 06 behavior not named above is unchanged; existing tests are not weakened.

## Affected boundaries

- Frontend session context, session lifetime monitor and the two password-change pages
- Frontend tests
- `docs/DESIGN.md` (the two confirmed texts and the replaced `500`-at-zero behavior)

This is not an implementation checklist.

## Blocked by

- Slice 06 — Enforce and communicate session lifetime (merged)

## Out of scope

- The `503` mapping for exhausted `SQLITE_BUSY` retries and `ExceptionHandlingMiddleware` (error-handling slice)
- Concurrent sign-out returning `500` (Slice 04, open decision)
- Review 1 O1 (clearing the uncertain-password flag after a later `200`)
- E2E infrastructure (Playwright)

## Verification

- Red tests first: each new or changed behavior above has a test that fails on the current code before the fix (show the red run). For O3, if the race cannot be reproduced deterministically, test its deterministic precondition and say so.
- Mock only the HTTP layer (the axios adapter or the existing fake session server), not `AuthContext` or the API functions.
- Server-error tests cover at least `500`, `400` and `403`; connectivity tests cover no response, timeout and `502`/`503`/`504` and must still show the connection notice.
- Mutation evidence for: `settleFailure` classification, the `Nastavi sesiju` error message, the session-check screen text, the password-change precedence, and the Retry time refresh.
- The slice changes timing-sensitive frontend code: run the full frontend suite at least 10 times and report every failure with its captured message.
- Run `npm run lint`, `npm test`, `npm run build` (includes `check:api`; `api-schema.d.ts` unchanged), `dotnet build` and `dotnet test`.
- Provide a manual test script for the browser (Vite dev server and the `https-short-session` profile) covering: a `500` on Continue, a `500` on the session check at zero, and a connectivity failure for comparison. Mark the real-browser part `NOT VERIFIED` until the user reports the result.

## Source decisions

- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.review.md` — Review 1 O2, O3; Review 2 O6
- `docs/DESIGN.md` — Session lifecycle implementation (connectivity failures, `500` handling)
- User decisions of 2026-10-21: the `Nastavi sesiju` server-error message and the new session-check text above
- `AGENTS.md` — Frontend Technology Stack; Verification
