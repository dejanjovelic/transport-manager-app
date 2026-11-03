# Slice 07 — Deactivate a user

## Goal

An administrator can deactivate an account, for example when the person leaves, so that it can no longer be used. The account stays visible as a read-only record.

## What to build

Add `POST /api/users/{id}/deactivate`, which requires the `X-CSRF-TOKEN` anti-forgery header and has no body.

The action uses no version token. Inside one transaction wrapped in the SQLite busy retry policy, on freshly read data, the checks run in the order given in `docs/DESIGN.md`:

1. Re-check the acting administrator.
2. Return `404` `USER_NOT_FOUND` for an unknown target.
3. Return `403` `OWN_ACCOUNT_ACTION_FORBIDDEN` for the administrator's own account.
4. Return `400` `ACCOUNT_ALREADY_INACTIVE` — `Nalog je već neaktivan.` for an inactive account.
5. Return `400` `LAST_ACTIVE_ADMINISTRATOR` when the target is an active administrator and deactivating it would leave none.

On success, the service sets `IsActive = false` and rotates the security stamp, so every session of that user ends on its next request. It adds one audit entry without a reason and returns `200` with the updated user. Exhausted busy retries return `503` `DATABASE_BUSY`.

Frontend:

- A confirmation dialog on `/korisnici` with no reason field. It reuses the shared write failure handling from Slice 04, including the remembered-outcome hint on `ACCOUNT_ALREADY_INACTIVE`.
- The action is disabled, not hidden, with a short explanation on the administrator's own row.
- A deactivated account is read-only except for reactivation. Its actions are shown disabled with a short explanation. This includes the actions from Slices 05 and 06, and those from Slices 09 and 10 once they exist.

## Acceptance criteria

- Deactivating an active account returns `200`, sets `IsActive = false`, rotates the security stamp, and adds one audit entry with the previous and new `IsActive` and the stamp rotation. The entry stores no reason.
- The deactivated user's next request gets `401`, and a later sign-in fails with the uniform `SIGN_IN_FAILED` response.
- The deactivated account no longer counts toward the active-account count, stays in the list under `Neaktivni` and `Svi`, and is still returned by `GET /api/users/{id}`.
- An inactive account returns `400` `ACCOUNT_ALREADY_INACTIVE`; the own account returns `403` `OWN_ACCOUNT_ACTION_FORBIDDEN`; an unknown id returns `404` `USER_NOT_FOUND`.
- Deactivating the only active administrator returns `400` `LAST_ACTIVE_ADMINISTRATOR`. Of two concurrent requests in which two administrators deactivate each other, at most one succeeds and at least one active administrator remains.
- Deactivating an operator or an account with `Neispravna uloga` never triggers the last-administrator check.
- Any rejection writes nothing, adds no audit entry, and ends no session.
- The confirmation dialog has no reason field. The action is disabled with an explanation on the own row. A deactivated account's other actions are disabled with an explanation.

## Affected boundaries

- API (deactivate endpoint, generated frontend types)
- Application services (deactivation workflow, last-active-administrator rule)
- Persistence (Identity user, security stamp, audit entry)
- Authentication and authorization (session revocation)
- Frontend (confirmation dialog, read-only state of deactivated accounts)

This is not an implementation checklist.

## Blocked by

- Slice 04 — Create a user and show the temporary password once

## Out of scope

- Reactivation (Slice 08)
- A deactivation reason
- Deleting accounts; accounts are never deleted

## Verification

- Integration tests for each acceptance criterion, including session revocation, the failed sign-in after deactivation, and the concurrent mutual-deactivation race.
- Frontend tests for the confirmation dialog, the own-row disabled state, and the disabled actions of a deactivated account.
- Run `npm run generate:api`, the builds, the tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`POST /api/users/{id}/deactivate`)
- `docs/DESIGN.md` — deactivation requires confirmation but no reason; a deactivated account is read-only except for reactivation
- `docs/DESIGN.md` — account deactivation terminates all sessions
- `docs/DESIGN.md` — last-active-administrator rule, own-account rules, "User-management rejections"
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes" (no version for deactivate)
- `CONTEXT.md` — **Deactivation**
