# Slice 08 — Deactivate and reactivate a city

## Goal

An administrator can take a city out of use for new trips and bring it back.

## What to build

**API.** `POST /api/cities/{id}/deactivate` and `POST /api/cities/{id}/reactivate`, no body, `Administrator` policy, no version sent. The state is checked inside the transaction: `CITY_ALREADY_INACTIVE` or `CITY_ALREADY_ACTIVE`. Success raises the version and writes `CityDeactivated` or `CityReactivated`. There is no reason.

Editing an inactive city is refused with `CITY_INACTIVE`. A create or edit that repeats an inactive city gets the `CITY_TAKEN` message continued with `Neaktivan je. Obratite se administratoru da ga ponovo aktivira.`

**Frontend.** For an administrator, the status action is a button right after `Izmeni` on the row and the card, with a confirmation. On an inactive city `Izmeni` is blocked with a short explanation.

## Acceptance criteria

- An `Administrator` can do both; an `Operator` and a `Viewer` get an empty `403` and do not see the button.
- The wrong state returns the matching code and changes nothing; of two simultaneous requests one succeeds.
- The confirmation asks for no reason. The audit entry records the user, the time, and the change of `IsActive`.
- A panel opened before a deactivation or reactivation gets `409` on save.
- Editing an inactive city returns `CITY_INACTIVE`; after reactivation it works again.
- Repeating an inactive city shows the message that it is inactive.
- After success or `Otkaži`, focus is on the row's status button.
- The table with long values fits at 1280 px, and the card's buttons stay on one line at 360 px.

## Affected boundaries

- Application services and API
- Frontend (status action, confirmation, blocked edit)

This is not an implementation checklist.

## Blocked by

- Slice 06 — Edit a city
- Slice 07 — Filter, search, and sort the city list

## Out of scope

- Refusing an inactive city on a trip (Slices 11 and 19)

## Verification

- Integration tests for authorization, states, races, the audit entries, and the extended refusal.
- Frontend tests for the button by role and state, the confirmation, focus, and the blocked edit.
- Manual check of the two widths in a real browser.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Client and city pages" (row actions, no reason, refusals)
- `docs/DESIGN.md` — "Countries and cities"
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes"
- `docs/DESIGN.md` — "Application look and navigation": "Single row action as a button"
