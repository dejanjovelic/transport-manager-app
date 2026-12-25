# Slice 09 — Tell apart drivers with the same name

## Goal

When two drivers have the same first and last name, users see each driver's number, for example `vozač br. 12`, on the existing driver page and driver choices.

## What to build

The server tells for each driver whether the name is repeated; inactive drivers count too. The number is the driver's existing identifier.

It is shown with the name on `/vozaci` (table and card) and in the driver choice of `Dodeli vozača` and `Novo vozilo`. A driver with a unique name is shown as today.

## Acceptance criteria

- With two drivers named Petrović Marko, both show their own number in all three places; a driver with a unique name shows none.
- An active driver shows the number also when the only other driver with that name is inactive.
- The repeated name is recognized across all drivers, not only those on the current page or in the current filter.
- After a create or rename makes a name repeated or unique, the numbers are right the next time the list or choice is read.
- The driver table still fits at 1280 px, and sorting, search, and paging do not change.

## Affected boundaries

- Application services and API (driver shape)
- Frontend (driver page and the two driver choices)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Trip screens (Slices 10, 11, 18, and 21)
- Making names unique

## Verification

- Integration tests for repeated names with active and inactive drivers and across pages.
- Frontend tests for the three places, with and without a repeated name.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Drivers with the same first and last name"
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": "Driver list", "Driver picker"
