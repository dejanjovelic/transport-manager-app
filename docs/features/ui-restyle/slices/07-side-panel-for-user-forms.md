# Slice 07 — Open the user create and edit forms as a side panel

## Goal

`Novi korisnik` and `Izmeni podatke` open as the mockup's panel that slides in from the right edge, with a ✕ close button, while every dialog rule stays in force. The panel is a variant of the shared dialog that the vehicle and driver forms reuse.

## What to build

- A side-panel variant of the existing `Dialog` component, not a separate component, so it shares the focus, session-UI, and Escape logic: focus stays in the panel and the page behind is inert, the session warnings stay usable above it, it is hidden with the content during `Provera sesije`, and Escape behaves as in a dialog.
- Layout: about 440 px wide, title in the header, scrolling fields, `Otkaži` and the save button fixed at the bottom; full screen on a phone.
- The header has a ✕ button with the accessible name `Zatvori`. It behaves exactly like `Otkaži`, including being `disabled` while a save is waiting for the server. Its tap area is at least 44 × 44 px on touch screens. Centred dialogs get no ✕.
- A click on the dimmed area outside the panel does not close it. The panel closes only through `Otkaži`, ✕, or Escape, none of which works while a save is waiting. Closing discards typed input without asking.
- `Novi korisnik` and `Izmeni podatke` on `/korisnici` use the panel. Their fields, validation, messages, and outcomes (including the one-time password dialog after create) are unchanged.

## Acceptance criteria

- `Novi korisnik` and `Izmeni podatke` open the panel from the right; on a narrow screen it fills the screen.
- Focus moves into the panel, Tab stays within the panel and a visible session warning, and the page behind is inert.
- ✕ (`Zatvori`), `Otkaži`, and Escape close the panel and discard input; during a pending save all three do nothing and ✕ and `Otkaži` are `disabled`.
- A click on the dimmed area does not close the panel.
- The panel is hidden during `Provera sesije` and the session warnings work above it.
- The ✕ tap area is at least 44 × 44 px on touch screens.
- All existing create and edit dialog tests pass, adjusted only for the panel's structure.

## Affected boundaries

- Frontend (shared dialog component, user create and edit forms, styles)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu
- Slice 01a — Make the local-zero session tests reliable

## Out of scope

- Any other dialog (they stay centred; Slice 02)
- Asking for confirmation before discarding typed input (not part of the design)
- Vehicle and driver forms (vehicles-and-drivers Slices 02, 03, 05, 06, 09)

## Verification

- Frontend tests for the panel's role and title, focus trapping, ✕ behavior and its accessible name, the disabled state during a pending save, no close on an outside click, Escape, and interaction with the session warnings and the session check.
- Manual check of the panel at wide and phone widths and of the ✕ tap area.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Side panel for create and edit forms"
- `docs/DESIGN.md` — "Authentication, sessions, and users" (dialog rules)
- `CONTEXT.md` — **Side panel**
