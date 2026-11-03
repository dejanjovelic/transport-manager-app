# Slice 02 — Administrator views the active user list

## Goal

An administrator can open `/korisnici` and see the active user accounts with their role, status, contact details, and flags, and can see the active-account count. Nobody else can read the list.

## What to build

**Authorization.** Add the named `Administrator` authorization policy. It reads only the claims of the current principal, with no custom authorization handler and no database query. It requires an authenticated user, `RequiresPasswordChange` equal to `False`, and exactly one role claim whose value is `Administrator`. An anonymous or revoked session gets an empty `401`. A restricted session or a session that fails the role requirement gets an empty `403`, like the existing policies.

**API.** Add the user-management controller at `/api/users`, protected as a whole by the `Administrator` policy, with `GET /api/users`. In this slice it returns the default view only: active accounts, sorted by last name, with username as the final tie-breaker, using `sr-Latn-RS` comparison. Pagination is server-side at 25 rows per page, with the page number as a query parameter. The paged response follows the list rules (page number, `pageSize = 25`, total result count, total page count). It also includes the current active-account count, which does not depend on the filters.

Each row carries what the list shows: username, first name, last name, role, status, email, phone, a flag for a running lockout, and a flag for a pending mandatory password change. An account that does not have exactly one role (per `UserRoles.TryGetSingleRole`) is marked so the UI can show `Neispravna uloga`. No last-sign-in value is stored or shown. A row never contains a password hash or security stamp. Filtering, sorting, and paging happen in memory on the server.

**Frontend.**
- Add `/korisnici`, guarded by a new `AdministratorRoute` nested inside `NormalSessionRoute`. The guard checks `session.role === "Administrator"` and sends anyone else to `/` without a message. The guard is a convenience; the API enforces access.
- The home page shows a `Korisnici` link next to `Promeni lozinku`, only to administrators. The page reads the list through TanStack Query and an Axios module on the generated types.
- Columns: username, full name, role, status, email, phone, plus the flags `Zaključan` and `Čeka promenu lozinke`, and the `Neispravna uloga` marker.
- The page shows the active-account count, and a warning while more than six accounts are active.
- An empty `403` to the list read shows `Nemate pravo pristupa ovoj stranici.` and does not end the session. A `401` follows the existing confirmed-loss handling.

**Recovery warning.** When `--recover-admin` finishes while more than six accounts are active, it prints a console warning.

`docs/DESIGN.md` does not fix the Serbian wording of the over-limit warnings (page and console), role and status labels, or page headings. The implementation proposes them in its preview for approval.

## Acceptance criteria

- `GET /api/users` returns `200` to an administrator with a normal session, with only active accounts by default, sorted by last name using Serbian ordering, with username as the final tie-breaker.
- Pages hold at most 25 rows; the response contains the page number, `pageSize = 25`, the total count, the total page count, and the active-account count.
- A page number beyond the last page returns `200` with an empty list and the total count, not an error.
- A page number below 1 (for example `0` or `-1`) returns `400` `ValidationProblemDetails` and no list.
- The active-account count includes every account with `IsActive = true`, whatever its roles.
- An anonymous request gets an empty `401`. A restricted session, an `Operator`, a `Viewer`, and an account with several roles including `Administrator` get an empty `403`.
- A demoted administrator is rejected: after the role of a signed-in administrator is changed away from `Administrator` (directly through Identity in the test), that session's next list request does not get `200`.
- `GET /api/users` responses carry `Cache-Control: no-store` and `Pragma: no-cache`.
- Rows show the lockout flag only while `LockoutEnd` is later than the current time, the pending-change flag when `MustChangePassword` is set, and the invalid-role marker for an account with no role or several roles.
- No row contains a password hash, security stamp, or last-sign-in value.
- `/korisnici` shows the list to an administrator; any other normal session is sent to `/` without a message. The `Korisnici` link is visible only to administrators.
- An empty `403` to the list read shows `Nemate pravo pristupa ovoj stranici.` and keeps the session.
- The page shows the active-account count, and the over-limit warning appears only while more than six accounts are active.
- `--recover-admin` prints the over-limit warning when it finishes with more than six active accounts, and not otherwise.

## Affected boundaries

- Authentication and authorization (new policy)
- API (new controller and list endpoint, generated frontend types)
- Application services (list query and mapping)
- Frontend (route guard, page, home link)
- Local commands (`--recover-admin` warning)

This is not an implementation checklist.

## Blocked by

- Infrastructure Slice 02 — Every API response is `no-store`, and unknown `/api` paths return 404

## Out of scope

- Status and role filters, text search, and other sort keys (Slice 03)
- `GET /api/users/{id}` and every write action (Slices 04–10)
- Disabling the create and reactivate actions at six active accounts; those actions do not exist yet
- A shared navigation menu
- Excel export and print view; the user list has none
- Unknown status, role, or sort values (Slice 03)

## Verification

- Integration tests for each authorization case above, including the demoted administrator and the `no-store` headers.
- Tests for the default filter, ordering with Serbian letters (for example `Č`, `Ć`, `Dž`, `Lj`, `Nj`) and the username tie-breaker, the 25-row page boundary (25 and 26 accounts), a page beyond the last page, pages `0` and `-1` returning `400`, the active count, the lockout flag before and after `LockoutEnd` using `MutableTimeProvider`, and the invalid-role marker.
- A `RecoverAdminCommandTests` case for the console warning with seven active accounts and none with six.
- Frontend tests with `renderApp` for the guard redirect, the administrator-only link, the columns and flags, the over-limit warning, and the `403` message.
- Run `npm run generate:api`, the backend and frontend builds, backend and frontend tests, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Roles and permissions" (`Administrator` policy and its test)
- `docs/DESIGN.md` — "User list", "User-management API", "User-management page"
- `docs/DESIGN.md` — active-account limit rules (count, recovery warning, list warning)
- `docs/DESIGN.md` — "Lists, filtering, and export" (25 rows, paged response shape)
- `docs/DESIGN.md` — "User list": a page beyond the last page returns an empty list, and a page below 1 returns `400` (confirmed by the user on 2026-11-03)
- `docs/adr/0007-no-store-for-all-api-responses.md` — `GET /api/users` carries `no-store`
- `CONTEXT.md` — **Administrator**, **Active administrator**
