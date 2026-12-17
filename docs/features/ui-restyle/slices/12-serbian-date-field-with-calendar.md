# Slice 12 — Enter dates in Serbian format with a calendar

## Goal

The vehicle form's `Registracija ističe` and `Tehnički pregled` use one shared date field. The field always shows and accepts the Serbian format `dd.MM.yyyy.` (`20.12.2026.`) and has a calendar picker, whatever the browser's language. Later trip, expense, and report dates will reuse the same field.

## What to build

A shared date field that replaces the native `<input type="date">` in the vehicle create and edit forms. It follows "Date field" in `docs/DESIGN.md`. In summary:

- Approach: a text field written in the project, plus a calendar from `react-day-picker` (with its `date-fns` dependency), opened from a calendar button next to the field. Both packages are new dependencies, bundled into the build so that the field works without internet access, with exact versions pinned in `package.json`. The calendar uses the date-fns Serbian Latin locale `srLatn` (not `sr`, which is Cyrillic), so month and day names are Latin (`decembar`, `pon`) and weeks start on Monday.
- API contract: unchanged. The form still sends and receives dates as `yyyy-MM-dd`, and a stored date is displayed in the field as `dd.MM.yyyy.`.
- Accepted input: day and month with one or two digits, then a four-digit year, separated by `.`, `,`, or `-`. A final `.` or `,` is optional, and leading and trailing spaces are ignored. When the field loses focus with a valid date, its text is rewritten in the normal form (`5,3,2027` becomes `05.03.2027.`).
- Invalid date: a two-digit year, `/`, a non-existent date, or any other non-date text gets the field error `Datum nije ispravan. Unesite ga na primer kao 20.12.2026.`. The check runs when the other field checks do: on `Sačuvaj`, then live while the user corrects the field. Invalid text stays exactly as typed, and the form does not save. An empty field is valid, because both vehicle dates are optional.
- Format hint: an empty field shows the placeholder `npr. 20.12.2026.` with a contrast ratio of at least 4.5:1 against the field background. The same text is the field's screen-reader description. No hint line is added under the field.
- Phone keyboard: the field has `inputmode="decimal"`.
- Calendar button: an icon button with the accessible name `Izaberi datum: {label}` (for example `Izaberi datum: Registracija ističe`) and the hover text `Izaberi datum`.
- Calendar placement: one behaviour on every screen size, a drop-down under the field, or above it when there is not enough room below. It is never clipped by the side panel or any other scrolling ancestor (the same rule as the `Još` menu), and it always stays inside the screen, shifting left when needed. On touch screens (`any-pointer: coarse`) the day cells and the month arrows are at least 44 px.
- Calendar behaviour: with a valid date in the field, the calendar opens on that month with that day marked as chosen. With an empty field or invalid text, it opens on the current month and leaves the text unchanged. Choosing a day fills the field in the normal form and closes the calendar. Escape or a press outside closes it without a change, and focus returns to the calendar button. The "today" mark uses the device's date.

## Acceptance criteria

- Both vehicle date fields in the create and edit forms are the shared date field. No `<input type="date">` remains in the application.
- Editing a vehicle with a stored date shows it as `dd.MM.yyyy.` (for example `20.12.2026.`). Saving sends `yyyy-MM-dd` (`2026-12-20`), and an emptied field sends no date, as before.
- `5.3.2027`, `05.03.2027.`, `5,3,2027`, `5-3-2027`, and ` 5.3.2027 ` are accepted as 5 March 2027, and leaving the field rewrites them as `05.03.2027.`.
- `31.02.2027`, `5/3/2027`, `5.3.27`, and `abc` each show `Datum nije ispravan. Unesite ga na primer kao 20.12.2026.` on `Sačuvaj`. The text stays as typed, no request is sent, and the error clears live once the text becomes a valid date or the field is emptied.
- An empty field is valid and shows the placeholder `npr. 20.12.2026.`, which is also its accessible description.
- The field has `inputmode="decimal"`.
- Each calendar button's accessible name is `Izaberi datum: {label}` for its own field, and its hover text is `Izaberi datum`.
- The calendar shows Latin Serbian month and day names and starts weeks on Monday.
- The calendar opens on the field's month with that day chosen when the field holds a valid date, and on the current month otherwise, without changing the text.
- Choosing a day fills the field with the normal form and closes the calendar. Escape and a press outside close it without a change and return focus to the calendar button.
- The calendar opens above the field when there is no room below, is not clipped by the side panel, and stays inside the screen.
- `react-day-picker` and `date-fns` are listed in `package.json` with exact versions and are bundled into the build output.
- Existing vehicle form tests pass, adjusted only for the new field.

## Affected boundaries

- Frontend (new shared date field component, vehicle form fields, styles, dependencies)

This is not an implementation checklist.

## Blocked by

- None open. It builds on the completed vehicle create and edit forms (vehicles-and-drivers Slices 05 and 06) and the completed side panel (ui-restyle Slice 07).

## Out of scope

- Trip, expense, and report date fields: they use this field when those features are built.
- Any API change: the contract stays `yyyy-MM-dd`.
- Changing how expiry warnings are calculated: they still use the server's date.

## Verification

- Frontend tests for: accepted inputs and the rewrite on leaving the field; every invalid case and the single message; invalid text kept as typed and no request sent; the empty optional field; the placeholder and accessible description; `inputmode="decimal"` on the field; the calendar button's accessible name; the opening month and the chosen day; choosing a day; closing with Escape and with a press outside, with focus returning to the button; and the conversion between `dd.MM.yyyy.` and `yyyy-MM-dd` when loading and saving.
- Tests cannot open a phone's real keyboard (DevTools device emulation does not open it either), so the automated test only checks `inputmode="decimal"`.
- Manual script, on a wide screen and at a 320 px wide screen with the side panel open:
  - typing and invalid input;
  - the calendar opens below the field, and above it near the bottom of the screen;
  - the whole calendar is visible and usable at 320 px;
  - with touch emulated, the day cells and month arrows are at least 44 px;
  - optional, on a real phone only: the number keyboard with one decimal key opens, and a full date can be typed with it (`,` on a phone set to Serbian, `.` on one set to English).
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Date field" (decided on 2026-12-17)
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": validation messages (the dates have no API message of their own; the frontend shows the invalid-date message)
- `docs/DESIGN.md` — "Application look and navigation": the `Još` menu placement rule (not clipped by a scrolling ancestor)
