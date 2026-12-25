# Slice 12 — Type to find a client and a city in the trip form

## Goal

In the trip form, a user types a few letters to find the client or the city of a stop, instead of scrolling through a long dropdown.

## What to build

Replace the client dropdown and every city dropdown in the trip form with one shared search field, written in the project without a new library.
- Client: the choices show name and city; the text is searched in name, city, and tax number.
- City: the choices show name, postal code, and country, so that places with the same name can be told apart. The searched fields are proposed in the implementation preview.
- The Serbian search rules of the lists apply.

If Slice 13 is already done, this covers the stops it added. Otherwise Slice 13 adds its stops with this field. Keyboard details and the text for no result are proposed in the implementation preview.

## Acceptance criteria

- Typing a part of the client's name, city, or tax number offers the matching clients.
- `š` finds `Š`; `s` does not find `š`.
- Two cities named Bor with different postal codes can be told apart.
- Only a chosen record counts: typed text without a choice gives the required-field message, never a guess.
- The field works with the keyboard alone and with a tap, and a screen reader announces its label, the choices, and the chosen value.
- Escape with open choices closes only the choices, not the panel.
- The choices are never cut off by the panel and stay inside the screen at 320 px.
- Vehicle and driver stay ordinary dropdowns.

## Affected boundaries

- Frontend (shared search field, trip form)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Add a trip with one loading and one unloading

## Out of scope

- The client filter on the trip page (Slice 21)
- Adding a new client or city (Slice 17)

## Verification

- Component tests for search, choice, keyboard, Escape, and unchosen text; trip form tests for saving the chosen client and cities.
- Manual check on a phone and with a screen reader.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Choosing a client and a city"
- `docs/DESIGN.md` — "Clients" (client choice)
- `docs/DESIGN.md` — "Countries and cities" (city choice)
