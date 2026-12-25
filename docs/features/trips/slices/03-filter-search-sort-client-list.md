# Slice 03 — Filter, search, and sort the client list

## Goal

Users can find a client by name, city, or tax number, choose active or inactive clients, and sort the list.

## What to build

**API.** `GET /api/clients` accepts `status` (`active` default, `inactive`, `all`), `search` over name, city, and tax number, `sort` (`name` default, `city`), and `page`, with the value rules and Serbian search rules of the driver list.

**Frontend.** The filter bar has the `Status` switch `Aktivni` / `Neaktivni` / `Svi`, `Sortiranje`, and `Pretraga`, with the driver page's apply rules. On a narrow screen it uses the existing shared filter box.

## Acceptance criteria

- Each filter returns exactly the matching clients, and filters combine with the search.
- `š` finds `Š`; `s` does not find `š`. A part of the tax number, as stored, finds the client.
- Clients with an equal sort value keep a stable order across pages.
- An unknown, numeric, combined, or repeated parameter value returns `400`; an empty value counts as absent.
- Choices apply at once with the text in the search field; typing alone sends no request; every change returns to page 1.
- At 860 px or less the filter box starts closed with `Filteri` and the line `Aktivni`; an applied search `petr` gives `Filteri (1)` and `Aktivni · „petr“`.

## Affected boundaries

- Application services and API (list query)
- Frontend (filter bar in the shared filter box)

This is not an implementation checklist.

## Blocked by

- Slice 01 — View the client list and add a client

## Out of scope

- Changes to the shared filter box
- Export and print (designed later for all lists)

## Verification

- Integration tests with stored inactive clients for each filter, search, sort, and `400` case.
- Frontend tests for the controls, the apply rules, and the narrow-screen box.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Client and city pages" (search, filter, sort)
- `docs/DESIGN.md` — "Vehicle and driver API" (query value rules)
- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen filter box", "List search", "Status filter", "Filter labels"
