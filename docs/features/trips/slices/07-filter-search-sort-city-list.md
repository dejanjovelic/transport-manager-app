# Slice 07 — Filter, search, and sort the city list

## Goal

Users can find a city by name or postal code, choose a country and the status, and sort the list.

## What to build

**API.** `GET /api/cities` accepts `status` (`active` default, `inactive`, `all`), one country, `search` over name and postal code, `sort` (`name` default, `country`), and `page`, with the value rules and Serbian search rules of the driver list.

**Frontend.** The `Status` switch, the `Država` dropdown, `Sortiranje`, and `Pretraga`, with the driver page's apply rules, in the existing shared filter box on a narrow screen.

## Acceptance criteria

- Each filter returns exactly the matching cities, and filters combine with the search.
- `š` finds `Š`; `s` does not find `š`. A part of the postal code, as stored, finds the city.
- Sorting by country follows the Serbian alphabet, and cities with an equal sort value keep a stable order.
- Invalid parameter values return `400`; an empty value counts as absent.
- Choices apply at once with the text in the search field; typing alone sends no request; every change returns to page 1.
- On a narrow screen, choosing Srbija gives `Filteri (1)` and the line `Aktivni · Srbija`.

## Affected boundaries

- Application services and API (list query)
- Frontend (filter bar in the shared filter box)

This is not an implementation checklist.

## Blocked by

- Slice 05 — View the city list and add a city

## Out of scope

- Changes to the shared filter box
- Export and print

## Verification

- Integration tests with stored inactive cities for each filter, search, sort, and `400` case.
- Frontend tests for the controls, the apply rules, and the narrow-screen box.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Client and city pages" (search, filters, sort)
- `docs/DESIGN.md` — "Vehicle and driver API" (query value rules)
- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen filter box", "List search", "Status filter", "Filter labels"
