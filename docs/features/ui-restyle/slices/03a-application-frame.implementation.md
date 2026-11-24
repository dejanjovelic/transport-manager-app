# Slice 03a — Show the application frame: implementation record

## Pass 1 - 2026-11-24 - initial

### Implemented

Slice 03a, "Show the application frame: brand in the top bar, breadcrumbs above the title".

- Every normal-session page (`/`, `/lozinka`, `/vozaci`, `/korisnici`) shows a full-width top bar above the side menu and the content. On its left are `☰` and the brand. The brand is no longer at the top of the side menu.
- The brand in the top bar is a link to `/`. Its accessible name is `TransportManager – Početna stranica`. On the screens without the side menu, the brand stays plain text.
- The breadcrumbs are shown inside each page's white panel, as the element directly before the title. On `/korisnici` they come before the page head that holds the title and `Novi korisnik`. On `/lozinka` they are inside the card, above `Promena lozinke`. Their parts are the same as before, and they are not links.
- `/` and `/vozaci` no longer show the small `TransportManager` line above the title.
- Narrow screen with the menu open:
  - The menu and the dimmed backdrop start below the top bar.
  - Only the page is inert (ignores clicks and focus). The top bar and the menu stay usable.
  - `☰` now also closes an open menu.
  - Following the brand link is a page change, so it closes the menu and returns focus to `☰` by the existing rule.
  - Escape now also closes the menu while focus is in the top bar.
  - Tab and Shift+Tab wrap through the top bar, the menu entries, the user box, and the controls of a visible session warning. They never enter the dimmed page.
- The top bar stays in place while the page scrolls. It sits above the narrow menu and its backdrop and below dialogs, so a centred dialog still dims it.

### Decisions

None were opened in this pass. In the preview the user accepted three points (2026-11-24):

- The breadcrumbs go inside the white panel, directly before the title. This is derived from the slice wording, "directly above the page title".
- The sticky top bar is confirmed and gets its own style test and manual step.
- The brand-link test checks that focus returns to `☰`. This follows the rule that every change of page closes the menu and returns focus to the menu button (`docs/DESIGN.md`, "Side menu").

No design record needed updating.

### Changed files

- `TransportManager-fe/src/layouts/AppLayout.tsx`
  - The top bar (`☰` and the brand link) moves out of the page column and comes first, above a new workspace that holds the side menu, the backdrop, and the page. Only the page column is inert while the narrow menu is open.
  - `☰` toggles the menu.
  - The keyboard handler for the open menu now also wraps Tab and Shift+Tab through the top bar, the menu, and the session warnings, and closes on Escape from the top bar. It does nothing while the layout is inert (for example during `Provera sesije`).
  - The trail rendering is removed.
- `TransportManager-fe/src/components/Brand.tsx`: an optional `homeLink` mode renders the brand as a link to `/` with the required accessible name. Without it, the brand stays a plain `div`.
- `TransportManager-fe/src/components/Breadcrumbs.tsx` (new): renders the current page's trail from the existing `pageTrail`, with the same markup and parts as the old top-bar trail.
- `TransportManager-fe/src/utils/focusables.ts` (new): the "controls Tab can reach" helper, moved unchanged from `Dialog.tsx`, plus the wrap-around step. Both are now shared by the dialog and the layout.
- `TransportManager-fe/src/components/Dialog.tsx`: uses the shared helper. Its behavior is unchanged.
- `TransportManager-fe/src/layouts/menuEntries.ts`: the `pageTrail` comment now describes the breadcrumbs. No code change.
- `TransportManager-fe/src/pages/PrivateHomePage.tsx` and `TransportManager-fe/src/pages/DriversPage.tsx`: the `TransportManager` line is replaced by `<Breadcrumbs />`.
- `TransportManager-fe/src/pages/UsersPage.tsx`: `<Breadcrumbs />` before the page head.
- `TransportManager-fe/src/pages/PasswordChangePage.tsx`: `<Breadcrumbs />` before the title inside the card.
- `TransportManager-fe/src/styles/_layout.scss`
  - The layout becomes a column: the sticky top bar, then the workspace.
  - The wide side menu is sticky below the top bar.
  - The narrow menu and backdrop start at the top bar's height (60 px).
  - The top bar gets `z-index: 26`: above the menu (25) and the backdrop (24), below dialogs (30).
  - Brand link styles (no underline, focus outline) and `.breadcrumbs` (the old trail styles plus 8 px below).
  - The top bar padding now matches the mockup: `0 20px 0 16px`, and `0 12px` on a narrow screen. It was `0 24px` and `0 14px`.
- Tests: see the next section.
- Record: `docs/features/ui-restyle/slices/03a-application-frame.implementation.md` (this file).

### Tests added or changed

