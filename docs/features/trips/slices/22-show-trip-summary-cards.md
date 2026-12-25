# Slice 22 — Show totals of the filtered trips

## Goal

Users see the revenue, the number of trips, the kilometers, and the per diems of all trips that match the filters.

## What to build

The trip page shows four cards: revenue without VAT (EUR, and under it RSD), the number of trips, `Kilometri`, and per diems with overnight stays in RSD. The server calculates them from every trip that matches the active filters, on all pages, after the route search.

How the totals travel in the API, the card labels, and their look are proposed in the implementation preview.

## Acceptance criteria

- The totals cover all matching trips, for example 30 trips on two pages, and do not change with the page or the sort.
- Each revenue total is the sum of the trips' own rounded amounts in that currency; no rate is applied to a total.
- The amounts in the list add up to the card when all trips are on one page.
- `Kilometri` shows one decimal place.
- Every filter and the route search change the cards together with the list.
- Deleted trips do not count.
- With no matching trips the cards show zeros.
- After a trip is created or edited, the cards show the new totals at once.
- Every role sees the cards. On a narrow screen they do not make the page scroll sideways.

## Affected boundaries

- Application services and API (totals)
- Frontend (summary cards)

This is not an implementation checklist.

## Blocked by

- Slice 21 — Filter, search, and sort the trip list

## Out of scope

- Profit, expenses, and totals on other pages
- Hiding the cards for deleted trips (Slice 25)

## Verification

- Integration tests for several pages, mixed currencies and rates, rounding, filters, search, deleted trips, and an empty result.
- Frontend tests for the values and their formats and for the refresh after a save.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips" (summary cards, "Trip list on the server", "Trip list after a change")
- `docs/adr/0008-store-exchange-rate-on-every-trip.md`
