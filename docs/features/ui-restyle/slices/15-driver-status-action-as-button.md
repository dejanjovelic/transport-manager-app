# Slice 15 — Driver status action as a button

## Goal

An administrator deactivates or reactivates a driver with one click on a button in the driver's row or card, instead of first opening a `Još` menu that holds only that one action.

## What to build

Frontend only. On the driver list, the status action moves out of the `Još` menu and becomes a button right after `Izmeni`, in the table row and on the card (decided by the user on 2026-12-24):

- For an administrator, an active driver shows `Deaktiviraj` with the `user-minus` icon, and an inactive driver shows `Ponovo aktiviraj` with the `user-check` icon. The driver list no longer has a `Još` button.
- The button follows "Row action buttons" and has the same neutral look as `Izmeni`. Its accessible name (what a screen reader announces) is its visible label.
- It opens the same dialog as the menu item did. The dialogs, their texts, the requests, and the pop-ups do not change.
- When the dialog closes, focus is on that row's status button, also when the label has changed, for example from `Deaktiviraj` to `Ponovo aktiviraj`.
- The row and the card always use this form; it does not switch with the window width.

The driver list was measured before this slice was written, and the button fits. The numbers are in `docs/DESIGN.md`, "Single row action as a button".

## Acceptance criteria

- For an `Administrator`, an active driver shows `Izmeni` and `Deaktiviraj`, and an inactive driver shows the blocked `Izmeni` and an enabled `Ponovo aktiviraj`, both in the table row and on the card. There is no `Još` button on the driver list.
- An `Operator` sees only `Izmeni`, and a `Viewer` sees no actions, as today.
- `Deaktiviraj` opens the dialog `Deaktivacija vozača`, and `Ponovo aktiviraj` opens `Ponovna aktivacija vozača`, from the row and from the card.
- After a successful deactivation, focus is on the same row's or card's button, which now reads `Ponovo aktiviraj`. After a successful reactivation, focus is on the same button, which now reads `Deaktiviraj`.
- After `Otkaži` or Escape in either dialog, focus is on the button that opened it.
- With the long values in `docs/DESIGN.md`, "Single row action as a button", the driver table does not scroll horizontally at 1280 px and wider, and the row's buttons stay on one line.
- On a 360 px wide screen, `Izmeni` and `Ponovo aktiviraj` stay on one line on the card.
- On touch screens, the card's status button is at least 44 px tall.
- The user and vehicle lists are unchanged and keep `Još`.

## Affected boundaries

- Frontend (driver row and card actions, and the tests that open the driver dialogs through `Još`)

This is not an implementation checklist.

## Blocked by

- None. It builds on the completed vehicles-and-drivers Slices 13 (deactivate a driver) and 15 (reactivate a driver).

## Out of scope

- Any change to the user or vehicle list, or to how the `Još` menu works.
- A layout that switches between the button and `Još` with the window width.
- Changes to the dialogs, their texts, the pop-ups, permissions, or the API.
- Keeping the card's buttons on one line on screens narrower than 360 px.

## Verification

- Frontend tests, each on a row and on a card:
  - the buttons shown for each role and each driver state, and no `Još` button;
  - each button opens its dialog;
  - focus after a successful deactivation, after a successful reactivation, after `Otkaži`, and after Escape.
- The existing user-list and vehicle-list tests pass unchanged.
- Run `npm run build`, `npm run lint`, and `npm test`.
- Manual check in a real browser, because jsdom (the simulated browser used by the tests) has no layout:
  - the driver list with the long values at 1280, 1521, and 1536 px: no horizontal scrolling, buttons on one line;
  - the driver cards at 360 px, with an inactive driver: both buttons on one line, and at least 44 px tall on a touch screen;
  - deactivate a driver and reactivate them using only the keyboard: the focus ring is on the status button after each dialog closes.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists", with "Single row action as a button" and "Vehicle and driver rows" (decided on 2026-12-24)
- `docs/DESIGN.md` — "Application look and navigation": "Row action buttons"; "Narrow-screen list layout" (card buttons on touch screens); "List tables at 1280 px and above"
- `docs/DESIGN.md` — "Vehicle and driver pages and permissions" (who sees the status action)
