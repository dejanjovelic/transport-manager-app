# Slice 01 — Show every normal-session page in the shared layout with the side menu

## Goal

Every page of a normal session (`/`, `/lozinka`, `/vozaci`, `/korisnici`) appears inside one shared layout with the mockup's left side menu and top bar. Users move between pages through the menu instead of home-page links.

## What to build

**Shared look foundation.**
- Bundle the font and icons with the build, loading nothing from the internet: `@fontsource/inter` with only the weights 400, 500, 600, and 700 and the `latin-ext` subset, and `lucide-react` with each icon imported individually by name (no `DynamicIcon`, no `import *`). The font stack is `'Inter', 'Segoe UI', system-ui, sans-serif`. Mockup icon names that are outdated in the installed Lucide version are replaced by their current equivalents.
- Carry the mockup's colours, corner radii, shadows, button variants, and input look into shared SCSS variables, replacing the old look of buttons, inputs, and selects across the application. Body text is 14 px and input text 13 px on wide screens.
- One shared SCSS variable `$narrow-layout-max: 860px` used by every narrow-screen media query, and one matching TypeScript constant in `src/utils/`. A Vitest test reads the SCSS file and fails when the two values differ.
- In the narrow layout (860 px or less), every input, select, and textarea has text of at least 16 px.

**Layout and side menu.**
- The layout has the mockup's brand (blue square with the `truck` icon and `TransportManager`), the side menu, the top bar with the page trail (for example `Administracija › Korisnici`), and the content area. (Superseded on 2026-11-23: the brand moves from the side menu to a full-width top bar, and the trail moves into the page content above the title; see `docs/DESIGN.md`, "Application frame".)
- Menu entries, shown only for pages that exist and that the signed-in user may open: under `Glavni meni`, `Početna` and `Vozači` for every role; under `Administracija`, `Korisnici` for an administrator only (the heading appears only when it has an entry). The entry of the current page is highlighted. No disabled or "uskoro" entries.
- The user box at the bottom of the menu shows the initials (decorative, hidden from screen readers), the full name, and the role label (`Administrator`, `Operater`, `Posmatrač`), followed by `Promeni lozinku` (to `/lozinka`) and `Odjavi se`, which keeps the existing sign-out behavior.
- At 860 px or less, the menu is hidden and a menu button in the top bar opens it over the page with a dimmed backdrop. A tap on the backdrop, Escape, or choosing an entry closes it, and focus returns to the menu button. (Superseded on 2026-11-23 in one respect: the menu opens below the top bar, which stays visible above the dimmed page; see `docs/DESIGN.md`, "Application frame".)
- The `Skupi meni` button of the mockup is not built.

**Home page.** `/` keeps the heading `Dobro došli, {first name}.`, the background access check, and its message `Privatni sadržaj trenutno nije dostupan.`. Its links to `Promeni lozinku`, `Vozači`, and `Korisnici` and its sign-out button are removed; the page shows nothing else.

The pages' own content keeps its current structure in this slice; only the shared button, input, and typography look changes. The new user-list and driver-list content comes in Slices 03 and 10.

## Acceptance criteria

- `/`, `/lozinka`, `/vozaci`, and `/korisnici` render inside the shared layout; sign-in, `/promena-lozinke`, and the start-up session screens do not.
- An `Administrator` sees `Početna`, `Vozači`, and `Korisnici`; an `Operator` and a `Viewer` see `Početna` and `Vozači` and no `Administracija` heading.
- The current page's entry is highlighted; every entry navigates to its page.
- The user box shows the signed-in user's full name and role label; `Promeni lozinku` opens `/lozinka`; `Odjavi se` signs out as today.
- The home page no longer contains the three links or a sign-out button, and still shows the welcome heading and the access-check message on failure.
- At 860 px or less the menu opens from the menu button and closes on backdrop tap, Escape, or choosing an entry, with focus returning to the menu button. (Superseded on 2026-11-23 in one respect: the menu opens below the top bar, which stays visible; see `docs/DESIGN.md`, "Application frame".)
- The production build requests no font, icon, or script from an external host; Serbian letters `č`, `ć`, `š`, `đ`, `ž` render in Inter.
- The breakpoint test fails when the SCSS variable and the TypeScript constant differ.
- In the narrow layout every input, select, and textarea has text of at least 16 px.
- Route guards and the API still enforce access; an `Operator` who types `/korisnici` is still sent to `/`.

## Affected boundaries

- Frontend (layout, side menu, routes' shell, home page, shared styles, dependencies)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Restyling the sign-in, mandatory password-change, and session screens, the session warnings, and the centred dialogs (Slice 02)
- The new user-list and driver-list content (Slices 03, 04, 06, 09, 10)
- The `Vozila` menu entry (vehicles-and-drivers Slice 04)
- Collapsing the menu to icons (`Skupi meni`, not adopted)

## Verification

- Frontend tests for the menu entries per role, the highlighted entry, navigation, the user box, sign-out from the menu, the home page without links, the narrow-screen menu open and close behavior with focus return, and the breakpoint-value test.
- Update the existing home-page tests that check the removed links.
- Manual check in Edge or Chrome: with the network to external hosts blocked, the font and icons render; Serbian letters render in Inter; at 860 px or less fields do not trigger zoom on iOS Safari (or the 16 px size is confirmed in the browser's developer tools).
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Side menu", "Home page", "Font and icons", "Narrow-screen list layout" (breakpoint variable and constant), "Input text size", "Further mockup parts"
- `docs/ui/maketa-korisnici.html` — visual reference only
- `CONTEXT.md` — **Side menu**, **UI mockup**
