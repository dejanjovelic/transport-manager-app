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

**Frontend.** The shared filter bar on `/vozaci`, every control with a visible label above it:
- `Status`: the shared three-button switch `Aktivni` / `Neaktivni` / `Svi`, with the switch's behavior from the user list (immediate apply with the current search text, page 1, no request on the selected button, no previous list under a newly selected button).
- `Vozilo`: a dropdown `Svi` / `Sa vozilom` / `Bez vozila`.
- `Sortiranje`: a dropdown with the three sort orders as plain option texts.
- `Pretraga`: the shared search field with the magnifier icon, `enterKeyHint="search"`, and the compact `Pretraži` button.

The apply rules are those of `/vozila`. Sort-option texts that `docs/DESIGN.md` does not fix are proposed in the implementation preview, with no prefixes.

## Acceptance criteria

- `status` and `assignment` filters return exactly the matching drivers and combine.
- `0641234` and `064-1234` both find `064 123 4567` and `064/123-4567`; the list still shows the number as entered; a search of only `-` or `/` does not match phones.
- `253` finds the driver of `BG 253-KL`; `š` finds `Š`; `s` does not find `š`.
- `vehiclePlate` puts drivers without a vehicle last; two drivers with the same name keep a stable order.
- Every invalid parameter case returns `400`; an empty value is treated as absent.
- On `/vozaci` the switch shows `Aktivni` selected by default; every control has its visible label; an inactive driver found through `Neaktivni` shows the `Neaktivan` tooltip; the controls follow the apply rules and return to page 1.
- The filters work identically with the table and with the narrow-screen cards.

## Affected boundaries

- API (query parameters, generated types)
- Application services (filtering, search including phone normalization, sorting)
- Frontend (filter bar on `/vozaci`)

This is not an implementation checklist.

## Blocked by

- Slice 08 — Assign or remove a vehicle's driver (assignment filter, plate search and sort)
- Slice 13 — Deactivate a driver (inactive drivers to filter)
- UI restyle Slice 03 — Show the user list in the new look (shared filter bar, status switch, and search field)

## Out of scope

- An assignment action on the driver list (never)
- Export and print (deferred)

## Verification

- Integration tests for each filter and combination, each search rule including the phone separators and the empty-after-removal case, each sort with its tie-breakers, and every `400` case.
- Frontend tests for the controls, their labels, the switch behavior, and the apply rules.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Driver list" (filters, search with phone rule, sort and tie-breakers)
- `docs/DESIGN.md` — "Vehicle and driver API" (`GET /api/drivers` parameters and value rules)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (list controls)
- `docs/DESIGN.md` — "Application look and navigation": "List search", "Status filter", "Filter labels"