- `TransportManager-fe/src/layouts/AppLayout.test.tsx`
  - Changed: the "inside the layout" test, for all four pages. `☰` and the brand link are in the top bar. The link points to `/` and has the exact name. The truck square is hidden from screen readers. The side menu contains no brand.
  - Added, for all four pages: the breadcrumbs are the element directly before the title (or before the page head on `/korisnici`). They have the expected parts, with the last one in bold, and no links. The top bar has no breadcrumbs. The page has no `TransportManager` text and no `.eyebrow` line.
  - Added: following the brand link from `/vozaci` opens the home page.
  - Added: Tab moves from `☰` to the brand link, and the top bar's focusable items are exactly `☰` and the brand link.
  - Added, narrow menu:
    - only the page is inert, not the top bar or the menu;
    - a second tap on `☰` closes the menu with focus on `☰`;
    - following the brand link from `/vozaci` and from `/` closes the menu, opens `/`, and returns focus to `☰`;
    - Escape from the top bar closes the menu with focus on `☰`;
    - on `/korisnici`, which has its own buttons, a full Tab and Shift+Tab round reaches exactly `☰`, the brand link, the three entries, `Promeni lozinku`, and `Odjavi se`, in order.
  - Added, narrow menu with the idle warning: focus stays on `Početna` when the warning appears. Then `Odjavi se` → `Nastavi sesiju` → `☰` → brand link with Tab, and the reverse with Shift+Tab, while the menu stays open.
  - Changed: the existing "Escape in the session warning" test uses the new shared helper for its setup. Its assertions are unchanged.
  - Kept: the backdrop, Escape, entry choice, plain-text Escape, and Back/Forward tests. They still pass unchanged, so those ways of closing still return focus to `☰`.
- `TransportManager-fe/src/layouts/sideMenuStyles.test.ts`: added checks of the compiled CSS, because jsdom applies no styles:
  - the top bar is `sticky` at `top: 0` and 60 px high;
  - `☰` is `display: none` on a wide screen and `inline-flex` on a narrow one;
  - the narrow menu and backdrop start at 60 px, and the menu's height is `calc(100% - 60px)`;
  - the top bar's z-index is above the menu and backdrop and below 30;
  - the wide side menu is sticky at 60 px.
- `TransportManager-fe/src/routes/ScreensWithoutMenu.test.tsx`: the shared brand check for the sign-in, mandatory password change, and start-up screens also checks that the brand is a plain `div` with no link inside or around it.

### Verification performed

All checks ran in the working tree, from `C:\` (upper-case drive letter), on the final code.

| Check | Result |
|---|---|
| `npx tsc -b` (after the main edits) | PASS |
| Focused: `npx vitest run src/layouts src/routes/ScreensWithoutMenu.test.tsx src/pages/PrivateHomePage.test.tsx src/pages/DriversPage.test.tsx src/pages/PasswordChangePage.test.tsx` | PASS, 72/72 |
| `npx vitest run src/layouts`, 3 runs (one test uses a fake clock) | PASS 3/3, 41/41 each |
| Mutation M1: Tab not captured while the menu is open | caught: 2 tests fail |
| Mutation M2: session warning left out of the Tab cycle | caught: 1 test fails |
| Mutation M3: `☰` only opens | caught: 1 test fails |
| Mutation M4: Escape from the top bar ignored | caught: 1 test fails |
| Mutation M5: no close handler on the brand link | survived. The handler was redundant, because following the link is a page change. It was removed, so the brand relies on the page-change rule the design names. |
| Mutation M6: a page change no longer closes the menu | caught: both brand-link menu tests fail |
| `npm run build` (`check:api`, `tsc -b`, `vite build`) | PASS |
| `npm run lint` | PASS |
| `npm test`, final run after the last edit | PASS, 26 files, 487/487, 91.8 s |

Mutations M1 to M5 were applied by a script that restored the original text and compared file hashes ("identical"). M6 was restored and checked the same way. A first attempt at the mutations, started from Git Bash, ran no tests. Its results were discarded and the run was repeated from PowerShell.

**Full-suite timeouts.** Before the final run, the full suite ran 5 times on the branch:

- Runs 1 and 2: 7 and 1 failures.
- Run 3: passed.
- Run 4: 11 failures, 176 s.
- Run 5: passed.

Every failure was a 5-second test timeout or a lookup that never found the welcome text. They were spread over files such as `SessionLoss.test.tsx`, `SessionLifetimeMonitor.test.tsx`, `UsersPage.test.tsx`, `PasswordChangePage.test.tsx`, and `App.test.tsx`. Slices 01, 01a, and 03 recorded the same pattern.

To separate the change from the machine, the suite then ran on an unchanged copy of `master`, exported with `git archive` into the scratchpad, alternating with the branch:

| Run | Code | Result | Duration |
|---|---|---|---|
| 1 | `master` | 6 failed / 471 | 150.6 s |
| 2 | branch | 487 passed | 91.4 s |
| 3 | `master` | 471 passed | 89.9 s |
| 4 | branch | 487 passed | 91.8 s |

`master` fails the same way when the machine is slow, and the branch takes the same time as `master` when it is not. So the timeouts already exist on `master` and depend on load. This slice doesn't cause them. The export was deleted afterwards. Its `node_modules` link was removed first, and the real `node_modules` was checked to be intact.

**Artifacts:**
- The ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` was overwritten.
- Test logs and the mutation script are in the session scratchpad.
- No database was touched.

Manual browser checks: NOT VERIFIED, see the script below.

### Acceptance criteria status

