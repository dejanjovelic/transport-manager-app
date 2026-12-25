# Slice 05 — View the city list and add a city

## Goal

Every signed-in user can open `/gradovi` and see the active cities. An operator or administrator can add a city in one of the 47 seeded countries.

## What to build

**Reference data.** Add the country (name and unique two-letter code). The production seed adds each missing country of the approved list, looked up by code, and never changes or removes an existing one.

**Data.** Add the city: country, name, postal code, active state, and `Version`. It has comparison values of the name and the postal code, calculated in one place in the code, and a unique index over country, postal code, and name. No city is seeded.

**API.** `GET /api/cities` (default view: active, sorted by name, 25 per page), `GET /api/cities/{id}`, `POST /api/cities` (`OperatorOrAdministrator` policy), and a read endpoint for all countries. A repeated city is refused with `CITY_TAKEN` — `Grad Bor (19210, Srbija) već postoji.` A create writes `CityCreated` with `EntityKey` such as `Bor (19210, Srbija)`.

**Frontend.** `/gradovi`, the `Gradovi` entry in the `Šifarnici` group, the columns `Naziv`, `Poštanski broj`, `Država`, and status, the cards, and the `Novi grad` side panel with Serbia selected in advance. If Slice 01 is not done yet, this slice adds the menu group.

## Acceptance criteria

- Starting the server twice leaves exactly the 47 approved countries; an existing country row is not changed.
- Every role with a normal session can read cities and countries; anonymous gets `401`, a restricted session `403`.
- The default list is active cities sorted by name in the Serbian alphabet, stable across pages, at most 25 per page.
- An `Operator` and an `Administrator` can create; a `Viewer` gets an empty `403` and does not see `Novi grad`.
- Name is at most 100 characters; the postal code at most 12, with only letters, digits, spaces, and `-`. All fields are required, and an unknown country is refused.
- With `Bor`, `19210`, Srbija saved, `bor` with `19 210` or `19-210` in Srbija is refused.
- The same name with another postal code, the same postal code with another name, and the same name and code in another country are accepted.
- A postal code entered as `110 00` is stored and shown as `110 00`.
- Of two simultaneous creates of one city, one succeeds and the other gets `CITY_TAKEN`, not `500`.
- The panel opens with Serbia selected, and the user can change it.

## Affected boundaries

- Persistence (country and city tables, unique index, migration)
- Infrastructure (production seed)
- Application services and API
- Frontend (page, route, menu entry, create panel)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Edit (Slice 06); search, filters, and other sort orders (Slice 07); deactivation (Slice 08)
- A page for countries (not built)
- Checking whether a postal code belongs to a country

## Verification

- Seed tests for two starts and for a kept row.
- Integration tests for authorization, limits, the uniqueness rule with separators and Serbian letters, the race, and the audit entry.
- Frontend tests for the menu entry, the table and cards, and the panel with the selected country.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Countries and cities"
- `docs/DESIGN.md` — "Clients": "Comparison values"
- `docs/DESIGN.md` — "Client and city pages"
- `docs/DESIGN.md` — "Goal and scope of the first version" (seed of countries)
- `docs/DESIGN.md` — "Trips": "Audit entries of trips, clients, and cities"
- `CONTEXT.md` — **City**, **Country**
