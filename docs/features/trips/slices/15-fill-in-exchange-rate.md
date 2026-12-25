# Slice 15 — Fill in the exchange rate and warn about an unusual one

## Goal

The user does not retype the rate of a date that already has a trip, and is warned about a probable typing mistake.

## What to build

For the entered trip date, the form asks the server for the rate of another trip with the same date. If those trips have different rates, the one most recently entered or changed is used. The form also learns the last saved rate of all trips, for the warning. Deleted trips never count.

The route and shape of the read endpoint are proposed in the implementation preview.

## Acceptance criteria

- When another trip has the same date, its rate is filled in with the text `Kurs je preuzet iz druge ture sa istim datumom.`; the user can change it without a confirmation.
- Without such a trip the field is empty and required, and no rate of another date is suggested.
- Changing the date fills in the rate for the new date, or empties the field.
- With a last saved rate of 117, typing 171 shows `Kurs se razlikuje više od 5% od poslednjeg sačuvanog. Proverite da li je tačan.`, and the trip can still be saved.
- A difference of exactly 5% shows no warning, and neither does the first trip ever.
- The last saved rate is the one most recently entered or changed. A later change of another trip field does not count.
- A rate that arrives late for a date the user has already changed is ignored.

## Affected boundaries

- Application services and API (rate lookup)
- Frontend (rate field)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Add a trip with one loading and one unloading

## Out of scope

- Downloading or checking rates of the National Bank of Serbia
- Changing the rate of other trips

## Verification

- Integration tests for same-date rates, different rates, deleted trips, and the last saved rate.
- Frontend tests for filling in, changing and emptying on a date change, and the warning limits.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Filling in the exchange rate", "Exchange-rate warning"
- `docs/adr/0008-store-exchange-rate-on-every-trip.md`
