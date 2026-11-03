# Slice 08 — Reactivate a user with a new temporary password

## Goal

An administrator can bring back a deactivated account. The returning user always gets new credentials and must change the password at the next sign-in.

## What to build

Add `POST /api/users/{id}/reactivate`, which requires the `X-CSRF-TOKEN` anti-forgery header and has no body.

The action uses no version token. Inside one transaction wrapped in the SQLite busy retry policy, on freshly read data, the checks run in the order given in `docs/DESIGN.md`:

1. Re-check the acting administrator.
2. Return `404` `USER_NOT_FOUND` for an unknown target.
3. Return `400` `ACCOUNT_ALREADY_ACTIVE` — `Nalog je već aktivan.` for an active account.
4. Return `400` `ACTIVE_ACCOUNT_LIMIT_REACHED` while six or more accounts are active.

On success, the service writes, in one transaction:

- a new password hash from a generated temporary password (the Slice 04 generator);
- `MustChangePassword = true`;
- `LockoutEnd = null` and `AccessFailedCount = 0`;
- a rotated security stamp;
- `IsActive = true`.

It adds one audit entry. When an active lockout is cleared, the audit `Changes` record it (for example `LockoutCleared`). The response is `200` with `{ user, temporaryPassword }`. The previous password never works again. Exhausted busy retries return `503` `DATABASE_BUSY`.

Frontend:

- A reactivate action on a deactivated account.
- On success, the client caches only `user` and the Slice 04 one-time password dialog opens.
- The action reuses the shared write failure handling. On an unknown outcome it adds the temporary-password hint, and on a following `ACCOUNT_ALREADY_ACTIVE` it adds the remembered-outcome hint with its reactivate addition.
- The action is disabled, not hidden, with an explanation while six or more accounts are active.

## Acceptance criteria

- Reactivating an inactive account returns `200` with `{ user, temporaryPassword }` and writes all the fields listed above in one transaction.
- The temporary password follows the Slice 04 rules and is never logged, audited, or kept in the query cache.
- The previous password no longer signs in. The temporary password signs in to a restricted session that requires a password change.
- A lockout that was still running is cleared, and the audit entry records that. When no lockout was running, the entry does not claim one was cleared.
- One audit entry is added in the same transaction, with the previous and new values of the changed state and facts such as `PasswordReplaced` and `SecurityStampRotated`. It contains no password, hash, stamp, or token.
- An active account returns `400` `ACCOUNT_ALREADY_ACTIVE`; an unknown id returns `404` `USER_NOT_FOUND`.
- With six active accounts, reactivation returns `400` `ACTIVE_ACCOUNT_LIMIT_REACHED` and writes nothing.
- Any rejection writes nothing and adds no audit entry.
- The one-time dialog opens with the new password. The action is disabled with an explanation at six or more active accounts.

## Affected boundaries

- API (reactivate endpoint, generated frontend types)
- Application services (reactivation workflow, active-account limit)
- Persistence (Identity user, password, lockout, security stamp, audit entry)
- Frontend (reactivate action, one-time password dialog reuse)

This is not an implementation checklist.

## Blocked by

- Slice 07 — Deactivate a user

## Out of scope

- Restoring the previous password or profile values
- Changing the profile or role during reactivation; the administrator does that afterwards
- Automatic deactivation of other accounts to stay within the limit
- Changes to `--recover-admin`, which ignores the limit

## Verification

- Integration tests for each acceptance criterion, including sign-in with the old and the new password, lockout clearing with `MutableTimeProvider`, and the limit at six active accounts.
- A test with `ListLoggerProvider` that the password is never logged.
- Frontend tests for the action, the one-time dialog, the disabled state at the limit, and the unknown-outcome hints.
- Run `npm run generate:api`, the builds, the tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`POST /api/users/{id}/reactivate`)
- `docs/DESIGN.md` — reactivation always issues a new server-generated temporary password
- `docs/DESIGN.md` — "Effects of the administrator account actions"
- `docs/DESIGN.md` — active-account limit, "User-management rejections", unknown-outcome rules
- `docs/DESIGN.md` — temporary password rules
