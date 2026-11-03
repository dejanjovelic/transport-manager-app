# Slice 03 — Filter, search, and sort the user list

## Goal

An administrator can find any account in the user list by status, role, or name, and order the list the way they need.

## What to build

Extend `GET /api/users` and the `/korisnici` page with the remaining list controls:

- a status filter with `Aktivni` (the default), `Neaktivni`, and `Svi`;
- a role filter;
- one text search across username, first name, and last name;
- sorting by last name (the default), first name, or username, with username always the final tie-breaker so paging stays stable.

Filters, search, sort, and page are query parameters. Search and sorting use `sr-Latn-RS` comparison, because SQLite compares case-insensitively only for ASCII. Search is case-insensitive for Serbian letters (`š` finds `Š`) but does not ignore diacritics (`s` does not find `š`). Sorting follows the Serbian alphabet, including `dž`, `lj`, and `nj` as letters. Filtering, sorting, and paging stay in memory on the server, and pagination stays at 25 rows.

The active-account count in the response stays independent of the filters.

An account with `Neispravna uloga` (no role or several roles) is not shown under any role filter, only when no role filter is applied. An unknown status, role, or sort value returns `400` as the framework's `ValidationProblemDetails`.

## Acceptance criteria

- The status filter returns only active, only inactive, or all accounts; the default is active.
- The role filter includes every account whose only role is the selected role. Accounts with a different role, no role, or several roles are excluded.
- With no role filter, accounts with `Neispravna uloga` are listed like any other account (subject to the status filter and search).
- An unknown status, role, or sort value returns `400` `ValidationProblemDetails` and no list.
- Search matches a substring of username, first name, or last name; `š` finds `Š`, and `s` does not find `š`.
- Sorting by last name, first name, or username follows the Serbian alphabet, including `dž`, `lj`, and `nj`, and always ends with username as the tie-breaker.
- Totals and page counts reflect the filtered result, while the active-account count does not change with the filters.
- The page offers the status filter with `Aktivni`, `Neaktivni`, and `Svi`, the role filter, the search field, and the sort choice. Changing them updates the list through the API.
- Inactive accounts shown by `Neaktivni` or `Svi` are visibly marked as inactive.

## Affected boundaries

- API (query parameters of `GET /api/users`, generated frontend types)
- Application services (filtering, search, ordering)
- Frontend (list controls)

This is not an implementation checklist.

## Blocked by

- Slice 02 — Administrator views the active user list

## Out of scope

- Ignoring diacritics in search
- Search by email or phone
- Any write action
- Persisting filter choices across visits or in the URL. `docs/DESIGN.md` does not establish it, and the implementation does not add it
- A dedicated filter for accounts with `Neispravna uloga`

## Verification

- Service or integration tests for each filter value, the role filter (including that accounts with no role or several roles appear only without a role filter), unknown status, role, and sort values returning `400`, search with Serbian letters (`š`/`Š` match, `s`/`š` do not), each sort key with `č ć dž đ lj nj š ž` and the tie-breaker, and the independent active count.
- Frontend tests for the controls and the resulting requests.
- Run `npm run generate:api`, the backend and frontend builds, the tests, and `npm run lint`.
- Note for deployment verification (not run here): the server computer must run .NET in ICU mode.

## Source decisions

- `docs/DESIGN.md` — "User list" (filters, search, sorting, `sr-Latn-RS`, in-memory paging, ICU)
- `docs/DESIGN.md` — "User list": `Neispravna uloga` under role filters and `400` for unknown filter or sort values (confirmed by the user on 2026-11-03)
- `docs/DESIGN.md` — "Lists, filtering, and export"
