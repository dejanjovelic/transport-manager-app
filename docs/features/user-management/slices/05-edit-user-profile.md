# Slice 05 — Edit a user's profile

## Goal

An administrator can correct a user's first name, last name, email, and phone number, including on their own account, without overwriting a newer change made in the meantime.

## What to build

Add `PUT /api/users/{id}/profile`, which requires the `X-CSRF-TOKEN` anti-forgery header. The body is first name, last name, email, phone, and `concurrencyStamp`; the username is not accepted, because it is immutable. Validation uses the same attributes and messages as create for these fields.

Inside one transaction wrapped in the SQLite busy retry policy, the checks run in the order given in `docs/DESIGN.md`:

1. Re-check the acting administrator.
2. Return `404` `USER_NOT_FOUND` for an unknown target.
3. Return `409` `USER_VERSION_CONFLICT` — `Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.` when the sent `concurrencyStamp` differs from the stored one. The check compares the stamp the client sent (set as `OriginalValue` or compared explicitly), never the freshly loaded value.
4. Return `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.` for a deactivated account.

An administrator may edit their own profile; there is no own-account rejection for this action.

On success the service saves the trimmed and normalized values, adds one audit entry with the previous and new values of the changed fields (including email and phone), and returns `200` with the updated user and its new stamp. With a current stamp, saving the same values returns `200` without a write and without an audit entry. Editing a profile ends no session. Exhausted busy retries return `503` `DATABASE_BUSY`.

Frontend:

- An edit-profile dialog on `/korisnici`. When it opens, it reads the account through `GET /api/users/{id}` to get a fresh stamp.
- After a `409`, the dialog shows the conflict message and reloads the account, even when the account no longer matches the list's filters or page.
- On success, the client updates the row from the response without a refetch.
- The dialog reuses the shared write failure handling from Slice 04, including the remembered-outcome hint on `USER_VERSION_CONFLICT`.
- For a deactivated account, the edit action is disabled, not hidden, with a short explanation that the account must be reactivated first.

## Acceptance criteria

- A valid edit with the current stamp returns `200` with the updated user and a new `concurrencyStamp`. The stored names, email, and phone are trimmed and normalized, and a blank email or phone is stored as null.
- The request does not accept a username, and the username never changes.
- A stale stamp returns `409` `USER_VERSION_CONFLICT` and writes nothing, also when the stored stamp changed through the user's own sign-in failure, sign-out, or password change.
- An unknown id returns `404` `USER_NOT_FOUND`; a deactivated account returns `400` `ACCOUNT_INACTIVE` with the edit message.
- An administrator can edit their own profile.
- Saving unchanged values with the current stamp returns `200`, writes nothing, and adds no audit entry.
- A successful change adds exactly one audit entry with the previous and new values of only the changed fields, in the same transaction. A rejected edit adds none.
- The edited user's sessions remain valid.
- Field errors, anti-forgery rejection, acting-administrator `401`/`403`, and `503` `DATABASE_BUSY` behave as in Slice 04.
- The dialog loads a fresh stamp on open, reloads after `409`, updates the row from the response, and is disabled with an explanation for a deactivated account.

## Affected boundaries

- API (profile endpoint, generated frontend types)
- Application services (edit workflow, concurrency check)
- Persistence (Identity user, audit entry)
- Frontend (edit-profile dialog)

This is not an implementation checklist.

## Blocked by

- Slice 04 — Create a user and show the temporary password once

## Out of scope

- Role change (Slice 06); the role is not a field of this form
- Changing the username
- Changing email or phone uniqueness rules

## Verification

- Integration tests for each acceptance criterion, including a stale stamp caused by the user's own failed sign-in, and a check that the edited user's existing session still works afterwards.
- A test that the stamp comparison uses the sent value: change the stored stamp between the client's read and the save, and confirm `409`.
- Frontend tests for fresh-stamp loading, `409` reload, the row update, field errors, and the disabled state for a deactivated account.
- Run `npm run generate:api`, the builds, the tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`PUT /api/users/{id}/profile`, `GET /api/users/{id}` for a fresh stamp and reload)
- `docs/DESIGN.md` — "User-management rejections" (check order, `ACCOUNT_INACTIVE` edit message, same-profile no-op)
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes" (`ConcurrencyStamp` as version token)
- `docs/DESIGN.md` — format rules, audit of administrator actions, "Editing a name, email, or phone number ends no session"
- `docs/DESIGN.md` — own-account rules (editing one's own profile is allowed)
