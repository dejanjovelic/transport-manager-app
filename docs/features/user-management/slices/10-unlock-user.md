# Slice 10 — Unlock a user

## Goal

An administrator can end a user's temporary sign-in lockout early, without changing the user's password or sessions.

## What to build

Add `POST /api/users/{id}/unlock`, which requires the `X-CSRF-TOKEN` anti-forgery header and has no body.

The action uses no version token. Inside one transaction wrapped in the SQLite busy retry policy, on freshly read data, the checks run in the order given in `docs/DESIGN.md`:

1. Re-check the acting administrator.
2. Return `404` `USER_NOT_FOUND` for an unknown target.
3. Return `403` `OWN_ACCOUNT_ACTION_FORBIDDEN` for the administrator's own account.
4. Return `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan i ne može se otključati.` for a deactivated account.

For a locked account (`LockoutEnd` later than the current time), unlock writes only `LockoutEnd = null` and `AccessFailedCount = 0` and adds one audit entry. For an account that is not locked, it returns `200` as a no-op, without a write and without an audit entry. It changes neither the password nor the security stamp, so no session ends. The response is `200` with the updated user. Exhausted busy retries return `503` `DATABASE_BUSY`.

Frontend:

- An unlock action on `/korisnici` that updates the row from the response, so the `Zaključan` flag disappears.
- It reuses the shared write failure handling from Slice 04.
- It is disabled, not hidden, with a short explanation on the administrator's own row, on a deactivated account, and on an account that is not locked.

## Acceptance criteria

- Unlocking a locked active account returns `200`, sets `LockoutEnd = null` and `AccessFailedCount = 0`, and adds one audit entry with the previous and new values. Nothing else changes.
- The user can sign in immediately afterwards with their existing password, and their existing sessions stay valid.
- Unlocking an account that is not locked returns `200`, writes nothing, and adds no audit entry.
- A deactivated account returns `400` `ACCOUNT_INACTIVE` with the unlock message. The own account returns `403` `OWN_ACCOUNT_ACTION_FORBIDDEN`. An unknown id returns `404` `USER_NOT_FOUND`.
- Any rejection writes nothing and adds no audit entry.
- The action is disabled with an explanation on the own row, for a deactivated account, and for an account that is not locked. After success, the row no longer shows `Zaključan`, and the action becomes disabled.

## Affected boundaries

- API (unlock endpoint, generated frontend types)
- Application services (unlock workflow)
- Persistence (Identity lockout fields, audit entry)
- Frontend (unlock action)

This is not an implementation checklist.

## Blocked by

- Slice 04 — Create a user and show the temporary password once

## Out of scope

- Changes to the lockout policy (5 failures, 15 minutes)
- Changing the password or ending sessions
- Changing the login-page text (Slice 11)

## Verification

- Integration tests for each acceptance criterion, using `MutableTimeProvider` for locked and expired lockouts, including sign-in right after unlock and an existing session that still works.
- Frontend tests for the action, the row update, and the disabled states.
- Run `npm run generate:api`, the builds, the tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`POST /api/users/{id}/unlock`)
- `docs/DESIGN.md` — "Effects of the administrator account actions" (unlock writes, no-op, inactive rejection)
- `docs/DESIGN.md` — an administrator can unlock the account earlier; lockout rules
- `docs/DESIGN.md` — own-account rules, "User-management rejections"
- `docs/DESIGN.md` — unlock disabled in the UI for an account that is not locked (confirmed by the user on 2026-11-03)
