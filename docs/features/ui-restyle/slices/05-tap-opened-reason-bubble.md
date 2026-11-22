# Slice 05 — Open a blocked button's reason on a tap

## Goal

On a touch screen, a user can tap a blocked button (for example `Izmeni podatke` on a deactivated account or the blocked `Novi korisnik`) and read why it is blocked. The bubble is never cut off by the table's scroll area.

## What to build

- The shared blocked-button component keeps `aria-disabled="true"` (never `disabled`) for the blocked state, the reason linked through `aria-describedby`, and today's hover and keyboard-focus display.
- A tap or click on a blocked button toggles its reason bubble and does nothing else.
- Only one bubble is open at a time in the application: opening one closes any other. A second tap on the same button, a tap elsewhere, Escape, and focus leaving the button close it.
- The bubble is never clipped by a scrolling ancestor such as the table's horizontal scroll container, and opens on the other side when there is no room.
- The bubble is built so it can also be attached to a non-button element: vehicles-and-drivers Slices 10 and 13 reuse it for the `Neaktivno` and `Neaktivan` labels.
- On the user list this applies to every blocked button on the page: `Novi korisnik`, `Izmeni podatke`, and the status action; until Slice 06 moves them into the `Još` menu, also `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj`.

## Acceptance criteria

- Tapping a blocked button shows its reason; tapping it again hides it; the button's action never runs.
- Opening a second bubble closes the first.
- A tap elsewhere, Escape, and moving focus away close the bubble.
- Hover and keyboard focus still show the reason as before.
- A bubble on a button near the edge of the scrolling table is fully visible and opens on the other side when there is no room.
- A button waiting for the server still uses `disabled` and shows no bubble.

## Affected boundaries

- Frontend (shared blocked-button component, user list, styles)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu
- Slice 01a — Make the local-zero session tests reliable

## Out of scope

- Reasons inside the `Još` menu, shown as visible second-line text (Slice 06)
- The `Neaktivno` and `Neaktivan` labels (vehicles-and-drivers Slices 10 and 13)

## Verification

- Frontend tests for the tap toggle, one-at-a-time, the four closing ways, the action never running, and the server-wait `disabled` case.
- Manual check on a narrow window or touch device that a bubble at the table's right edge is not clipped and flips side.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists" (blocked button bubble rules; the deactivation tooltip on the inactive labels)
- `docs/DESIGN.md` — "Authentication, sessions, and users" (rule for buttons blocked by a rule)
