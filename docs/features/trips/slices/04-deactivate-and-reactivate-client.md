# Slice 04 — Deactivate and reactivate a client

## Goal

An administrator can take a client out of use for new trips and bring it back.

## What to build

**API.** `POST /api/clients/{id}/deactivate` and `POST /api/clients/{id}/reactivate`, no body, `Administrator` policy, no version sent. The current state is checked inside the transaction: `CLIENT_ALREADY_INACTIVE` or `CLIENT_ALREADY_ACTIVE`. Success raises the version and writes `ClientDeactivated` or `ClientReactivated`. There is no reason.

Editing an inactive client is refused with `CLIENT_INACTIVE`. When a create or edit repeats an inactive client, the refusal from Slices 01 and 02 continues with `Neaktivan je. Obratite se administratoru da ga ponovo aktivira.`

**Frontend.** For an administrator, `Deaktiviraj` or `Ponovo aktiviraj` is a button right after `Izmeni` on the row and the card. Both ask for confirmation. On an inactive client `Izmeni` is blocked with a short explanation, in the form used for drivers.

## Acceptance criteria

- An `Administrator` can do both; an `Operator` and a `Viewer` get an empty `403` and do not see the button.
- The wrong state returns the matching code and changes nothing; of two simultaneous requests one succeeds.
- The confirmation asks for no reason. The audit entry records the user, the time, and the change of `IsActive`.
- A panel opened before a deactivation or reactivation gets `409` on save.
- Editing an inactive client returns `CLIENT_INACTIVE`; after reactivation it works again.
- Repeating an inactive client's name or tax number shows the message that it is inactive.
- After success or `Otkaži`, focus is on the row's status button, also when its label changed.
- The table with long values fits at 1280 px, and the card's buttons stay on one line at 360 px.

## Affected boundaries

- Application services and API
- Frontend (status action, confirmation, blocked edit)

This is not an implementation checklist.

## Blocked by

- Slice 02 — Edit a client
- Slice 03 — Filter, search, and sort the client list

## Out of scope

- Refusing an inactive client on a trip (Slices 11 and 19)

## Verification

- Integration tests for authorization, states, races, the audit entries, and the extended refusals.
- Frontend tests for the button by role and state, the confirmation, focus, and the blocked edit.
- Manual check of the two widths in a real browser.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Client and city pages" (row actions, no reason, refusals)
- `docs/DESIGN.md` — "Clients" (administrator only)
- `docs/DESIGN.md` — "Lifecycle, audit, and concurrent changes"
- `docs/DESIGN.md` — "Application look and navigation": "Single row action as a button"
