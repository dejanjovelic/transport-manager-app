# Slice 17 — Add a client or city from the trip form

## Goal

A user who is entering a trip can add a missing client or city without losing what is already entered.

## What to build

Next to the client field and each city field, an action opens a small centred dialog over the trip form, with the same fields, checks, and messages as `Novi klijent` and `Novi grad`. It uses the existing create endpoints. After saving, the new record is chosen in the field from which the dialog was opened.

The labels of the actions are proposed in the implementation preview.

## Acceptance criteria

- After a client is added, it is chosen in the trip, and every other entered value is unchanged.
- After a city is added from the second stop, it is chosen in that stop only and is offered in the others.
- Serbia is selected in advance for a new city.
- A refusal, for example for a repeated name, is shown in the small dialog, and the trip form stays as it was.
- `Otkaži` and Escape close only the small dialog, and focus returns to the trip form.
- The new record is in the client or city list the next time it is opened.
- Saving the small dialog never saves the trip.

## Affected boundaries

- Frontend (trip form, small dialogs)

This is not an implementation checklist.

## Blocked by

- Slice 12 — Type to find a client and a city in the trip form

## Out of scope

- Editing a client or city from the trip form
- Changes to the create rules

## Verification

- Frontend tests for both dialogs: the chosen record, kept input, refusals, Escape, and focus.
- Manual check on a phone.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Trips" (adding a client and a city from the trip form)
- `docs/DESIGN.md` — "Client and city pages"
- `docs/DESIGN.md` — "Application look and navigation": "Centred dialogs"
