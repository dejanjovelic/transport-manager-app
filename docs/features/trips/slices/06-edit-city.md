# Slice 06 — Edit a city

## Goal

An operator or administrator can correct a city's name, postal code, or country.

## What to build

**API.** `PUT /api/cities/{id}` with the three fields and `version` (`OperatorOrAdministrator` policy). Checks run in the agreed order: format, city exists (`404` `CITY_NOT_FOUND`), version is current (`409` `CITY_VERSION_CONFLICT` — `Grad je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`), country exists, then uniqueness. Success writes one `CityUpdated` entry with only the changed fields. An unchanged save writes nothing.

**Frontend.** `Izmeni` on the row and the card opens the side panel, with the shared handling of a conflict and an unknown outcome.

## Acceptance criteria

- An `Operator` and an `Administrator` can edit; a `Viewer` gets an empty `403` and sees no actions column.
- An edit that would repeat another city's country, postal code, and name is refused with `CITY_TAKEN`.
- Changing `11000` to `110 00` on the same city is allowed, is stored as typed, and is recorded in the audit entry.
- A stale version returns `409` and changes nothing; the panel shows the message and the reloaded values.
- An unchanged save returns `200` without a new version or audit entry.
- `EntityKey` holds the city after the change, for example `Bor (19210, Srbija)`.

## Affected boundaries

- Application services and API
- Frontend (edit panel, row and card action)

This is not an implementation checklist.

## Blocked by

- Slice 05 — View the city list and add a city

## Out of scope

- Editing an inactive city (Slice 08)
- Joining two cities (not built)

## Verification

- Integration tests for authorization, check order, uniqueness on edit, the race, the unchanged save, and the audit entry.
- Frontend tests for the action by role, the conflict, and the updated row.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Countries and cities" (editing, uniqueness)
- `docs/DESIGN.md` — "Client and city pages"
- `docs/DESIGN.md` — "Vehicle and driver planning decisions"