1. Top bar on all four pages has `☰` and the brand link; the side menu has no brand: PASS. Covered by the "inside the layout" test for all four pages.
2. The brand link points to `/`, has the accessible name `TransportManager – Početna stranica`, and opens the home page from another page: PASS. Covered by the same test and by "opens the home page from the brand link".
3. Tab order:
   - Narrow screen, Tab from `☰` to the brand link: PASS (Tab test).
   - Wide screen, `☰` hidden and the brand link first in the top bar: PASS for the structure and the compiled CSS (the top bar holds only `☰` and the brand link, and `☰` is `display: none` outside the narrow query). Real rendering: NOT VERIFIED (manual step 4).
4. Plain-text brand on the screens without the side menu: PASS (`ScreensWithoutMenu.test.tsx`, all four screens).
5. Breadcrumbs directly above the title on each page with the same parts, none in the top bar: PASS. The breadcrumbs test runs for all four pages.
6. No `TransportManager` line on `/` and `/vozaci`, and none on any page in the layout: PASS (the same test, all four pages).
7. Narrow menu: top bar not inert while the page is, `☰` closes with focus on `☰`, brand link opens `/` and closes the menu, and Escape, a backdrop tap, and choosing an entry close it with focus on `☰`: PASS (inert, toggle, brand-link, Escape, backdrop, and entry tests). In a real browser: NOT VERIFIED (manual steps 7 to 10).
8. Tab and Shift+Tab cycle only through the top bar, the menu entries, and the user box: PASS (the full-round test on `/korisnici`).
9. Session warning: its controls join the cycle in order, focus is not moved to it, and Escape in it leaves the menu open: PASS (the warning cycle test and the existing Escape test).
   - Not covered by a test: `Provera sesije` with the menu open. During `Provera sesije` the whole layout is inert, so the menu's keyboard handler does nothing and Tab reaches only that screen. The code checks for this, but no test drives it.
10. Backdrop starts below the top bar, which stays visible: PASS for the compiled CSS. Real rendering: NOT VERIFIED (manual step 8).
11. At 320 px, `☰` and the whole brand fit on one line without clipping or horizontal scrolling: NOT VERIFIED (manual step 12). Estimate: about 245 px of the 320 px.
12. Existing tests pass, adjusted only where they addressed the brand in the side menu, the trail in the top bar, or the `TransportManager` line: PASS. Final full run 487/487. Only the "inside the layout" assertion and the trail lookup changed, plus the setup of one existing test, which now uses the shared helper with the same assertions.
- Added at approval: the top bar stays in place while the page scrolls. PASS for the compiled CSS (`sticky`, `top: 0`). Real rendering: NOT VERIFIED (manual step 11).

#### Manual test script

This script changes no data. It only opens pages, the menu, and links, so no database backup is needed. It needs an active Administrator account. If none exists, create one first with `dotnet run --project TransportManager-be/TransportManager.Api -- --bootstrap-admin`.

1. In a terminal at the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the API is listening on `https://localhost:7155`.
2. In a second terminal in `TransportManager-fe`, run `npm run dev`.
   Expected: Vite is running on `https://localhost:5173`.
3. In Edge or Chrome, with the window wider than 860 px, open `https://localhost:5173` and sign in on `Prijava` as the administrator.
   Expected: the home page `Dobro došli, {first name}.` opens.
4. Look at the top of the window.
   Expected:
   - A white bar runs across the full width, above the side menu and the page.
   - At its left edge is the blue truck square and `TransportManager`. No `☰` is shown.
   - The side menu starts below the bar and has no brand at its top.
5. Look at the white panel of the home page.
   Expected:
   - The small grey trail `Glavni meni › Početna` is directly above the heading, inside the panel.
   - There is no `TransportManager` line above the heading.
6. Click `Korisnici` in the side menu, then `Vozači`, then `Promeni lozinku` in the user box.
   Expected:
   - `/korisnici` shows `Administracija › Korisnici` above `Korisnici`.
   - `/vozaci` shows `Glavni meni › Vozači` above `Vozači`, with no `TransportManager` line.
   - `/lozinka` shows `Promeni lozinku` inside the card, above `Promena lozinke`.
7. Press F12, then Ctrl+Shift+M (device toolbar). Choose `Dimensions: Responsive` and set 800 × 600. Stay on `/lozinka` from step 6; do not reload.
   Expected:
   - `☰` is shown left of the brand.
   - The side menu is hidden.
8. Click `☰`.
   Expected:
   - The menu slides in below the bar.
   - The bar stays fully visible and not dimmed.
   - The dimmed area starts at the bar's bottom edge, not at the top of the window.
9. Click `☰` again.
   Expected: the menu closes and the dimmed area disappears.
10. Click `☰`, then click the brand `TransportManager` in the bar.
    Expected: the home page opens and the menu is closed.
11. Click `☰`, then `Promeni lozinku`. Set the size to 375 × 600. Scroll the page down with the mouse wheel.
    Expected:
    - The page content moves up.
    - The bar with `☰` and the brand stays at the top of the window.
12. Click `☰`, then `Početna`. Set the size to 320 × 640.
    Expected:
    - `☰`, the truck square, and the whole word `TransportManager` are on one line in the bar, with nothing cut off.
    - Shift+mouse wheel over the bar moves nothing sideways, and there is no horizontal scroll bar.
    - If this fails, report it; the slice does not shrink or shorten the brand.
13. Close the developer tools. Press Ctrl+C in both terminals.
    Expected: both processes stop.

### Scope check

