# Slice 13 — Show the driver's note from the driver list

## Goal

Every signed-in role can read a driver's `Napomena` from the driver list and card. A driver with a note gets a small note icon button after the name, and the button opens the full note in a bubble. Until now the note was shown only in the edit form, so a Viewer never saw it.

## What to build

Frontend only: the driver list response already carries `note` for every role. The behaviour follows "Driver note in the list" in `docs/DESIGN.md`:

- Icon: a driver with a note gets a small note icon button right after the name, in the table's `Prezime i ime` cell and right after the card heading (decided by the user on 2026-12-18). A driver without a note shows no icon. No column is added.
- Accessible name: `Napomena: {Prezime Ime}` (for example `Napomena: Petrović Marko`). The note text is the button's screen-reader description.
- Bubble: the pattern and rules of the `Neaktivno` deactivation bubble. It opens on mouse hover, keyboard focus, and a tap, and only one is open at a time. A second tap, a press elsewhere, Escape, or focus leaving closes it, and it is never clipped by a scrolling ancestor.
- Long notes (up to 1000 characters, with line breaks): the bubble keeps the note's line breaks and has a maximum width and height. Longer text scrolls inside the bubble, so the bubble stays inside the screen on a phone too.
- Keyboard scrolling: while the bubble is open and its text actually overflows its maximum height, focus stays on the icon button and the keys scroll the bubble. Down and Up scroll by a line, Page Down and Page Up by a page, and Home and End go to the start and end. When the bubble is closed or its text fits, these keys keep their normal behaviour, so focus on a short note's icon never blocks page scrolling.

## Acceptance criteria

- A driver with a note shows the note icon button after the name in the table and right after the card heading. A driver without a note (absent or empty) shows none, and the table has no new column.
- The button's accessible name is `Napomena: {Prezime Ime}`, and its accessible description is the note text.
- Hover, keyboard focus, and a tap open the bubble with the full note. A second tap, a press elsewhere, Escape, and focus leaving close it. Opening one note bubble closes any other open one.
- The bubble keeps line breaks, is limited in width and height, scrolls a long note inside itself, is not clipped by the table's scrolling container, and stays inside the screen.
- With the bubble open and its text overflowing, Down, Up, Page Down, Page Up, Home, and End scroll the bubble, and focus stays on the button.
- With the bubble closed, or open with text that fits, the same keys are not intercepted (the page scrolls normally).
- Viewer, Dispatcher, and Administrator all see the icon and the note.
- Existing driver list tests pass.

## Affected boundaries

- Frontend (driver list table and card, note bubble)

This is not an implementation checklist.

## Blocked by

- None open. It builds on the completed driver list in the new look (ui-restyle Slice 10) and the completed tap-opened bubble (ui-restyle Slice 05).

## Out of scope

- Editing the note: it stays in the driver's edit form.
- A note column, or notes on the vehicle list.
- Any API change: the list response already carries `note`.
- Driver deactivation and the blocked `Izmeni` on an inactive driver (vehicles-and-drivers Slice 13).

## Verification

- Frontend tests for: the icon present only for a driver with a note, in the table and on the card; the accessible name and description; opening and closing by hover, focus, tap, second tap, outside press, Escape, and focus leaving; one bubble open at a time; kept line breaks; the keyboard keys scrolling an overflowing bubble; and the same keys not intercepted when the bubble is closed or the text fits.
- Manual script with a long multi-line note (close to 1000 characters), checked on a wide screen and on a phone-width screen: the bubble stays inside the screen, scrolls inside, and can be scrolled with the keyboard on a wide screen.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Driver note in the list" (decided on 2026-12-17)
- `docs/DESIGN.md` — "Vehicles, drivers, and mileage": "Driver list" (`Napomena` shown through the note icon and in the edit form)
- `docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.md` (the bubble pattern being reused)
