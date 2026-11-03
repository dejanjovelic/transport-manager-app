# Slice 06 — Change a user's role

## Goal

An administrator can give a user a different role, or fix an account that does not have exactly one role, and the change takes effect immediately, without ever leaving the system without an active administrator.

## What to build

Add `PUT /api/users/{id}/role`, which requires the `X-CSRF-TOKEN` anti-forgery header. The body is the role and `concurrencyStamp`.

Inside one transaction wrapped in the SQLite busy retry policy, the checks run in the order given in `docs/DESIGN.md`:

1. Re-check the acting administrator.
2. Return `404` `USER_NOT_FOUND` for an unknown target.
3. Return `403` `OWN_ACCOUNT_ACTION_FORBIDDEN` — `Ovu radnju nad vašim nalogom može da izvrši drugi administrator.` for the administrator's own account.
4. Return `409` `USER_VERSION_CONFLICT` for a stale stamp. This applies even when the role would stay the same.
5. Return `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.` for a deactivated account.
6. Return `400` `LAST_ACTIVE_ADMINISTRATOR` — `Mora ostati bar jedan aktivan administrator.` when the change would leave no active administrator.

The last-active-administrator check runs only when the target currently counts as an active administrator (`IsActive = true` and only role `Administrator`, per `UserRoles.TryGetSingleRole`) and the change would remove that status. It is evaluated inside the transaction on freshly read data, so two administrators demoting each other at the same time cannot both succeed. Correcting a `Neispravna uloga` account never triggers it.

On success, the account's roles are replaced by exactly the requested role, the security stamp is rotated so every session of that user ends on its next request, one audit entry records the previous and new role, and the response is `200` with the updated user and new stamp. With a current stamp, saving the same single role returns `200` as a no-op, with no write, no audit entry, and no session ended. A rejected change ends no session. Exhausted busy retries return `503` `DATABASE_BUSY`.

Frontend:

- A change-role dialog on `/korisnici`, separate from the profile form. It reads a fresh stamp through `GET /api/users/{id}` and updates the row from the response.
- It reuses the shared write failure handling from Slice 04.
- The action is disabled, not hidden, with a short explanation on the administrator's own row (recognized by comparing usernames with `CurrentSessionDto.Username`) and on a deactivated account.

## Acceptance criteria

- A valid role change returns `200`, leaves the account with exactly the requested role, rotates the security stamp, and adds one audit entry with the previous and new role.
- The affected user's next request gets `401`, and after signing in again the user has the new role.
- An account with no role or several roles can be given one role, and afterwards it has exactly that role.
- Saving the same single role with the current stamp returns `200`, writes nothing, adds no audit entry, and ends no session.
- A stale stamp returns `409` `USER_VERSION_CONFLICT`, also when the requested role equals the current role.
- The administrator's own account returns `403` `OWN_ACCOUNT_ACTION_FORBIDDEN`. A deactivated account returns `400` `ACCOUNT_INACTIVE` with the edit message. An unknown id returns `404` `USER_NOT_FOUND`.
- Demoting the only active administrator returns `400` `LAST_ACTIVE_ADMINISTRATOR`. Of two concurrent changes in which two administrators demote each other, at most one succeeds and at least one active administrator remains.
- A locked administrator and one with a pending password change count as active administrators for this check.
- Any rejection writes nothing and ends no session.
- An invalid role value returns the `400` `ValidationProblemDetails` with `Izabrana uloga nije ispravna.` under `role`.
- The dialog is disabled with an explanation on the own row and on a deactivated account, and updates the row from the response.

## Affected boundaries

- API (role endpoint, generated frontend types)
- Application services (role change workflow, last-active-administrator rule)
- Persistence (Identity role membership, security stamp, audit entry)
- Authentication and authorization (session revocation)
- Frontend (change-role dialog)

This is not an implementation checklist.

## Blocked by

- Slice 04 — Create a user and show the temporary password once

## Out of scope

- Profile fields (Slice 05)
- Assigning more than one role
- Creating, renaming, or removing roles
- Any change to how the policy reads role claims

## Verification

- Integration tests for each acceptance criterion, including the session revocation of the affected user and the concurrent mutual-demotion race, using the existing transaction barrier support.
- A test that the last-administrator check is skipped when correcting an account with several roles and when changing an operator's role.
- Frontend tests for the dialog, the disabled states on the own row and for a deactivated account, and the row update.
- Run `npm run generate:api`, the builds, the tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`PUT /api/users/{id}/role`, role change as its own dialog)
- `docs/DESIGN.md` — role change ends all sessions; same-role no-op; rejected change ends no session
- `docs/DESIGN.md` — last-active-administrator rule and the definition of an active administrator
- `docs/DESIGN.md` — own-account rules and own-row recognition by username
- `docs/DESIGN.md` — "User-management rejections" (check order, stale same-role request gets `409`)
- `CONTEXT.md` — **Active administrator**
