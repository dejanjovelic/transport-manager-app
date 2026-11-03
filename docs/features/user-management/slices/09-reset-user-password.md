# Slice 09 — Reset a user's password

## Goal

An administrator can give a user who forgot their password a new server-generated temporary password. Every session of that user ends, and the user must change the password at the next sign-in.

## What to build

Add `POST /api/users/{id}/password-reset`, which requires the `X-CSRF-TOKEN` anti-forgery header and has no body.

The action uses no version token. Inside one transaction wrapped in the SQLite busy retry policy, on freshly read data, the checks run in the order given in `docs/DESIGN.md`:

1. Re-check the acting administrator.
2. Return `404` `USER_NOT_FOUND` for an unknown target.
3. Return `403` `OWN_ACCOUNT_ACTION_FORBIDDEN` for the administrator's own account.
4. Return `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.` for a deactivated account.

On success, the service writes, in one transaction:

- a new password hash from a generated temporary password (the Slice 04 generator);
- `MustChangePassword = true`;
- `LockoutEnd = null` and `AccessFailedCount = 0`;
- a rotated security stamp.

It adds one audit entry recording only facts such as `PasswordReplaced` and `SecurityStampRotated`, and `LockoutCleared` when an active lockout was cleared. The response is `200` with `{ user, temporaryPassword }`. Exhausted busy retries return `503` `DATABASE_BUSY`.

A repeated reset, for example after an unknown outcome, runs again: it replaces a password that was never shown and adds a second audit entry.

Frontend:

- A confirmation dialog on `/korisnici`. On success, the client caches only `user` and the Slice 04 one-time password dialog opens.
- The dialog reuses the shared write failure handling, with the temporary-password hint on an unknown outcome.
- The action is disabled, not hidden, with a short explanation on the administrator's own row and on a deactivated account. The administrator's own explanation says that another administrator can do this; the administrator's own password change goes through `/lozinka`.

## Acceptance criteria

- A reset of an active account returns `200` with `{ user, temporaryPassword }` and writes all the fields listed above in one transaction.
- The old password no longer signs in. The temporary password signs in to a restricted session that requires a password change.
- Every existing session of the user gets `401` on its next request.
- A running lockout is cleared and recorded in the audit entry.
- One audit entry is added in the same transaction. It contains no password, hash, stamp, or token.
- The temporary password follows the Slice 04 rules and is never logged, audited, or kept in the query cache.
- A deactivated account returns `400` `ACCOUNT_INACTIVE` with the message pointing to reactivation. The own account returns `403` `OWN_ACCOUNT_ACTION_FORBIDDEN`. An unknown id returns `404` `USER_NOT_FOUND`.
- Any rejection writes nothing, adds no audit entry, and ends no session.
- Two consecutive successful resets each produce a new password and their own audit entry.
- The action is disabled with an explanation on the own row and for a deactivated account. The one-time dialog opens on success.

## Affected boundaries

- API (password-reset endpoint, generated frontend types)
- Application services (reset workflow)
- Persistence (Identity password, lockout, security stamp, audit entry)
- Authentication and authorization (session revocation)
- Frontend (confirmation dialog, one-time password dialog reuse)

This is not an implementation checklist.

## Blocked by

- Slice 04 — Create a user and show the temporary password once

## Out of scope

- Password reset by email or any self-service reset
- An administrator-chosen temporary password
- Changing the login-page text (Slice 11)

## Verification

- Integration tests for each acceptance criterion, including session revocation, sign-in with the old and new password, and lockout clearing with `MutableTimeProvider`.
- A test with `ListLoggerProvider` that the password is never logged.
- Frontend tests for the confirmation, the one-time dialog, the disabled states, and the unknown-outcome hint.
- Run `npm run generate:api`, the builds, the tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`POST /api/users/{id}/password-reset`)
- `docs/DESIGN.md` — "Effects of the administrator account actions"
- `docs/DESIGN.md` — an administrator reset terminates all sessions; restricted session after a reset
- `docs/DESIGN.md` — own-account rules, "User-management rejections", unknown-outcome rules
- `docs/DESIGN.md` — temporary password rules
