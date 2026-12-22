# Slice 14 — Every list fits a 1280 px window

## Goal

In a 1280 px window (a 14" laptop at 150 % scaling) and in every wider window, the user, driver, and vehicle lists fit without horizontal scrolling, measured against the heavier vehicle reference data defined under "List tables at 1280 px and above" in `docs/DESIGN.md`. Until now the lists were sized for a 1536 px window with the side menu open, so at 1280 px the vehicle table scrolled sideways.

## What to build

Frontend only. Three rules together reach the goal (decided by the user on 2026-12-22); none of them reaches it alone:

- Side menu breakpoint: at a window width of 1520 px or less the side menu is hidden behind `☰`; above 1520 px it is always shown, as today. At or below 1520 px the menu behaves exactly as the existing narrow-screen menu: hidden, `☰` shown in the top bar, opening below the top bar over the dimmed page, with every existing rule of that menu (closing on a page change, focus return to `☰`, the Tab cycle, Escape, session warnings). An open menu closes when the window becomes wider than 1520 px (today: wider than 860 px).
- Only the menu moves: lists keep switching from table to cards at 860 px, and every other narrow-screen style (toolbar, side panel, input text size, pop-ups, top-bar and content spacing, and the rest) stays at 860 px. Between 861 and 1520 px the page therefore shows the normal wide layout with `☰` added.
- Two-place value: like the 860 px breakpoint, the 1520 px value exists as one SCSS variable used by the side menu's media queries and one matching TypeScript constant used where the layout checks the width in code (closing an open menu when the window becomes wide), with a Vitest test that fails if the two differ.
- Table cell padding: the headings and cells of every list table (users, drivers, vehicles) have 8 px horizontal padding instead of 12 px; the vertical padding is unchanged.
- Vehicle table: the `Registarska oznaka` heading may wrap onto two lines, like `Normativ potrošnje`. The plate values stay on one line, and every other rule of "Vehicle table headings and values" stays.

## Acceptance criteria

- At a window width of 1520 px or less, the side menu is hidden and `☰` is shown in the top bar; above 1520 px the menu is shown and `☰` is hidden.
- At or below 1520 px, the menu opened with `☰` follows every existing narrow-screen menu rule: it opens below the top bar over the dimmed, inert page; it closes on a page change, on Escape, on a tap on the backdrop, and on a second tap on `☰`, with focus returning to `☰`; Tab cycles only through the top bar and the menu (and a visible session warning); a session warning stays usable above the open menu.
- An open menu closes when the window becomes wider than 1520 px, and stays open when the window only crosses 860 px.
- Lists switch from table to cards at 860 px, and every other narrow-screen style still applies only at 860 px or less.
- The 1520 px value is defined once in SCSS and once in TypeScript, and a test fails if the two differ.
- Every list table's headings and cells have 8 px horizontal padding; the vertical padding is unchanged.
- The `Registarska oznaka` heading may wrap onto two lines; the plate values never wrap. Other heading and `Rokovi` rules are unchanged.
- `Izmeni` keeps its visible text on every list.
- Existing frame, list, and style tests pass.

## Affected boundaries

- Frontend (application frame and side menu, shared breakpoints, list table styles, vehicle table heading)

This is not an implementation checklist.

## Blocked by

- None open. It builds on the completed application frame (ui-restyle Slice 03a) and the completed user, driver, and vehicle lists in the new look.

## Out of scope

- An icon-only `Izmeni` button (rejected in the design).
- An icon-only side menu strip (rejected in the design).
- Moving any breakpoint other than the side menu's, including the 860 px table-to-card switch.
- Changes to the narrow-screen card layout.
- Any API change.

## Verification

- Style tests on the compiled CSS: the side menu's hidden state and `☰` apply at 1520 px or less; the other narrow-screen styles stay at 860 px; list table cells have 8 px horizontal padding with unchanged vertical padding; the `Registarska oznaka` heading may wrap while the plate values may not.
- A Vitest test that the SCSS menu breakpoint and the TypeScript constant are equal.
- Layout tests: an open menu closes when the window becomes wider than 1520 px and not when it only crosses 860 px; the existing frame tests (focus return, Tab cycle, Escape, session warnings) pass with the new breakpoint.
- Run `npm run build`, `npm run lint`, and `npm test`.
- Manual check in a real browser:
  - The vehicle list with the heavier reference data fits without horizontal scrolling at 1280 px (menu hidden), at 1521 px (menu open), and at 1536 px (menu open).
  - The user list and the driver list at 1280 px fit without horizontal scrolling and still look right with 8 px cell padding.
  - Both sides of the menu breakpoint: at 1520 px the menu is hidden behind `☰`; at 1521 px it is open.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Application frame", "Side menu hidden behind `☰` on medium-wide screens" (decided on 2026-12-22)
- `docs/DESIGN.md` — "Application look and navigation": "Table cell padding" (replaced on 2026-12-22)
- `docs/DESIGN.md` — "Application look and navigation": "Vehicle table headings and values" (replaced in one respect on 2026-12-22)
- `docs/DESIGN.md` — "Application look and navigation": "List tables at 1280 px and above" (decided on 2026-12-22)
- `docs/DESIGN.md` — "Application look and navigation": "Narrow-screen list layout", "Breakpoint" (the 860 px value that stays for everything except the side menu)
