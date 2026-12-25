# Slice 02 — Edit a client

## Goal

An operator or administrator can correct a client's name, tax number, or city.

## What to build

**API.** `PUT /api/clients/{id}` with the three fields and `version` (`OperatorOrAdministrator` policy). Checks run in the agreed order: format, client exists (`404` `CLIENT_NOT_FOUND`), version is current (`409` `CLIENT_VERSION_CONFLICT` — `Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`), then uniqueness. Success raises the version by 1 and writes one `ClientUpdated` entry with only the changed fields. An unchanged save writes nothing.

**Frontend.** `Izmeni` on the row and the card opens the side panel. The shared handling of a version conflict and of an unknown outcome applies.

## Acceptance criteria

- An `Operator` and an `Administrator` can edit; a `Viewer` gets an empty `403` and sees no actions column.
- Changing the name or tax number also changes its comparison value: the old value becomes free for another client and the new one is refused for another client.
- Changing only the letter case of the client's own name is allowed.
- A stale version returns `409`, changes nothing, and the panel shows the message and the reloaded values.
- An unchanged save returns `200` without a new version or audit entry.
- After a rename, `EntityKey` is the new name and the old name is in `Changes`.
- After success the row or card shows the new data.

## Affected boundaries

- Application services and API
- Frontend (edit panel, row and card action)

This is not an implementation checklist.

## Blocked by

- Slice 01 — View the client list and add a client

## Out of scope

- Editing an inactive client (Slice 04)
- Checking whether a changed tax number means a new company; this is a rule for users

## Verification

- Integration tests for authorization, check order, both uniqueness rules on edit, the race, the unchanged save, and the audit entry.
- Frontend tests for the action by role, the conflict, and the updated row.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Clients" (editing, tax-number correction)
- `docs/DESIGN.md` — "Client and city pages"
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (version conflict, unchanged save, unknown outcome)
- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists"
