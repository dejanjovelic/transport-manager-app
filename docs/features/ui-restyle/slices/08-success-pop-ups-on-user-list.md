# Slice 08 — Confirm successful user-list writes with a pop-up

## Goal

After a successful user-list write that does not end in the one-time password dialog, a short pop-up confirms it, so that, for example, a deactivated account vanishing from the `Aktivni` list is no longer silent. The pop-up mechanism is shared, so drivers and vehicles reuse it.

## What to build

**Shared pop-ups.**
- Placement: bottom-right corner; across the full bottom width on a narrow screen. Several pop-ups stack, newest on top.
- Each disappears after 5 seconds and has a ✕ button (accessible name `Zatvori`). The timer pauses while the pointer is over the pop-up or focus is on its ✕, and resumes after. A pop-up never moves focus.
- Screen readers announce pop-ups politely through a `role="status"` live region.
- Pop-ups are private content: hidden with the private content while `Provera sesije` hides it, and all removed on sign-out or any other clearing of private client data.
- Success only; errors keep today's behavior in the dialog, panel, or page.

**User-list texts.**
- `Podaci korisnika {username} su sačuvani.` after `Izmeni podatke`, also when the save changed nothing.
- `Uloga korisnika {username} je promenjena.` after `Promeni ulogu`.
- `Nalog {username} je deaktiviran.` after `Deaktiviraj`.
- `Nalog {username} je otključan.` after `Otključaj`.
- No pop-up after create, password reset, or reactivation, because the one-time password dialog is their confirmation.

## Acceptance criteria

- Each of the four writes shows its exact text once after success; create, reset, and reactivation show none.
- An unchanged `Izmeni podatke` save still shows its pop-up.
- A failed write shows no pop-up and its error stays where it is today.
- A pop-up disappears after 5 seconds, earlier on ✕, and stays while hovered or while its ✕ has focus.
- Two quick writes produce two stacked pop-ups, newest on top.
- Focus is not moved when a pop-up appears; the region has `role="status"`.
- During `Provera sesije` no pop-up is visible; after sign-out none remains.

## Affected boundaries

- Frontend (shared pop-up mechanism, user-list write outcomes, styles)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu
- Slice 01a — Make the local-zero session tests reliable

## Out of scope

- Pop-up texts for drivers and vehicles (defined in vehicles-and-drivers Slices 02, 03, 05–08, 10, 12, 13, 15)
- Pop-ups for errors (not part of the design)

## Verification

- Frontend tests for each text, the absent pop-ups, the unchanged-save case, the timer with fake timers including pause and resume, ✕, stacking order, `role="status"`, unchanged focus, hiding during the session check, and removal on sign-out.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Success pop-ups" (including the accuracy rule)