The change stayed inside the slice: the frame, the brand link, the breadcrumbs, the four page heads, the narrow-menu keyboard rules, and their tests.

Small additions within the slice:
- The focus helper moved from `Dialog.tsx` to `src/utils/`, so the layout reuses it instead of copying it. The dialog's behavior is unchanged.
- The top bar padding now matches the mockup.

Left out, as the slice requires: shortening deeper breadcrumbs, breadcrumb links, any other restyle of `/` and `/vozaci`, menu entry and user box changes, and the screens without the side menu.

### Remaining issues

- Intermittent full-suite timeouts under machine load. They also occur on `master` (see Verification performed) and are not caused by this slice.
- No test drives `Provera sesije` with the narrow menu open (see criterion 9).
- The manual browser checks are not yet done.

### Git state

- Working branch: `claude/ui-restyle-application-frame`.
- Base: `master` at `8125feca8906fffd0dbed172900a07743b6faf2a`. HEAD is the same commit.
- The working tree contains only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The remaining items are the manual browser checks and the pre-existing load-dependent timeouts. Neither hides a known defect.

## Pass 2 - 2026-11-24 - correction: breadcrumbs removed

### Contract

A design change by the user before review (2026-11-24): remove the breadcrumbs from every page inside the application frame. The reason: the application has at most two levels, the highlighted side-menu entry already shows where the user is, and on `/lozinka` the breadcrumbs had a single part identical to the page title. Nothing else in the frame changes. The slice needs a new review after this pass.

### Implemented

- No page inside the shared layout (`/`, `/lozinka`, `/vozaci`, `/korisnici`) shows breadcrumbs, neither above the title nor in the top bar. The title (on `/korisnici`, the page head with the title and `Novi korisnik`) is now the first element of its white panel or card.
- Unchanged from Pass 1: the top bar, the brand link, no `TransportManager` line, and all narrow-menu rules.
- Not affected (checked before the change): the breadcrumbs were a plain `div` with no link, heading, landmark, or accessible name, so the Tab order, the headings, and the names a screen reader announces are the same as before.

### Decisions

- Remove the breadcrumbs (the user, 2026-11-24). Recorded in `docs/DESIGN.md`, "Application frame", with the date and the reason. The deferred matter about shortening deeper breadcrumbs was removed.
- Three follow-up questions, answered by the user on 2026-11-24:
  - The mockup still shows breadcrumbs. This is recorded as a new item in the list of known mockup differences in `docs/DESIGN.md`. Under "Further mockup parts", the page trail moved from the adopted parts to the parts not adopted. The mockup file is unchanged.
  - The slice file `03a-application-frame.md` marks its breadcrumb requirements as superseded with dated notes (goal, "Breadcrumbs" section, the acceptance criterion, the two out-of-scope items, and verification). The term "Breadcrumbs" was removed from `CONTEXT.md`. Slice 10's "Blocked by" note no longer mentions breadcrumbs.
  - This record gets this correction pass; Pass 1 stays unchanged as history.

### Changed files

- `TransportManager-fe/src/components/Breadcrumbs.tsx`: deleted.
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`, `DriversPage.tsx`: `<Breadcrumbs />` and its import removed. The removed `TransportManager` line stays removed.
- `TransportManager-fe/src/pages/UsersPage.tsx`, `PasswordChangePage.tsx`: `<Breadcrumbs />` and its import removed. Both files are now identical to `master`.
- `TransportManager-fe/src/layouts/menuEntries.ts`: `pageTrail` removed; nothing used it any more. `passwordChangeEntry` stays, the side menu uses it.
- `TransportManager-fe/src/styles/_layout.scss`: the `.breadcrumbs` styles removed.
- `TransportManager-fe/src/layouts/AppLayout.tsx`: the comment no longer mentions breadcrumbs. No code change.
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`: see the next section.
- `docs/DESIGN.md`, `CONTEXT.md`, `docs/features/ui-restyle/slices/03a-application-frame.md`, `docs/features/ui-restyle/slices/10-driver-list-in-new-look.md`: see Decisions.
- Record: this file.

### Tests added or changed

- `TransportManager-fe/src/layouts/AppLayout.test.tsx`
  - Changed, for all four pages: the breadcrumbs test is now "shows nothing above the title". The title (or the page head on `/korisnici`) has no element before it. The page still has no `TransportManager` text and no `.eyebrow` line.
  - Changed: "highlights only the entry of the current page" no longer checks the breadcrumbs. Its menu checks are unchanged.
  - Changed: "navigates to every page from its entry and updates the trail" is now "navigates to every page from its entry". The breadcrumb checks were removed; the heading and highlighted-entry checks are unchanged.
  - Removed: the `trail` lookup helper.
  - Test count unchanged: 487.

### Verification performed

