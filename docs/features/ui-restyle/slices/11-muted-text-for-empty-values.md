# Slice 11 — Show empty values as muted text instead of `—`

## Goal

Lists, narrow-screen cards, and dialogs no longer show `—` for an empty value. They show a muted italic text instead: a state text where empty means a state (`Bez vozača`), and `nije uneto` where a field is simply not filled.

## What to build

Replace every `—` that stands for an empty value with the text that "Empty values" in `docs/DESIGN.md` assigns to it, in the muted italic style. The text is shown in both the table and the card, and screen readers read it as written (it is not hidden from them and has no separate label).

- Vehicle list and card:
  - Current driver: `Bez vozača`.
  - `Normativ potrošnje`: `nije uneto`.
  - `Rokovi` column: `Reg. nije uneto` and `Teh. nije uneto` for an absent date. On the card, the `Registracija ističe` and `Tehnički pregled` lines show `nije uneto`.
  - Operational status with a code the frontend does not know: `Nepoznat status`.
- Driver list and card:
  - Vehicle: `Bez vozila`.
  - Table only, `Broj telefona`: `nije uneto` for a driver without a phone number. The driver card keeps leaving out the phone line.
- User list table, contact column (email above phone, without labels): it shows only the values that exist, with no empty line for a missing one. It shows a single `nije uneto` only when both email and phone are missing. The user card keeps leaving out the contact block when both are missing.
- Dialogs: `Dodeli vozača` shows `Trenutni vozač: nema`, and the status change dialog with an unknown status code shows `Trenutni status: nepoznat`. Both words are muted italic.
- The "no driver" option in the driver picker (`Dodeli vozača` and the `Novo vozilo` form) stays a choice, not an empty value. It becomes `— Bez vozača —` with a capital `B`, keeps its dashes, and is not italic.
- Capitalisation: state texts in lists and cards start with a capital letter. `nije uneto`, `nema`, and `nepoznat` are lower case.

## Acceptance criteria

- No list, card, or dialog listed above shows `—` for an empty value. Each case shows exactly the text given above, in the muted italic style.
- A vehicle without a driver shows `Bez vozača` in the table and on the card. A driver without a vehicle shows `Bez vozila` in both places.
- A vehicle without a consumption norm shows `nije uneto` in the table and on the card.
- A vehicle without a registration date shows `Reg. nije uneto` in the `Rokovi` cell, and its card shows `nije uneto` on the `Registracija ističe` line. The same applies to the inspection date (`Teh. nije uneto` and the `Tehnički pregled` line).
- A vehicle whose status code the frontend does not know shows `Nepoznat status` in the table and on the card, and the status change dialog shows `Trenutni status: nepoznat`.
- `Dodeli vozača` for a vehicle without a driver shows `Trenutni vozač: nema`.
- The driver table shows `nije uneto` for a driver without a phone number. The driver card of that driver still has no phone line.
- In the user table, a user with only an email shows just the email, a user with only a phone shows just the phone, and a user with neither shows one `nije uneto`. A user card with neither still has no contact block.
- The picker's "no driver" option reads `— Bez vozača —` in both `Dodeli vozača` and `Novo vozilo`, and it is not italic.
- The empty-value texts are in the accessible text of their cells (a screen reader reads, for example, `Bez vozača`).
- Existing list, card, and dialog tests pass, adjusted only for the new texts.

## Affected boundaries

- Frontend (vehicle, driver, and user list pages and cards; `Dodeli vozača`, the status change dialog, the `Novo vozilo` form; shared empty-value style)

This is not an implementation checklist.

## Blocked by

- None open. It builds on the completed vehicle and driver lists (vehicles-and-drivers Slices 01, 04, 08) and the completed card layout (ui-restyle Slices 09 and 10).

## Out of scope

- Any other wording change, and empty values in places not listed above.
- Leaving out the phone line on the driver card and the contact block on the user card when values are missing: this behaviour stays as it is.
- Filters, search, and sort of the vehicle and driver lists (vehicles-and-drivers Slices 11 and 14).

## Verification

- Frontend tests for every case above: each text in the table and on the card (with a narrow screen stubbed), the two dialog texts, the user contact cases (email only, phone only, neither), the picker option text, and the absence of `—` as an empty value.
- Run `npm run build`, `npm run lint`, and `npm test`.
- Manual check on `/vozila`, `/vozaci`, and `/korisnici` at wide and narrow widths, with records that have missing values.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Empty values" (decided on 2026-12-17)
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": "Vehicle list", "Driver list", and the driver picker (`— Bez vozača —`)
