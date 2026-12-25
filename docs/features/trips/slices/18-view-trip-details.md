# Slice 18 — View all data of a trip

## Goal

Every signed-in user can open `Detalji` and read everything about one trip.

## What to build

`Detalji` is a visible button in `Akcije` on the row and on the card, for every role. It opens a read-only side panel with the date, client, vehicle, driver, stops in order with type and company, `Napomena`, `Kilometri`, the price, the agreed currency in words, the VAT rate, the VAT amount, the total with VAT, the exchange rate, `Dnevnica`, and `Noćenje`.

The order and labels that the design does not fix are proposed in the implementation preview.

## Acceptance criteria

- An `Administrator`, an `Operator`, and a `Viewer` see `Detalji` and can open it.
- The panel shows all listed data, for example `Dogovoreno u: RSD`.
- A stop without a company shows only the city, and an empty note follows the shared empty-value rule.
- A driver with a repeated name shows the number.
- The note keeps its line breaks, and long content scrolls inside the panel.
- The panel has no field that can be changed. Closing it returns focus to `Detalji`.

## Affected boundaries

- Frontend (details panel, row and card action)

This is not an implementation checklist.

## Blocked by

- Slice 10 — View the trip list

## Out of scope

- Deletion data (Slice 25)
- Profit of a single trip (not in the first version)

## Verification

- Frontend tests for every role, all data, empty values, and focus, on a row and a card.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Trip details", agreed currency
- `docs/DESIGN.md` — "Application look and navigation": "Trip rows", "Side panel for create and edit forms", "Empty values"
