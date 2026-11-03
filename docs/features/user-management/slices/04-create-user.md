# Slice 04 — Create a user and show the temporary password once

## Goal

An administrator can create a user account with a role and receive a server-generated temporary password exactly once, so they can hand the credentials to the new user, who must change the password at first sign-in.

## What to build

This is the first user-management write. It also creates the shared write behavior that Slices 05–10 reuse.

**Read one user.** Add `GET /api/users/{id}`. It returns `200` with the user, including `concurrencyStamp` and never `SecurityStamp`, or `404` `USER_NOT_FOUND` — `Korisnik nije pronađen.`. The read relies on the `Administrator` policy.

**Create.** Add `POST /api/users`, which requires the `X-CSRF-TOKEN` anti-forgery header. The body is username, first name, last name, email, phone, and role.

- **Validation:** data-annotation attributes on the request DTO, with small custom attributes where needed, check the format rules in `docs/DESIGN.md`. They check the trimmed value, so whitespace-only counts as blank, and format attributes ignore blank values. Each attribute uses the Serbian message listed in DESIGN for `username`, `firstName`, `lastName`, `email`, `phoneNumber`, and `role`. The automatic `[ApiController]` `400` reports every field error at once with camelCase keys (infrastructure Slice 04). Malformed JSON keeps the framework's default response.
- **Transaction:** the service trims values, stores a blank email or phone as null, and normalizes phone whitespace. It then creates the account inside one transaction wrapped in the SQLite busy retry policy. In the transaction it:
  - re-checks the acting administrator on freshly read data: `401` for a missing or inactive administrator or a changed security stamp, and an empty `403` for any other failure of the administrator check;
  - rejects a taken username with `400` `USERNAME_TAKEN` — `Korisničko ime je već zauzeto.`, including one held by a deactivated account and compared case-insensitively;
  - rejects creation while six or more accounts are active with `400` `ACTIVE_ACCOUNT_LIMIT_REACHED` — `Dostignut je najveći dozvoljeni broj aktivnih naloga.`;
  - creates the account with `IsActive = true`, `MustChangePassword = true`, exactly the requested role, and a generated temporary password;
  - adds one `AuditEntries` row with a new actor type for a signed-in user and the acting administrator in `ActorUserId` and `ActorName`.
- **Checks** run in the order given in DESIGN.
- **Username race:** when two creates race for one username, the unique index rejects the second, and that also returns `USERNAME_TAKEN`, not `500`.
- **Database busy:** when busy retries are exhausted, the service throws `ServiceUnavailableException`, which returns `503` `DATABASE_BUSY` — `Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.`
- **Success:** `201` with `{ user, temporaryPassword }` and a `Location` header pointing to `GET /api/users/{id}`.

**Temporary password.** The server generates 12 characters from the look-alike-free set (no `0`/`O`, `1`/`l`/`I`), with at least one character from each class the password policy requires. It is returned only in the create response. It is never logged, never written to the audit trail, and redacted from the string representation of any record that carries it.

**Frontend.**
- A create dialog on `/korisnici`, built with React Hook Form. Each `errors` message is shown beside its field, `USERNAME_TAKEN` beside the username field, and other rejections as a form error. The form shows the allowed username characters up front.
- The create action is disabled, not hidden, with an explanation while six or more accounts are active. The API still enforces the limit.
- On success, the client caches only `user` and updates the list, and the one-time password dialog opens:
  - It is rendered above `<Routes>`, so in-app navigation such as browser Back cannot close it; the page underneath may change while it blocks interaction.
  - It shows the username and the password with a copy button, and closes only through its explicit "I've copied it" button, not on an outside click.
  - The password lives only in React state, never in `sessionStorage`, `localStorage`, the URL, or the TanStack Query cache. A confirmed session loss clears it with other private data.
  - While it is open, a `beforeunload` warning covers reload and tab close.

**Shared write failure handling** (reused by Slices 05–10):
- A form checks for `DATABASE_BUSY` before the connectivity check. It keeps the input and the dialog open, shows the message, and lets the administrator save again by hand.
- A connectivity failure (no response, the 30-second timeout, `502`, `504`, or a `503` without `DATABASE_BUSY`) is an unknown outcome:
  - The dialog stays open with its input and shows `Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje naloga pre ponovnog pokušaja.` For create it adds `Ako je izmena sačuvana, novu privremenu lozinku dobijate resetovanjem lozinke.`
  - The users list and that account's query are marked stale. Nothing is resent automatically.
- The dialog remembers an unknown outcome. If the next manual save returns `USER_VERSION_CONFLICT`, `USERNAME_TAKEN`, `ACCOUNT_ALREADY_ACTIVE`, or `ACCOUNT_ALREADY_INACTIVE`, the form shows that error's normal message and adds `Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje naloga u listi.` For create and reactivate it also adds `Ako je nalog sačuvan, novu privremenu lozinku dobijate resetovanjem lozinke.`
  - The flag clears only after a `2xx` reply to a save from the dialog, or when the dialog closes.
- `isConnectivityFailure` does not change.

Names of the new audit actor type and operation, and Serbian wording that DESIGN does not fix (dialog titles, field labels, button labels, the disabled-create explanation), are proposed in the implementation preview for approval.

