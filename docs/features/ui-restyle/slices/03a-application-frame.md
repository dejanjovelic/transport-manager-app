# Slice 03a — Show the application frame: brand in the top bar, breadcrumbs above the title

## Goal

Every normal-session page (`/`, `/lozinka`, `/vozaci`, `/korisnici`) shows a full-width top bar with the menu button `☰` and the brand, and the breadcrumbs (the page trail, for example `Administracija › Korisnici`) directly above the page title instead of in the top bar (Superseded on 2026-11-24 by the user's decision: no page inside the shared layout shows breadcrumbs, neither above the title nor in the top bar; see `docs/DESIGN.md`, "Application frame".). No page inside the shared layout shows the small `TransportManager` line above its title. This slice follows Slice 03 and is run before the remaining restyle slices, because it changes the frame and the place above the title that every page uses.

## What to build

**Top bar.** A full-width bar across the top of every normal-session page, above both the side menu and the content. On its left: `☰`, then the brand (the blue square with the `truck` icon and `TransportManager`). The brand is no longer at the top of the side menu. The top bar stays in place while the page scrolls. On a wide screen the side menu is always shown, so `☰` is hidden and the brand is at the left edge of the top bar.

**Brand link.** The brand in the top bar is a link to `/`. Its accessible name is exactly `TransportManager – Početna stranica` (with an en dash). On a narrow screen Tab reaches it right after `☰`; on a wide screen, where `☰` is hidden, it is the first item in the top bar. The brand on the screens without the side menu (sign-in, the mandatory password change, and the start-up session screens) stays plain text, not a link.

**Breadcrumbs.** Shown in the page content directly above the page title on every page inside the shared layout, and no longer in the top bar. Their parts stay as today: the page's menu group, if any, then the page's own label (`/lozinka` shows only `Promeni lozinku`). They are not links, as today. (Superseded on 2026-11-24 by the user's decision: no page inside the shared layout shows breadcrumbs, neither above the title nor in the top bar; see `docs/DESIGN.md`, "Application frame".)

**No `TransportManager` line.** The small `TransportManager` line above the title is removed from `/` and `/vozaci` (`/korisnici` already has none). The brand in the top bar is the only place the name appears.

**Narrow screen (860 px or less), menu open.**
- The side menu opens below the top bar. The top bar stays visible above the dimmed page; the dimmed backdrop covers only the area below the top bar.
- The top bar stays usable: `☰` toggles the menu (a tap while it is open closes it and focus returns to `☰`), and the brand link opens `/`, which closes the menu by the existing rule that every change of page closes it. Only the page below the backdrop is inert.
- Tab moves only through the top bar (`☰`, the brand link) and the side menu (its entries and the user box with `Promeni lozinku` and `Odjavi se`), never into the dimmed page.
- Escape, a tap on the backdrop, and choosing an entry close the menu and return focus to `☰`.
- A visible idle or absolute session warning, or the `Provera sesije` screen, stays usable above the open menu, and its controls join the Tab cycle as with dialogs, for example `☰` → brand link → menu entries → `Odjavi se` → `Nastavi sesiju` → `☰`; Shift+Tab mirrors this. Focus is never moved to the warning automatically. While focus is in a session warning, Escape leaves the menu open.

**Unchanged rules that still apply.** A centred dialog or the side panel dims and disables the whole screen behind it, the top bar included. An open narrow-screen menu still closes when the screen becomes wide.

## Acceptance criteria

- On each of `/`, `/lozinka`, `/vozaci`, and `/korisnici`, the top bar contains `☰` and the brand link, and the side menu contains no brand.
- The brand link points to `/` and has the accessible name `TransportManager – Početna stranica`; following it from another page opens the home page.
- On a narrow screen, Tab from `☰` moves to the brand link. On a wide screen `☰` is hidden and the brand link is the first focusable item in the top bar.
- On sign-in, the mandatory password change, and the start-up session screens, the brand is plain text, not a link.
- On each of the four pages, the breadcrumbs appear directly above the page title with the same parts as today (for example `Administracija › Korisnici`; `Promeni lozinku` alone on `/lozinka`), and the top bar contains no breadcrumbs. (Superseded on 2026-11-24 by the user's decision: instead, on each of the four pages nothing is shown above the page title, and neither the page nor the top bar shows breadcrumbs; see `docs/DESIGN.md`, "Application frame".)
- `/` and `/vozaci` show no `TransportManager` line above the title; no page inside the shared layout shows one.
- With the narrow-screen menu open: the top bar is not inert and the page below it is; a tap on `☰` closes the menu and focus is on `☰`; following the brand link opens `/` and closes the menu; Escape, a backdrop tap, and choosing an entry close the menu with focus on `☰`.
- With the narrow-screen menu open, Tab and Shift+Tab cycle only through `☰`, the brand link, the menu entries, and the user box, never into the dimmed page.
- With the narrow-screen menu open and a session warning visible, the warning's controls join the Tab cycle in the order above, focus is not moved to the warning automatically, and Escape while focus is in the warning leaves the menu open.
- With the narrow-screen menu open, the backdrop starts below the top bar, which stays visible.
- At a screen width of 320 px, `☰` and the whole brand (icon and `TransportManager`) fit on one line in the top bar, without clipping and without horizontal scrolling. If they do not fit, the implementation stops and reports it to the user instead of shrinking or shortening the brand, because that would be a new design decision.
- All existing layout, side-menu, session, and page tests pass, adjusted only where they addressed the brand in the side menu, the trail in the top bar, or the `TransportManager` line.

## Affected boundaries

- Frontend (shared layout, top bar, side menu, page heads of `/`, `/lozinka`, `/vozaci`, `/korisnici`, styles)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu
- Slice 01a — Make the local-zero session tests reliable
- Slice 03 — Show the user list in the new look

## Out of scope

- Shortening the breadcrumbs for deeper paths (deferred in `docs/DESIGN.md`, "Application frame").
- Making the breadcrumb parts links.
- (Both items above no longer apply since 2026-11-24: the breadcrumbs were removed, and the deferred matter was dropped from `docs/DESIGN.md`.)
- Any other restyle of `/` and `/vozaci`; the driver list's new look is Slice 10.
- Changes to the menu entries, their visibility, or the user box.
- The look of the screens without the side menu (Slice 02).

## Verification

- Frontend tests for: the brand link in the top bar (target, accessible name, Tab order on narrow and wide screens), no brand in the side menu, plain-text brand on the screens without the side menu, breadcrumbs directly above the title on each page and absent from the top bar (since 2026-11-24: no breadcrumbs on any page and nothing above the title), no `TransportManager` line on `/` and `/vozaci`, and the narrow-screen menu rules (top bar usable, page inert, `☰` toggle with focus return, brand link closes the menu, Tab cycle with and without a session warning, Escape in the warning).
- Manual check in a browser at 860 px or less: the menu opens below the top bar and the backdrop starts below it.
- Manual check at 320 px width (browser device emulation): `☰` and the whole brand fit on one line without clipping or horizontal scrolling.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Application frame" (decided on 2026-11-23 and 2026-11-24)
- `docs/DESIGN.md` — "Application look and navigation": "Side menu" (page change closes the menu, focus return), "Screens without the side menu" (plain-text brand)
- `docs/ui/maketa-korisnici.html` — visual reference only