All checks ran in the working tree, from `C:\` (upper-case drive letter), on the final code.

| Check | Result |
|---|---|
| `npm test`, run 1 | FAIL: 9 of 487, all `Test timed out in 5000ms`, in `DriversPage.test.tsx` (1), `PasswordChangePage.test.tsx` (6), and `UsersPage.test.tsx` (2). Duration 141.9 s, against about 91 s in a normal run. |
| `npx vitest run` on those three files and `src/layouts` | PASS, 5 files, 125/125, 33.4 s |
| `npm test`, run 2, after the last code edit | PASS, 26 files, 487/487, 95.7 s |
| `npm run build` (`check:api`, `tsc -b`, `vite build`) | PASS |
| `npm run lint` | PASS |
| Mutation: a trail `div` put back before the `/lozinka` title | caught: "shows nothing above the title of /lozinka" fails. The file was restored and `git status` shows it identical to `master`. |

Run 1's failures are the load-dependent timeouts described in Pass 1. They occur on `master` too, and no failing test touches the removed breadcrumbs. Not repeated from Pass 1: the six narrow-menu mutations and the `master` comparison, because this pass does not change the layout or the menu's keyboard code.

**Artifacts:** the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` was overwritten. The log of run 1 is in the session scratchpad. No database was touched.

Manual browser checks: NOT VERIFIED, see the script below.

### Acceptance criteria status

1. Top bar with `☰` and the brand link, no brand in the side menu: PASS (unchanged test, all four pages).
2. Brand link target, name, and opening `/`: PASS (unchanged tests).
3. Tab order: narrow screen PASS (Tab test). Wide screen PASS for the structure and the compiled CSS. Real rendering: NOT VERIFIED (manual step 4).
4. Plain-text brand on the screens without the side menu: PASS (`ScreensWithoutMenu.test.tsx`).
5. Breadcrumbs, superseded on 2026-11-24: no page shows breadcrumbs, and nothing is shown above the title: PASS. The changed test runs for all four pages and caught the mutation.
6. No `TransportManager` line on any page in the layout: PASS (the same test).
7. Narrow menu (top bar usable, page inert, `☰` toggle, brand link, Escape, backdrop, entry): PASS (unchanged tests). In a real browser: NOT VERIFIED (manual steps 7 to 10).
8. Tab and Shift+Tab cycle only through the top bar, the entries, and the user box: PASS (unchanged full-round test).
9. Session warning in the Tab cycle, no automatic focus move, Escape leaves the menu open: PASS (unchanged tests). `Provera sesije` with the menu open is still not driven by a test.
10. Backdrop below the top bar: PASS for the compiled CSS. Real rendering: NOT VERIFIED (manual step 8).
11. 320 px fit: NOT VERIFIED (manual step 12).
12. Existing tests pass, adjusted only where they addressed the brand, the trail, or the `TransportManager` line: PASS. Final full run 487/487. This pass changed only the trail checks.
- Added at approval, sticky top bar: PASS for the compiled CSS. Real rendering: NOT VERIFIED (manual step 11).

#### Manual test script

This script replaces the one in Pass 1. It changes no data. It only opens pages, the menu, and links, so no database backup is needed. It needs an active Administrator account. If none exists, create one first with `dotnet run --project TransportManager-be/TransportManager.Api -- --bootstrap-admin`.

1. In a terminal at the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the API is listening on `https://localhost:7155`.
2. In a second terminal in `TransportManager-fe`, run `npm run dev`.
   Expected: Vite is running on `https://localhost:5173`.
3. In Edge or Chrome, with the window wider than 860 px, open `https://localhost:5173` and sign in on `Prijava` as the administrator.
   Expected: the home page `Dobro došli, {first name}.` opens.
4. Look at the top of the window.
   Expected:
   - A white bar runs across the full width, above the side menu and the page.
   - At its left edge is the blue truck square and `TransportManager`. No `☰` is shown.
   - The side menu starts below the bar and has no brand at its top.
5. Look at the white panel of the home page.
   Expected:
   - The heading `Dobro došli, {first name}.` is the first line in the panel. Nothing is above it: no grey `Glavni meni › Početna` and no `TransportManager` line.
   - `Početna` is highlighted in the side menu.
6. Click `Korisnici` in the side menu, then `Vozači`, then `Promeni lozinku` in the user box.
   Expected:
   - `/korisnici`: the first line of the panel is the title `Korisnici` with `Novi korisnik` on the same line. `Korisnici` is highlighted in the side menu.
   - `/vozaci`: the first line of the panel is the title `Vozači`, with no `TransportManager` line. `Vozači` is highlighted.
   - `/lozinka`: the first line of the card is the title `Promena lozinke`.
   - On none of these pages is a grey trail with `›` shown, neither in the bar nor in the page.
7. Press F12, then Ctrl+Shift+M (device toolbar). Choose `Dimensions: Responsive` and set 800 × 600. Stay on `/lozinka` from step 6; do not reload.
   Expected:
   - `☰` is shown left of the brand.
   - The side menu is hidden.
8. Click `☰`.
   Expected:
   - The menu slides in below the bar.
   - The bar stays fully visible and not dimmed.
   - The dimmed area starts at the bar's bottom edge, not at the top of the window.
9. Click `☰` again.
   Expected: the menu closes and the dimmed area disappears.
10. Click `☰`, then click the brand `TransportManager` in the bar.
    Expected: the home page opens and the menu is closed.
11. Click `☰`, then `Promeni lozinku`. Set the size to 375 × 600. Scroll the page down with the mouse wheel.
    Expected:
    - The page content moves up.
    - The bar with `☰` and the brand stays at the top of the window.
12. Click `☰`, then `Početna`. Set the size to 320 × 640.
    Expected:
    - `☰`, the truck square, and the whole word `TransportManager` are on one line in the bar, with nothing cut off.
    - Shift+mouse wheel over the bar moves nothing sideways, and there is no horizontal scroll bar.
    - If this fails, report it; the slice does not shrink or shorten the brand.
