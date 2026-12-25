# Slice 10 — View the trip list

## Goal

Every signed-in user can open `/ture` and see the completed trips, newest first.

## What to build

**Reference data.** Add the VAT rate. The production seed adds each missing rate among `Bez PDV-a` (0), `10%`, and `20%`, and never changes or removes an existing one.

**Data.** Add the trip and its ordered stops as the design describes: completion date, vehicle, driver, client, stops (city, loading or unloading, optional company name), route note, distance, net price, currency, VAT rate reference with the numeric rate, VAT amount and total, exchange rate with the moment it was last entered or changed, per diem, overnight stay, `Version`, and the deletion data. Used records cannot be deleted from the database.

**API.** `GET /api/trips` and `GET /api/trips/{id}` under the normal-session policy, with one trip shape for both. The default list is trips that are not deleted, newest first and, for the same date, the last entered first, 25 per page. The database leaves out deleted trips. The server calculates the amount in the other currency.

**Frontend.** `/ture`, the `Ture` entry under `Glavni meni` for every role, and the columns `Datum`, `Relacija`, `Klijent`, `Vozilo`, `Vozač`, `Cena bez PDV-a`, and `Kilometri`. On a narrow screen each trip is a card with the route as its heading. `Akcije` comes with the first action.

Edits of a client, city, driver, or vehicle mark the trip list as out of date.

## Acceptance criteria

- Starting the server twice leaves exactly three VAT rates; an existing row is not changed.
- Every role with a normal session can read trips; anonymous gets `401`, a restricted session `403`.
- Trips are ordered by date from the newest, then by the last entered; at most 25 per page; the usual page boundaries apply.
- A deleted trip is in neither reply.
- `Relacija` shows all cities in order, for example `Šabac → Novi Sad → Novi Sad`, without company names.
- The price shows EUR on the first line and RSD on the second, without VAT, in the same size and not bold, with the label `PDV 20%`. A `Bez PDV-a` trip has its own label.
- For 1.000 EUR at rate 117,1234 the RSD amount is 117.123,40; for an RSD price the EUR amount is the price divided by the trip's rate. Results are rounded to two decimals away from zero.
- A driver with a repeated name shows the number in small text under the name.
- After a client or city is renamed, old trips show the new name.
- With long values and the final columns, the table fits at 1280 px, also with room for the later `Detalji`, `Izmeni`, and `Još ▾`.

## Affected boundaries

- Persistence (VAT rate, trip, and stop tables, migration)
- Infrastructure (production seed)
- Application services and API
- Frontend (page, route, menu entry, table, cards)

This is not an implementation checklist.

## Blocked by

- Slice 01 — View the client list and add a client
- Slice 05 — View the city list and add a city
- Slice 09 — Tell apart drivers with the same name

## Out of scope

- Adding a trip (Slice 11)
- Filters, the current month, and sort choices (Slices 20 and 21); summary cards (Slice 22)
- A trip code and bulk delete (not built)

## Verification

- Seed tests, and integration tests with stored trips for authorization, order, paging, deleted trips, and both amounts.
- Frontend tests for the menu entry, columns, amounts, repeated driver names, and cards.
- Measure the table and card with the final columns and record the result.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips" (list columns, both amounts, "Trip list on the server", "Drivers with the same first and last name")
- `docs/DESIGN.md` — "VAT and currencies"
- `docs/DESIGN.md` — "Goal and scope of the first version" (seed of VAT rates)
- `docs/adr/0008-store-exchange-rate-on-every-trip.md`
- `docs/adr/0003-audit-soft-delete-and-no-purge.md`
- `docs/DESIGN.md` — "Application look and navigation": "Trip rows", "Narrow-screen list layout"
- `CONTEXT.md` — **Trip**, **Trip Stop**, **VAT Rate**
