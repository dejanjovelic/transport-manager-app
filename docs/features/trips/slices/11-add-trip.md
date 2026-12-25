# Slice 11 — Add a trip with one loading and one unloading

## Goal

An operator or administrator can enter a completed trip and see it in the list.

## What to build

**API.** `POST /api/trips` (`OperatorOrAdministrator` policy). It accepts the whole trip, already with 2 to 20 stops under the order rule. The server calculates the VAT amount, the total, and the other currency, stores the moment the rate was entered, and writes one `TripCreated` audit entry with `EntityKey` such as `2026-12-03 BG 253-KL Metalac`.

Checks: format and limits with the messages in the design; every chosen record exists (`404`); then client, cities, VAT rate, vehicle, and driver are active (`400`). Until Slice 14, an inactive vehicle or driver is refused for every date.

**Frontend.** `Nova tura` opens the side panel with `Datum`, vehicle, driver, client, one loading and one unloading (city and company name), `Napomena`, `Kilometri`, price, currency, VAT rate, exchange rate, `Dnevnica`, and `Noćenje`. The form shows the VAT amount and the total with VAT.
- Vehicle, driver, client, city, and VAT rate are ordinary dropdowns with active records only, from read endpoints without paging. Client shows name and city; city shows name, postal code, and country; driver shows the name, the number for a repeated name, and the assigned vehicle's plate and phone number if they exist.
- Choosing a vehicle fills in its current driver by the "Filling in the driver" rule.
- After success, the list is read again at once.

Routes of the choice endpoints and texts that the design does not fix are proposed in the implementation preview.

## Acceptance criteria

- An `Operator` and an `Administrator` can create; a `Viewer` gets an empty `403` and does not see `Nova tura`.
- Every limit in "Trip field limits and messages" is enforced by the API with its message, including both price limits, and is repeated in the form.
- Today by the server's date is accepted and tomorrow is refused.
- Fewer than 2 or more than 20 stops, a first stop that is not a loading, or a last stop that is not an unloading is refused with its message.
- Currency and VAT rate have no starting value. An empty `Dnevnica` is refused and `0` is accepted; an empty `Noćenje` is saved as `0`.
- An RSD trip also needs an exchange rate.
- A net price of 100,25 with 10% gives VAT 10,03 and a total of 110,28.
- An inactive client gives `Klijent Metalac je neaktivan i ne može se izabrati.`, and an inactive city the same form.
- Choosing `BG 253-KL` fills in its driver when the field is empty. Changing the vehicle replaces a filled-in driver, or empties the field when the new vehicle has none. A driver the user chose stays.
- A create writes the trip, its stops, and one `TripCreated` entry together, or nothing.
- After success the new trip is in the list without a manual reload, and a pop-up confirms it.

## Affected boundaries

- Persistence
- Application services and API (create, choices)
- Frontend (trip form)

This is not an implementation checklist.

## Blocked by

- Slice 04 — Deactivate and reactivate a client
- Slice 08 — Deactivate and reactivate a city
- Slice 10 — View the trip list

## Out of scope

- Typing to search for a client or city (Slice 12); more stops in the form (Slice 13)
- Inactive driver or vehicle on an earlier trip (Slice 14)
- Filling in the rate and the rate warning (Slice 15); the similar-trip warning (Slice 16); adding a client or city from the form (Slice 17)
- Adding the distance to the vehicle mileage (Slice 23)

## Verification

- Integration tests for authorization, every limit, stop rules, inactive and unknown records, rounding, and the audit entry.
- Frontend tests for the required choices, the calculated amounts, every case of the filled-in driver, and the list after success.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips" (field limits and messages, refusals, stops, price, exchange rate, "Trip list after a change", "Audit entries of trips, clients, and cities")
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": "Filling in the driver"
- `docs/DESIGN.md` — "VAT and currencies"
- `docs/adr/0008-store-exchange-rate-on-every-trip.md`
- `docs/DESIGN.md` — "Application look and navigation": "Side panel for create and edit forms", "Date field"
