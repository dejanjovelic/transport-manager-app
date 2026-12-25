# Slice 19 — Edit a trip

## Goal

An operator or administrator can correct any data of a trip.

## What to build

**API.** `PUT /api/trips/{id}` with the whole trip and `version` (`OperatorOrAdministrator` policy). It has the checks of a new trip, plus `404` `TRIP_NOT_FOUND` and `409` `TRIP_VERSION_CONFLICT` — `Tura je u međuvremenu izmenjena. Učitajte ponovo i ponovite izmenu.` There is no similar-trip check. The numeric VAT rate of the trip changes only when another rate is chosen. The moment of the rate changes only when the exchange rate changes. Success writes one `TripUpdated` entry with only the changed fields; a change of any stop records the whole old and new list. An unchanged save writes nothing.

**Inactive values.** The trip may keep an inactive client, city, or VAT rate it already has; a newly chosen one must be active. For the driver and vehicle, the rule of Slice 14 is checked on every save.

**Frontend.** `Izmeni`, next to `Detalji`, opens the same form with the trip's data, including the stop editor, the search fields, the rate behaviour, and adding a client or city. Inactive values are marked. Choosing a vehicle never fills in a driver here. After success the list is read again at once.

**Rate warning.** The 5% warning of Slice 15 compares the new rate with the last rate saved on another trip, never with the trip's own old rate. It appears only after the user changes the rate.

## Acceptance criteria

- An `Operator` and an `Administrator` can edit; a `Viewer` gets an empty `403` and sees no `Izmeni`.
- A trip with an inactive client, city, and VAT rate can be saved with another price; the values stay and are marked as inactive in the form.
- Choosing another inactive client or city is refused. An inactive city the trip already has may move to another stop.
- Moving the date past the deactivation of the trip's own driver or vehicle is refused, although only the date changed.
- Opening the form keeps the trip's own rate. Changing the date fills in the rate of another trip with the new date, never of this trip, or empties the field.
- Editing only the note does not make the trip's rate the last saved rate.
- With 171 on the last entered trip and 117 as the last rate saved on another trip, correcting 171 to 117 shows no warning. Changing the rate to 150 shows the warning, and the trip can still be saved.
- Opening a trip whose old rate differs by more than 5% from the last rate saved on another trip shows no warning, and neither does changing only another field, such as the note.
- When no other trip exists, changing the rate shows no warning.
- A stale version returns `409` and changes nothing; the form shows the message and the reloaded trip.
- An unchanged save returns `200` without a new version or audit entry.
- The audit entry holds only the changed fields, and `EntityKey` holds the date, plate, and client after the change.
- Editing shows no similar-trip warning.
- After success the changed trip is at its right place in the list.

## Affected boundaries

- Application services and API (update)
- Persistence (stops, audit entry)
- Frontend (edit form, row and card action)

This is not an implementation checklist.

## Blocked by

- Slice 13 — Add, remove, and reorder the stops of a trip
- Slice 14 — Choose an inactive driver or vehicle for an earlier trip
- Slice 15 — Fill in the exchange rate and warn about an unusual one
- Slice 17 — Add a client or city from the trip form

## Out of scope

- Editing a deleted trip (Slice 24)
- The similar-trip warning (never on edit)

## Verification

- Integration tests for authorization, check order, each kept and newly chosen inactive value, the date move, the rate moment, the last rate of another trip, the unchanged save, and the audit entry with stops.
- Frontend tests for loaded values, inactive marks, the rate, the rate warning after a change and its absence when the form opens, the conflict, and no filled-in driver.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Inactive values on a trip", "Filling in the exchange rate", "Exchange-rate warning", "Trip refusals", "Trip list after a change", "Audit entries of trips, clients, and cities"
- `docs/DESIGN.md` — "VAT and currencies" (historical records)
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (version conflict, unchanged save)
- `docs/DESIGN.md` — "Application look and navigation": "Trip rows"
