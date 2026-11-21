# Slice 06 — Move the less frequent user actions into the `Još` menu

## Goal

Each user row shows `Izmeni podatke`, the one status action, and a `Još ▾` button. The menu holds `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj`, with blocked actions kept in it, greyed out, and with their reason visible. The menu component is shared, so the vehicle list can reuse it.

## What to build

**Row layout.** `Izmeni podatke`, then the status action (`Deaktiviraj` or `Ponovo aktiviraj`), then `Još ▾`. The current labels are kept. Blocked buttons on the row keep their tap-opened reason bubble.

**Shared more-actions menu.**
- Items: `Promeni ulogu`, `Resetuj lozinku`, `Otključaj`, each opening its existing centred dialog.
- A blocked item stays in the menu, greyed out, with its reason as visible small text on a second line (for example `Otključaj` with `Nalog nije zaključan.`). It uses `aria-disabled="true"`, not `disabled`, with the reason linked through `aria-describedby`; activating it does nothing.
- Keyboard: Enter or Space on `Još` opens the menu, the arrow keys move between items (including blocked ones), Escape closes it and returns focus to `Još`.
- A click or tap outside closes the menu. It is never clipped by the table's scroll container or any other scrolling ancestor and opens upward when there is not enough room below.
- Choosing an item closes the menu before its dialog opens.

## Acceptance criteria

- Every user row shows exactly `Izmeni podatke`, the status action, and `Još ▾`.
- The menu lists `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj`; each opens its existing dialog.
- On the administrator's own row and on a deactivated account, the blocked items are present, greyed out, `aria-disabled="true"`, and show their existing reasons as visible text; on an account that is not locked, `Otključaj` is present and shows `Nalog nije zaključan.`
- Activating a blocked item does nothing.
- The keyboard rules work as described; Escape returns focus to `Još`.
- An outside click closes the menu; on the last row of a full page the menu opens upward and is fully visible.
- All existing dialog tests pass, adjusted only for opening the action through the menu.

## Affected boundaries

- Frontend (user list rows, shared menu component, styles)

This is not an implementation checklist.

## Blocked by

- Slice 03 — Show the user list in the new look

## Out of scope

- The narrow-screen card actions (Slice 09)
- Hiding `Otključaj` on an account that is not locked (not adopted)
- Vehicle-list use of the menu (vehicles-and-drivers Slices 07 and 08)

## Verification

- Frontend tests for the row layout, the menu items, blocked items with visible reasons and ARIA attributes, keyboard behavior, outside click, and the dialogs opening from the menu.
- Manual check that the menu on the last row opens upward and is not clipped by the table's scroll area.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Row actions in lists"
- `docs/DESIGN.md` — "Authentication, sessions, and users" (action labels and blocked-action reasons)
- `CONTEXT.md` — **More-actions menu**
