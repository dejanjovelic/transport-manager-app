# Slice 14 — Filter, search, and sort the driver list

## Goal

Users can narrow and order the driver list by lifecycle state and assignment, find drivers by name, phone, or vehicle plate, and sort them three ways.

## What to build

**API.** `GET /api/drivers` accepts:
- `status`: `active` (default), `inactive`, `all`;
- `assignment`: `all` (default), `assigned`, `unassigned`;
- `search`: trimmed, blank means no search; case-insensitive substring across first name, last name, phone number, and the assigned vehicle's plate, using `sr-Latn-RS` uppercasing without ignoring diacritics. For the phone, spaces, slashes, and hyphens are removed from both the stored number and the search text before comparing; when nothing remains of the search text, the phone is not matched. The stored and displayed number keeps its entered form;
- `sort`: `lastName` (default), `firstName`, `vehiclePlate` (drivers without a vehicle after all with one), always ascending; ties broken by last name, first name, and identifier;
- `page`.

Values follow the same acceptance rules as the vehicle list: listed names in any case; unknown, numeric, combined, or repeated filter or sort values return `400`; empty counts as absent.

**Frontend.** Controls on `/vozaci`: lifecycle `Aktivni` / `Neaktivni` / `Svi`; assignment `Svi` / `Sa vozilom` / `Bez vozila`; search with `Pretraži`; sort choice; with the same apply rules as `/vozila`.

## Acceptance criteria

- `status` and `assignment` filters return exactly the matching drivers and combine.
- `0641234` and `064-1234` both find `064 123 4567` and `064/123-4567`; the list still shows the number as entered; a search of only `-` or `/` does not match phones.
- `253` finds the driver of `BG 253-KL`; `š` finds `Š`; `s` does not find `š`.
- `vehiclePlate` puts drivers without a vehicle last; two drivers with the same name keep a stable order.
- Every invalid parameter case returns `400`; an empty value is treated as absent.
- On `/vozaci` an inactive driver found through `Neaktivni` shows the `Neaktivan` tooltip; the controls follow the apply rules and return to page 1.

## Affected boundaries

- API (query parameters, generated types)
- Application services (filtering, search including phone normalization, sorting)
- Frontend (list controls)

This is not an implementation checklist.

## Blocked by

- Slice 08 — Assign or remove a vehicle's driver (assignment filter, plate search and sort)
- Slice 13 — Deactivate a driver (inactive drivers to filter)

## Out of scope

- An assignment action on the driver list (never)
- Export and print (deferred)

## Verification

- Integration tests for each filter and combination, each search rule including the phone separators and the empty-after-removal case, each sort with its tie-breakers, and every `400` case.
- Frontend tests for the controls and their apply rules.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Driver list" (filters, search with phone rule, sort and tie-breakers)
- `docs/DESIGN.md` — "Vehicle and driver API" (`GET /api/drivers` parameters and value rules)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (list controls)
