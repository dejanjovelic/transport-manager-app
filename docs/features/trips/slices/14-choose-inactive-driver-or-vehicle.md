# Slice 14 — Choose an inactive driver or vehicle for an earlier trip

## Goal

A user can enter a late trip of a driver or vehicle that was still active on the trip date.

## What to build

An inactive driver or vehicle is allowed when the trip's completion date is on or before its date of deactivation. That date is the server's local calendar date of the stored moment, never the browser's.

The API replaces the refusal of Slice 11 with this rule. In the form, the choices offer such drivers and vehicles for the entered date and mark them as inactive. How the choices behave before a date is entered is proposed in the implementation preview.

## Acceptance criteria

- For a driver deactivated on 24.12.2026., trips of 03.12.2026. and 24.12.2026. are accepted.
- A trip of 25.12.2026. is refused with `Vozač Petrović Marko je deaktiviran 24.12.2026. i ne može se izabrati za turu posle tog datuma.`; a vehicle gets the same form of message.
- A deactivation shortly after local midnight counts for the new local day, although the UTC date is still the previous one.
- The choices mark an inactive driver or vehicle as inactive.
- When the date is changed so that the chosen driver or vehicle is no longer allowed, the save is refused with the message and the form keeps everything entered.
- An inactive client, city, or VAT rate is still refused for every date.

## Affected boundaries

- Application services and API (rule and choices)
- Frontend (trip form)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Add a trip with one loading and one unloading

## Out of scope

- Keeping inactive values when editing (Slice 19)
- The rules for assigning drivers to vehicles

## Verification

- Integration tests for the day before, the same day, the day after, and the local-midnight case, for a driver and a vehicle.
- Frontend tests for the marked choices and the refusal.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Inactive values on a trip", "Trip refusals"
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes"
- `docs/adr/0003-audit-soft-delete-and-no-purge.md` (exception of 2026-12-25)
