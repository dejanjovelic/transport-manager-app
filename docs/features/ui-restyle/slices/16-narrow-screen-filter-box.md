# Slice 16 — Filter box on narrow screens

## Goal

At a screen width of 860 px or less, the user, driver, and vehicle lists start with their filters closed in one box, so the records are visible without scrolling past the filters. The box always shows what limits the list.

## What to build

Frontend only. One shared filter box, used by `/korisnici`, `/vozaci`, and `/vozila`, that later lists can reuse.

- In the narrow layout, the status, the other filters, the sort, and the search are all inside the box. It is closed when the page opens. A click on its title opens or closes it; changing a filter or searching does not close it.
- The title is `Filteri`, or for example `Filteri (2)` when filters are changed from their starting value.
- Under the title, also when the box is closed, one line of plain text shows the status, then the other active filters in the order of their controls, then the applied search in quotation marks. The parts are separated by ` · ` and use the texts the controls show.
- In the wide layout, the filters stay always visible as today, without the title and the line.
- What the filters do, and when they send a request, does not change.

Examples:

| List and choices | Title | Line |
|---|---|---|
| Drivers, at the start | `Filteri` | `Aktivni` |
| Drivers, `Sa vozilom` | `Filteri (1)` | `Aktivni · Sa vozilom` |
| Drivers, search `petr` applied | `Filteri (1)` | `Aktivni · „petr“` |
| Users, `Svi` and `Operater` | `Filteri (2)` | `Svi · Operater` |
| Vehicles, `Sva`, `Na servisu`, and `Samo sa upozorenjem` | `Filteri (3)` | `Sva · Na servisu · Samo sa upozorenjem` |

## Acceptance criteria

- On a narrow screen, each of the three lists opens with the box closed: the title and the line are visible, and no filter control can be seen, reached with Tab, or read by a screen reader.
- A click on the title, or Enter or Space when it has focus, opens and closes the box. A screen reader announces the title as a button and whether the box is open or closed.
- The box stays open after a filter or sort change and after a search.
- The title and the line match the examples above. The status is always in the line, but is counted only when it is not at its starting value.
- The sort is neither counted nor shown in the line.
- Text that is typed but not applied is neither counted nor shown. Once applied, by `Pretraži`, Enter, or a change of another filter or the sort, it is both. Applying an empty search removes it from both.
- Opening or closing the box sends no request and keeps the chosen filters and the typed text. The same holds when the width crosses 860 px in either direction.
- A line that is too long for the screen wraps to more lines and is never cut off, also when the search text is one long word. The page does not scroll horizontally because of it.
- On touch screens the title is at least 44 px tall; with a mouse only it has the normal control height, 34 px.
- On a narrow screen the whole box (title, line, and opened form) is pale blue with a blue bottom border, closed and open, and has no line between the title part and the opened form. Its text, fields, and status switch use the colours in `docs/DESIGN.md`, and all text on the pale blue background has a contrast of at least 4.5:1. (Added by the user on 2026-12-25.)
- In the box, hover and keyboard focus are clearly visible. The hover colour appears only on devices that really have hover; on a touch-only device the title, the unselected status buttons, and `Pretraži` keep their normal colours after a tap. (Added by the user on 2026-12-25.)
- On a wide screen the three filter bars look and behave as today, including their colours.
- Printing from a narrow window still prints the wide layout with the table.
- On the user list, the `Aktivni nalozi` card stays outside the box.

## Affected boundaries

- Frontend (shared filter box, the filters of the three list pages, styles, and the narrow-screen tests that use the filters)

This is not an implementation checklist.

## Blocked by

- None. It builds on the completed Slice 09 (narrow layout) and on the existing filters of the three lists.

## Out of scope

- The trip, client, and city lists, date filters, and the `Postojeće` / `Obrisane` filter; their own slices use the box.
- A button that clears all filters.
- Remembering the open or closed state or the filters after leaving the page.
- Changes to the filter options, the search rules, the wide-screen layout, or the API.

## Verification

- Frontend tests:
  - on each of the three lists: closed at the start on a narrow screen, the title and the line at the start and after changes, and no box on a wide screen;
  - opening and closing with the mouse and the keyboard, and the announced state;
  - applied, unapplied, and emptied search text;
  - no request and no lost choices or typed text when the box closes or the width crosses the breakpoint;
  - style rules for wrapping and for the 44 px title on touch screens.
- The existing narrow-screen filter tests open the box first and otherwise keep their checks. The wide-screen tests pass unchanged.
- Run `npm run build`, `npm run lint`, and `npm test`.
- Manual check in a real browser, because jsdom (the simulated browser used by the tests) has no layout:
  - the three lists at 360 and 860 px with the box closed and open, and at 861 px with the filters always visible;
  - at 360 px, a line with several filters and a search for one word of about 60 letters: it wraps, nothing is cut off, and the page does not scroll horizontally;
  - the title's height on a touch screen;
  - print preview from a narrow window.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen filter box" (confirmed on 2026-12-25, with the Slice 16 decisions of the same day)
- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen list layout" (breakpoint, printing), "List search", "Status filter", "Filter labels"
- `docs/DESIGN.md` — "Vehicle and driver planning decisions" (filters and option texts of the driver and vehicle lists)
- `CONTEXT.md` — **Narrow layout**