## Acceptance criteria

- `GET /api/users/{id}` returns `200` with the user and `concurrencyStamp` (never `SecurityStamp`) for an administrator, `404` `USER_NOT_FOUND` for an unknown id, and the policy's `401`/`403` otherwise. Its responses carry `Cache-Control: no-store` and `Pragma: no-cache`.
- A valid create returns `201` with `{ user, temporaryPassword }` and a `Location` header that resolves through `GET /api/users/{id}`.
- The created account is active, has exactly the requested role, has `MustChangePassword = true`, and its stored names, email, and phone are trimmed and normalized. Blank email and phone are stored as null.
- The temporary password has 12 characters, contains no `0`, `O`, `1`, `l`, or `I`, satisfies the password policy, and signs the new user in to a restricted session.
- The temporary password does not appear in any log output at any level, in the audit entry, or in the string representation of the response record.
- Missing or malformed fields return one `400` `ValidationProblemDetails` listing every failing field under its camelCase key with the agreed Serbian message. Whitespace-only counts as blank, and a blank required field shows only its required message.
- A taken username, including one held by a deactivated account or differing only in case, returns `400` `USERNAME_TAKEN`. Two concurrent creates with the same username produce one `201` and one `USERNAME_TAKEN`, never `500`.
- With six active accounts, create returns `400` `ACTIVE_ACCOUNT_LIMIT_REACHED` and writes nothing.
- An acting administrator who was deactivated or whose stamp changed gets `401`; one who was demoted gets an empty `403`; nothing is written in either case.
- A missing or invalid anti-forgery token returns `400` and writes nothing.
- Exhausted `SQLITE_BUSY` retries return `503` `DATABASE_BUSY`, and nothing is committed.
- A successful create adds exactly one audit entry in the same transaction, with the signed-in-user actor type, the acting administrator, the new user's id and username, and the new values. A failed audit write rolls the account back. A rejected create adds no audit entry.
- The one-time dialog shows the username and password, survives in-app navigation, closes only through its explicit button, warns on reload or tab close while open, and keeps the password out of web storage, the URL, and the query cache.
- The create action is disabled with an explanation at six or more active accounts.
- In the frontend, `DATABASE_BUSY` and an unknown outcome each behave as described, including the stale marking and the remembered-outcome hint on a following `USERNAME_TAKEN`.

## Affected boundaries

- API (two endpoints, request and response DTOs, generated frontend types)
- Application services (create workflow, password generator, acting-administrator re-check, retry and `503`)
- Persistence (Identity user and role membership, audit entry)
- Authentication and authorization (anti-forgery, acting-administrator re-check)
- Frontend (create dialog, one-time password dialog, shared write failure handling)
- Logging (secret redaction)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Production seed creates the three roles
- Slice 02 — Administrator views the active user list
- Infrastructure Slice 04 — Central API exception handling and camelCase validation keys

## Out of scope

- Editing, role change, deactivation, reactivation, password reset, and unlock (Slices 05–10)
- An administrator-chosen temporary password; the server always generates it
- Email or phone uniqueness, verification, or notification
- Idempotency keys or server changes for repeated saves
- An audit viewer
- Changes to `--bootstrap-admin`, which keeps its operator-typed password and existing validation
- Migrating the authentication endpoints to the exception pattern

## Verification

- Integration tests for every acceptance criterion on the API, including the concurrent-username race and exhausted busy retries using the existing contention test support.
- A test with `ListLoggerProvider` showing the temporary password appears in no log entry, plus a test of the redacted string representation.
- Tests of the password generator for length, character set, and policy classes over many generated values.
- Frontend tests with `renderApp`: field errors from `errors`, `USERNAME_TAKEN` at the username field, the disabled create action, the one-time dialog (explicit close only, survives navigation, `beforeunload`), `DATABASE_BUSY` handling, and unknown-outcome handling with the remembered hint.
- Run `npm run generate:api`, the backend and frontend builds, backend and frontend tests, `npm run lint`, and `dotnet format --verify-no-changes`.

## Source decisions

- `docs/DESIGN.md` — "User-management API" (`GET /api/users/{id}`, `POST /api/users`, `{ user, temporaryPassword }`)
- `docs/DESIGN.md` — "User-management rejections" (validation, codes, messages, check order)
- `docs/DESIGN.md` — format rules for accounts created through the web application
- `docs/DESIGN.md` — temporary password rules and the one-time dialog
- `docs/DESIGN.md` — "User-management page" (one-time dialog placement, `beforeunload`, unknown outcome and the remembered flag)
- `docs/DESIGN.md` — "API error handling" (`DATABASE_BUSY`, `ServiceUnavailableException`)
- `docs/DESIGN.md` — active-account limit, username immutability and uniqueness, audit of administrator actions
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes" (acting-administrator re-check)
- `docs/adr/0007-no-store-for-all-api-responses.md` — `GET /api/users/{id}` carries `no-store`
- `AGENTS.md` §13, §15 — SQLite busy rules, secret redaction
- `CONTEXT.md` — **Temporary password**, **Unknown outcome**
