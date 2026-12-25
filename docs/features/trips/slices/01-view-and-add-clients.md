# Slice 01 — View the client list and add a client

## Goal

Every signed-in user can open `/klijenti` and see the active clients. An operator or administrator can add a client.

## What to build

**Data.** Add the client: name, tax number, city (free text), the active state, and the integer `Version`. It also has the comparison values of the name and the tax number, each with a unique index, calculated in one place in the code. No client is seeded.

**API.** `GET /api/clients` returns the default view: active clients sorted by name in the Serbian alphabet, 25 per page, in the agreed page shape. `GET /api/clients/{id}` returns one client. `POST /api/clients` creates one (`OperatorOrAdministrator` policy, anti-forgery header) and writes one `ClientCreated` audit entry in the same transaction, with the client's name as `EntityKey`.

Rejections: field errors for the three required fields; `CLIENT_NAME_TAKEN` — `Klijent Metalac već postoji.`; `CLIENT_TAX_NUMBER_TAKEN` — `Klijent sa PIB-om 100123456 već postoji: Metalac.` The messages show the data of the existing client.

**Frontend.** Add `/klijenti` inside `NormalSessionRoute` and the `Klijenti` entry in the new side-menu group `Šifarnici`, below `Glavni meni`, for every role. The page has the columns `Naziv`, `Grad`, `PIB`, and status, as a table and as narrow-screen cards with the name as the heading. `Novi klijent` opens the side panel.

Texts that the design does not fix (empty list, field errors, success pop-up) are proposed in the implementation preview.

## Acceptance criteria

- `GET /api/clients` returns `200` to every role with a normal session; anonymous gets `401` and a restricted session `403`, both empty.
- Only active clients are returned by default, sorted by name in the Serbian alphabet with a stable order across pages; at most 25 per page; a page beyond the last returns an empty list with the total; a page below 1 returns `400`.
- An `Operator` and an `Administrator` can create a client; a `Viewer` gets an empty `403` and does not see `Novi klijent`.
- Name is at most 200 characters, city at most 100, and the tax number 2 to 30 characters with only letters, digits, spaces, `-`, `.`, and `/`, and at least one digit. `ATU12345678` is accepted. Anything else is a field error and nothing is saved.
- With `Šabac Trans` saved, `šabac  trans` is refused, and `Šabac Trans doo` is accepted.
- With tax number `100-123.456` saved, `100123456` and `100/123 456` are refused.
- Of two simultaneous creates with the same name or tax number, one succeeds and the other gets the matching code, not `500`.
- A successful create writes one `ClientCreated` entry; a rejected one writes none.
- The `Šifarnici` group with `Klijenti` is visible to every role and opens the page.
- On a narrow screen the cards are shown and no table is in the DOM.

## Affected boundaries

- Persistence (client table, unique indexes, migration)
- Application services and API
- Frontend (page, route, side-menu group, create panel)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Edit (Slice 02); search, filters, and other sort orders (Slice 03)
- Deactivation, and the text about an inactive existing client (Slice 04)
- Address, contact person, phone, and email (not in the first version)

## Verification

- Integration tests for authorization, limits, both uniqueness rules with Serbian letters and separators, the race, the audit entry, and paging.
- Frontend tests for the menu group, the table and cards, the panel, and the button by role.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Clients" (fields, uniqueness, "Comparison values")
- `docs/DESIGN.md` — "Client and city pages" (columns, limits, refusals, menu group)
- `docs/DESIGN.md` — "Trips": "Audit entries of trips, clients, and cities", "Follows from existing rules"
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (dialogs, unknown outcome)
- `CONTEXT.md` — **Client**, **Tax Number**