13. Close the developer tools. Press Ctrl+C in both terminals.
    Expected: both processes stop.

### Scope check

The change removed only the breadcrumbs: the component, its four uses, its helper, its styles, and their tests, plus the documents listed under Decisions. The top bar, the brand link, the narrow-menu rules, and the focus helper are unchanged.

### Remaining issues

- Intermittent full-suite timeouts under machine load (run 1 above). They also occur on `master` and are not caused by this slice.
- No test drives `Provera sesije` with the narrow menu open (criterion 9).
- The manual browser checks are not yet done.

### Git state

- Working branch: `claude/ui-restyle-application-frame`.
- Base: `master` at `8125feca8906fffd0dbed172900a07743b6faf2a`. HEAD is the same commit.
- Before this pass the working tree matched the Pass 1 file list; there was no unrecorded change.
- No commit, push, or merge was done.

### Handoff

Ready for a new review-slice. The remaining items are the manual browser checks and the pre-existing load-dependent timeouts.

## Pass 3 - 2026-11-24 - correction: space between the top bar and the content

### Contract

A defect the user found in the manual browser check: on every page inside the frame (`/`, `/korisnici`, `/vozaci`, `/lozinka`) the white panel or card sat directly against the top bar, with no space between them (wide screen). The mockup's content area (`.content` in `docs/ui/maketa-korisnici.html`) has a padding of 24 px on a wide screen and `16px 14px 24px` at 860 px or less. The fix belongs in the shared frame, not in each page. The slice needs a new review after this pass.

### Cause

Pass 2 introduced the defect. The script that removed the `.breadcrumbs` styles from `_layout.scss` also removed the rule right after them, `.app-layout__content` (`flex: 1`, `min-width: 0`, `padding: 24px`). That rule existed on `master` and through Pass 1. Its narrow-screen padding (`16px 14px 24px`) stayed. So the wide screen lost all its space around the content, and both screen sizes lost `flex: 1` and `min-width: 0`. The diff against `master` was checked: no other rule was lost.

No test checked the content padding. jsdom applies no styles, so the layout tests could not notice.

### Implemented

- `TransportManager-fe/src/styles/_layout.scss`: `.app-layout__content` is restored unchanged, in its old place after the top bar. The diff against `master` no longer touches it. One rule in the shared frame applies to all four pages; no page was changed.

### Decisions

None. The fix restores the rule `master` already had, and it matches the mockup's values.

### Tests added or changed

- `TransportManager-fe/src/layouts/sideMenuStyles.test.ts`, added "keeps the mockup's space between the top bar and the page content on wide and narrow screens". It checks the compiled CSS: outside the narrow query the content has `padding: 24px`, `flex: 1` and `min-width: 0`, and inside it `padding: 16px 14px 24px`.
  - Before the fix it failed: no `.app-layout__content` rule was found outside the narrow query.
  - Two of the test's own expected values first had the wrong form: jsdom writes `flex: 1` as `1 1 0%` and `min-width: 0` as `0px`. They were corrected; the style was not changed for them.

### Verification performed

