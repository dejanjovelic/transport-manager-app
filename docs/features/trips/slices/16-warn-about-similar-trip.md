# Slice 16 — Warn about a similar trip when adding one

## Goal

A user who enters the same trip twice sees the existing one before anything is saved.

## What to build

**API.** While creating a trip, the server looks inside the transaction for trips that are not deleted and have the same date, vehicle, and client. If there are any and the request does not say that the user confirmed, nothing is saved. The refusal has the code `SIMILAR_TRIP_EXISTS` (`400`), the message `Već postoji slična tura za isti datum, vozilo i klijenta.`, and every similar trip with its route, driver, and price. This check runs last. The current error reply has only a code and a message, so the shape that carries the trips is proposed in the implementation preview.

**Frontend.** The warning is a centred dialog over the form with `Sačuvaj ipak` and `Nazad na unos`.

## Acceptance criteria

- The first save of a similar trip saves nothing and shows all similar trips with route, driver, and price.
- `Sačuvaj ipak` saves the trip once.
- `Nazad na unos` returns to the form with everything entered still there.
- Different stops do not prevent the warning; a different date, vehicle, or client does.
- A deleted trip does not count.
- When two users save the same new trip at the same moment, the second one gets the warning.
- Other errors are reported before this warning.
- If the confirmed save fails for another reason, the form shows that error and keeps its input.

## Affected boundaries

- Application services and API (create check)
- Frontend (warning over the trip form)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Add a trip with one loading and one unloading

## Out of scope

- A warning on edit (never)
- The warning on `Vrati` (Slice 26)

## Verification

- Integration tests for each compared field, deleted trips, several similar trips, the confirmation, the race, and the check order.
- Frontend tests for both buttons, kept input, and focus.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Similar-trip warning"
- `docs/DESIGN.md` — "Vehicle and driver error codes" (use of `400` and `409`)
