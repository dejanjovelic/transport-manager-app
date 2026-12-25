# Slice 13 — Add, remove, and reorder the stops of a trip

## Goal

A user can enter a trip with up to 20 stops in the right order.

## What to build

In the trip form, `Dodaj mesto` adds an empty stop at the end, set to unloading. Each stop has a type, the `↑` and `↓` buttons, and a remove button. There is no dragging and no new library. The API already accepts 2 to 20 stops.

## Acceptance criteria

- A new trip starts with two empty stops: a loading, then an unloading.
- `↑` and `↓` swap the stop with its neighbour, together with its city, type, and company name. `↑` is off on the first stop and `↓` on the last.
- After a move, focus stays on the used arrow; when that arrow turns off, focus moves to the other arrow of the same stop.
- Remove is off when only two stops are left.
- The form cannot save more than 20 stops and shows `Tura mora imati od 2 do 20 mesta.`
- A wrong order shows `Prvo mesto mora biti utovar, a poslednje istovar.` only on save, never while moving stops.
- The saved trip has the stops in the shown order, and the list shows them in `Relacija`.
- A screen reader can tell which stop each button belongs to.

## Affected boundaries

- Frontend (stops in the trip form)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Add a trip with one loading and one unloading

## Out of scope

- Dragging stops
- Changes to the stop rules in the API

## Verification

- Frontend tests for adding, removing, moving with kept values, focus at both ends, both messages, and the sent order.
- Manual check of a trip with 20 stops on a phone.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Trips": "Editing the stops in the trip form", stop count and order rules
- `CONTEXT.md` — **Trip Stop**