From `C:\` (upper-case drive letter), on the final code.

| Check | Result |
|---|---|
| New style test before the fix | FAIL, as expected (`expected undefined to be '24px'`) |
| `npm test` after the fix | PASS, 26 files, 488/488, 83.5 s |
| `npm run build` | PASS |
| `npm run lint` | PASS |

Manual browser checks: NOT VERIFIED after this fix. Repeat the Pass 2 script, with the extra check below.

### Acceptance criteria status

Criteria 1 to 12 are as in Pass 2; this pass changes no behavior they cover. Criterion 12 (existing tests pass): PASS, 488/488.

### Manual test script

Use the Pass 2 script, with one more check in steps 5, 6 and 7:

- Steps 5 and 6 (wide screen): on each page there is a clear grey gap of about 24 px between the bottom of the top bar and the top of the white panel or card. There is the same gap to the left, next to the side menu.
- Step 7 (800 px): the gap above the panel is a little smaller (about 16 px), with about 14 px at the sides.

### Remaining issues

- The intermittent full-suite timeouts under load, as in Pass 2.
- No test drives `Provera sesije` with the narrow menu open.
- The manual browser checks are not yet done after this fix.

### Git state

- Branch `claude/ui-restyle-application-frame`, HEAD `8125feca8906fffd0dbed172900a07743b6faf2a` (`master`).
- Changed in this pass: `_layout.scss`, `sideMenuStyles.test.ts`, and this record.
- No commit, push, or merge was done.

### Handoff

Ready for the manual check and then a new review-slice.

## Pass 4 - 2026-11-24 - correction: /lozinka scrolls although its card fits

### Contract

The user's manual check (2026-11-24): every step of the Pass 2 script passed, including the Pass 3 content spacing at a wide size and at 800 px. One new defect: `/lozinka` shows a vertical scroll bar although its card fits on the screen. A page with this little content must not scroll, on a wide screen or at 860 px or less. The card's look stays unchanged. The slice needs a new review after this pass.

### Cause

`/lozinka` is wrapped in `auth-page`. That wrapper belongs to the full-screen pages without the menu, and it is at least one window tall (`min-height: 100vh`). Inside the frame it is placed below the top bar (60 px) and inside the content area's padding (24 px above and below on a wide screen, 16 px and 24 px on a narrow one). So the page was 108 px (narrow: 100 px) taller than the window, however small the card.

Not new in slice 03a: it has existed since slice 01 put `/lozinka` into the shared layout. On `master` the wrapper has the same height, the top bar is above it in the page column, and `.app-layout__content` has the same 24 px padding. This was derived from the stylesheets on `master` and on the branch. `master` was not opened in a browser.

Other pages inside the frame: `/`, `/vozaci`, and `/korisnici` use `private-page`, which the frame already sets to `min-height: 0`. They are only as tall as their content, so they scroll only when their content does not fit. `/lozinka` is the only page in the frame that uses `auth-page`.

### Implemented

- `TransportManager-fe/src/styles/_layout.scss`: inside the frame only (`.app-layout .auth-page`), the wrapper's minimum height is the window minus the top bar and the content padding. That is `calc(100vh - 108px)` on a wide screen and `calc(100vh - 100px)` at 860 px or less. Sass computes the sum from `$header-height`.
- Unchanged: the card itself (width, padding, border, shadow), the wrapper's own padding, and the centring. The sign-in, mandatory password change, and start-up screens are outside `.app-layout`, so they keep `min-height: 100vh`.
- Visible consequence: the card is still centred, now in the visible space below the top bar instead of in a box taller than the window. So it sits about 54 px higher (narrow: 50 px). No other position was chosen.

### Decisions

None opened. The card keeps its placement rule (centred). Only the height of the box it is centred in changed, so it ends at the window's bottom edge.

### Tests added or changed

- `TransportManager-fe/src/layouts/sideMenuStyles.test.ts`, added "fits the full-screen card page /lozinka into the space below the top bar, so it does not scroll". It checks the compiled CSS: `min-height: calc(100vh - 108px)` outside the narrow query, and `calc(100vh - 100px)` inside it.
  - Before the fix it failed: no such rule existed.
  - A first version of the fix wrote `calc(100vh - 60px - 48px)`. Sass compiled it correctly, but jsdom serialized it as `calc(100vh - 48px + 60px)`. The rule now lets Sass add the numbers, so the CSS holds one subtraction and the test reads the value directly.
- jsdom computes no layout, so no test measures the real page height. The manual steps below cover that.

### Verification performed

From `C:\` (upper-case drive letter), on the final code.

| Check | Result |
|---|---|
| New style test before the fix | FAIL, as expected (`expected undefined to be 'calc(100vh - 108px)'`) |
| `npx sass` on `_layout.scss` | `calc(100vh - 108px)` and, in the narrow query, `calc(100vh - 100px)` |
| `npm test` | PASS, 26 files, 489/489, 46.2 s |
| `npm run build` | PASS |
| `npm run lint` | PASS |

Manual browser checks of this fix: NOT VERIFIED.

### Acceptance criteria status

Criteria 1 to 12 are as in Pass 2; this pass changes no behavior they cover. Criterion 12 (existing tests pass): PASS, 489/489.

### Manual steps to repeat

Start the application as in Pass 2, steps 1 to 3. Then:

1. Wide window (more than 860 px, at least about 750 px high). Click `Promeni lozinku` in the user box.
   Expected: no vertical scroll bar. The mouse wheel over the page moves nothing. The card looks as before and is centred in the grey area below the top bar, with at least 24 px of grey above and below it.
2. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive` and set 800 × 800.
   Expected: the same as step 1. The space above the card is a little smaller.
3. Set 800 × 500, which is lower than the card.
   Expected: now the page scrolls, because the card does not fit. Scroll down: the card's bottom edge and its button are fully visible, followed by grey space.
4. Click `☰`, then `Početna`, then `☰`, then `Vozači`, at 800 × 800 and again at a wide size.
   Expected: neither page has a vertical scroll bar while its content fits.
5. Sign out, and look at the sign-in page at a wide size and at 800 × 800.
   Expected: unchanged from before: the card is centred in the whole window, without a scroll bar.
6. Close the developer tools. Press Ctrl+C in both terminals.

Pass 2 step 11 scrolls `/lozinka` at 375 × 600. It still works, because the card is taller than that window, so the page still scrolls there.

### Remaining issues

- On a real phone, `100vh` includes the area behind the browser's address bar, so `/lozinka` can still scroll slightly there. The whole application already uses `100vh` (for example the page body and the layout). This pass does not change that unit.
- The intermittent full-suite timeouts under load, as in Pass 2.
- No test drives `Provera sesije` with the narrow menu open.

### Git state

- Branch `claude/ui-restyle-application-frame`, HEAD `8125feca8906fffd0dbed172900a07743b6faf2a` (`master`).
- Changed in this pass: `_layout.scss`, `sideMenuStyles.test.ts`, and this record.
- No commit, push, or merge was done.

### Handoff

Ready for the manual steps above and then a new review-slice.

## Manual verification results - 2026-11-24

Reported by the user. No code was changed for this entry.

### Pass 2 script, with the Pass 3 spacing checks

All steps passed, including the content spacing from Pass 3 at a wide size and at 800 px. The one problem found, `/lozinka` scrolling although its card fits, was fixed in Pass 4.

