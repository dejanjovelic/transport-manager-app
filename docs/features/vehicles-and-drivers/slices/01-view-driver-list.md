# Slice 01 — View the driver list

## Goal

Every signed-in user with a normal session can open `/vozaci` and see the active drivers, sorted by last name, 25 per page.

## What to build

**Data.** Add the driver record as described in `docs/DESIGN.md`: first name, last name, optional phone number and note, the `Aktivan`/`Neaktivan` state, the stored deactivation reason, time, and acting administrator, and the integer `Version` used as the optimistic-concurrency token. No driver data is seeded.

**API.** Add `GET /api/drivers`, protected by the fallback normal-session policy. In this slice it returns the default view only: active drivers, sorted by last name, then first name, then the internal identifier, using `sr-Latn-RS` collation. The page number is the query parameter `page` (default 1). The response has the agreed page shape: `items`, `page`, `pageSize` (`25`), `totalCount`, `totalPages` (`0` when nothing matches). Each item uses the agreed driver shape, except `currentVehicle`, which Slice 08 adds because a driver's vehicle is stored on the vehicle. Filtering, sorting, and paging may run in memory on the server, as for the user list.

**Frontend.**
- Add `/vozaci` inside `NormalSessionRoute`, open to every role.
- The home page shows a `Vozači` link to every role, next to the existing links.
- Columns: `Prezime i ime`, `Broj telefona`, and the `Aktivan`/`Neaktivan` state. `Napomena` is not a list column.
- The page reads the list through TanStack Query and an Axios module on the generated types, with page navigation as on `/korisnici`.

Wording that `docs/DESIGN.md` does not fix (page heading, empty-list text, state label column heading) is proposed in the implementation preview.

## Acceptance criteria

- `GET /api/drivers` returns `200` to an `Administrator`, an `Operator`, and a `Viewer` with a normal session.
- An anonymous request gets an empty `401`; a restricted session gets an empty `403`.
- By default only active drivers are returned, sorted by last name, then first name, then internal identifier, following the Serbian alphabet (for example `Č`, `Ć`, `Dž`, `Lj`, `Nj` as letters).
- Two drivers with the same first and last name keep a stable order across pages.
- Pages hold at most 25 rows. A page beyond the last returns `200` with an empty list and the total count; a page below 1 returns `400` `ValidationProblemDetails`.
- Each item contains `id`, `firstName`, `lastName`, `phoneNumber`, `note`, `isActive`, `deactivation` (`null` for an active driver), and `version`.
- The response carries `Cache-Control: no-store` and `Pragma: no-cache`.
- `/vozaci` shows the list to every role, and the `Vozači` link on the home page is visible to every role.

## Affected boundaries

- Persistence (new driver table and migration)
- API (list endpoint, generated frontend types)
- Application services (list query and mapping)
- Frontend (page, route, home link)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- The `Vozilo` column and the driver's `currentVehicle` (Slice 08)
- Filters, search, and other sort orders (Slice 14)
- Every write action (Slices 02, 03, 13, 15)
- The `Neaktivan` label tooltip; no inactive driver can exist yet (Slice 13)
- Excel export and print views (deferred feature)

## Verification

- Integration tests for each authorization case, the default filter, the sort with Serbian letters and the identifier tie-breaker for equal names, the 25/26-row page boundary, a page beyond the last, pages `0` and `-1`, the item shape, and the `no-store` headers.
- Frontend tests with `renderApp` for the route, the home link for each role, and the columns.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": driver fields; "Driver list" (columns, default sort and tie-breakers); "Vehicle and driver API" (`GET /api/drivers`, page shape, driver shape); "Vehicle and driver pages and permissions"
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes": deactivation data stored on the driver; integer version
- `docs/DESIGN.md` — "Lists, filtering, and export" (25 rows, server-side paging)
- `docs/adr/0007-no-store-for-all-api-responses.md`
- `CONTEXT.md` — **Driver**
