# Slice 02 — Restyle the screens without the side menu, the session warnings, and the centred dialogs

## Goal

Sign-in, the mandatory password change, the start-up session screens, the session warnings, the connection notice, and every centred dialog take the mockup's look, while every text and behavior stays as it is.

## What to build

**Screens without the side menu.** `/login`, `/promena-lozinke`, and the start-up session screens (`Provera sesije...`, and `Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.` with `Pokušaj ponovo`) use one centred card in the mockup's style, with the mockup's brand on top (the blue square with the `truck` icon and `TransportManager`). On a narrow screen the card spans the width. (Superseded on 2026-11-23: the card keeps its normal width, at most 28rem; see `docs/DESIGN.md`.) `/promena-lozinke` shows no side menu.

**Session warnings and notices.** The idle and absolute session warnings and the `Provera sesije` screen that hides the content take the look of the mockup's centred confirmation dialog. The connection notice takes the look of a mockup notice strip.

**Centred dialogs.** The shared `Dialog` component gets the mockup's confirmation-dialog look: a rounded white card with a shadow over the dimmed page, an icon circle above the title, buttons right-aligned at the bottom. Icons: `user-minus` for `Deaktiviraj`, `user-check` for `Ponovo aktiviraj`, `shield` for `Promeni ulogu`, `key-round` for `Resetuj lozinku`, `lock-open` for `Otključaj`. The confirm button of `Deaktiviraj` is red. Every centred dialog inherits the look: `Promeni ulogu`, `Deaktiviraj`, `Ponovo aktiviraj`, `Resetuj lozinku`, `Otključaj`, and the one-time password dialog. `Novi korisnik` and `Izmeni podatke` also get it until Slice 07 turns them into the side panel. The icons are decorative and hidden from screen readers.

Only the look changes: every text, field, button, focus rule, Tab order, Escape behavior, and session-UI interaction stays as confirmed.

## Acceptance criteria

- `/login`, `/promena-lozinke`, and both start-up session screens show the centred card with the brand; none shows the side menu.
- Every text, field, and button of these screens is unchanged; existing tests of their behavior pass without changes to what they assert.
- The session warnings and the hiding `Provera sesije` screen use the centred-dialog look; their focus, Tab order, and Escape behavior are unchanged, also above an open dialog.
- The connection notice uses the notice-strip look and keeps its text and `Pokušaj ponovo`.
- Each listed centred dialog shows its icon circle, title, and right-aligned buttons; `Deaktiviraj`'s confirm button is red; the icons are hidden from screen readers.
- On a narrow screen the sign-in card spans the width. (Superseded on 2026-11-23: the card keeps its normal width, at most 28rem; see `docs/DESIGN.md`.)

## Affected boundaries

- Frontend (sign-in, password-change, and session screens; session warnings; connection notice; shared dialog component; styles)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu
- Slice 01a — Make the local-zero session tests reliable

## Out of scope

- The side panel for create and edit forms (Slice 07)
- Any change to session rules, texts, or dialog behavior

## Verification

- Frontend tests confirming that the dialog icons are hidden from screen readers and that the existing session, sign-in, password-change, and dialog behavior tests still pass.
- Manual check in a wide and a narrow browser window of each screen, each session warning above an open dialog, and each centred dialog.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Screens without the side menu", "Centred dialogs"
- `docs/DESIGN.md` — "Authentication, sessions, and users" (session screens, warnings, and dialog rules, unchanged)
- `docs/ui/maketa-korisnici.html` — visual reference only