### Pass 4 steps

All five steps passed, at browser zoom 100%.

1. At 1280 × 800 (device mode), `/lozinka` has no scroll bar. The card is unchanged and centred below the top bar: PASS.
2. At 800 × 800, no scroll bar: PASS.
3. At 800 × 500 the page scrolls, and the card's button is fully visible: PASS. Also confirmed on the user's laptop: the window is 695 px high and the card with the frame needs 746 px, so the page scrolls, as expected.
4. `Početna` and `Vozači` have no scroll bar at 800 × 800 or at a wide size: PASS.
5. The sign-in page is unchanged, with the card centred in the whole window: PASS.

The user accepted the higher position of the card on `/lozinka` (about 54 px higher on a wide screen).

### Status

- Every manual check of slice 03a has now passed, including all the criteria Pass 2 marked as NOT VERIFIED in the browser: 3 (wide screen), 7, 10, 11, and the sticky top bar.
- Still open: the load-dependent full-suite timeouts and the missing test for `Provera sesije` with the narrow menu open (see Pass 4, "Remaining issues").
- Next: a new review-slice.

## Pass 5 - 2026-11-24 - correction: test for the session check screen over the open narrow menu

### Contract

Review 1 (2026-11-24, `CHANGES REQUIRED`), the one required finding: no permanent test shows that, while the narrow menu is open, the `Provera sesije` screen keeps Tab and Escape. Add only that test, show that it fails when the inert guard in the menu's keyboard handler is removed, and change no app code. At approval the user changed the Tab assertion: check what the rule requires (the layout does not prevent the Tab key, and focus is not inside the side menu afterwards), not that focus stays on a particular button, so the test does not depend on how the key is sent.

### Implemented

A test that sets up a narrow menu and lets `Provera sesije` appear over it. The app code is unchanged.

### Decisions

None opened. The user's change to the Tab assertion was made at approval (see Contract).

### Changed files

- `TransportManager-fe/src/layouts/AppLayout.test.tsx`: one new test and `fireEvent` added to the import.
- `docs/features/ui-restyle/slices/03a-application-frame.implementation.md`: this entry.

### Tests added or changed

`AppLayout.test.tsx`, group "menu on a narrow screen with the session warning", new test "leaves Tab and Escape to the session check screen while the layout is inert":

1. Opens the menu on `/` with a 180-second idle lifetime, switches the test server offline, and advances the clock 185 s, so the idle deadline passes without a server answer.
2. Waits for `Provera sesije` and its `Pokušaj ponovo` button, and checks that the side menu is inside an `inert` element (the session check is hiding the layout).
3. With focus on `Pokušaj ponovo`, a Tab keydown and a Shift+Tab keydown are each not prevented (`fireEvent.keyDown` returns `true`), and focus is not inside the side menu afterwards.
4. Escape: the menu stays open (the backdrop is still present), and `Provera sesije` is still shown.

The keys are sent with `fireEvent.keyDown`, as in the existing session-check test in `DialogSessionInteraction.test.tsx`, because user-event would move focus itself and does not respect `inert`.

### Verification performed

From `C:\` (upper-case drive letter), in the working tree, on the final code.

| Check | Result |
|---|---|
| New test on the current code | PASS |
| Mutation: guard `menuElement.closest("[inert]") !== null` removed from `AppLayout.tsx` | FAIL, as expected: `expected false to be true` at the first Tab assertion (the layout prevented the key). The file was then restored from a copy, and its hash matched the hash taken before the mutation |
| `npm test`, first run | FAIL, 489/490: "requests the list with each changed control and returns to the first page" in `UsersPage.test.tsx` timed out at 5 s. The run took 133.8 s, against about 46 s in Pass 4, so the machine was under load. This is the known load-dependent timeout (Pass 2, "Remaining issues"), in a file this pass does not touch |
| `npx vitest run src/pages/UsersPage.test.tsx` | PASS, 62/62 |
| `npm test`, second run | PASS, 26 files, 490/490, 108.0 s |
| `npm run build` (including `check:api`) | PASS. It wrote the usual output to `TransportManager-be/TransportManager.Api/wwwroot/` |
| `npm run lint` | PASS |

Not repeated: the manual browser steps. This pass changes no rendering or behavior.

### Acceptance criteria status

1 to 8, 10 to 12, and the sticky top bar: as in Review 1 and the manual results of 2026-11-24. This pass changes no app code. Criterion 12: PASS, 490/490.

9 (session warning or `Provera sesije` stays usable above the open menu): PASS. The idle warning is covered by the existing cycle and Escape tests, and `Provera sesije` by the new test above.

Required finding (no test for `Provera sesije` over the open narrow menu): addressed. The test exists and fails when the guard is removed.

### Scope check

Only the required finding. No app code, no other test, and no style changed.

### Remaining issues

- The load-dependent full-suite timeouts (seen again in this pass, in `UsersPage.test.tsx`).
- On a real phone, `100vh` can make `/lozinka` scroll slightly (Pass 4).

### Git state

- Branch `claude/ui-restyle-application-frame`, base `master` at `8125feca8906fffd0dbed172900a07743b6faf2a`, HEAD the same commit.
- The working tree holds only the slice changes reported in Passes 1 to 5, plus the review record.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice.
