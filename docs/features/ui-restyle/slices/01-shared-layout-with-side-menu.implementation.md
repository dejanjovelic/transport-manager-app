# Slice 01 — Show every normal-session page in the shared layout with the side menu: implementation

## Pass 1 - 2026-11-21 - initial

### Implemented

Slice 01, "Show every normal-session page in the shared layout with the side menu". `/`, `/lozinka`, `/vozaci`, and `/korisnici` render inside one shared layout. It has the mockup's brand (blue square with the `truck` icon and `TransportManager`), a side menu with the groups `Glavni meni` (`Početna`, `Vozači`) and `Administracija` (`Korisnici`, administrator only), a user box (initials, full name, role label, `Promeni lozinku`, `Odjavi se`), a top bar with the page trail, and the content area. At 860 px or less the menu opens over the page from the `Meni` button in the top bar. The home page lost its links and its sign-out button. Inter and the Lucide icons are bundled with the build. The mockup's colours, radii, shadows, buttons, and inputs replace the old look across the application. A shared breakpoint variable and constant are added, with a test that compares them.

### Decisions

- Font imports, changed by the user at preview approval: the app imports `@fontsource/inter/400.css`, `500.css`, `600.css`, and `700.css` instead of the per-subset files (`latin-<weight>.css`, `latin-ext-<weight>.css`). The reason, checked by the user in 5.3.0 and confirmed here: the per-subset files have no `unicode-range`. Two `@font-face` rules with the same name and weight would then not combine reliably. The per-weight files declare each subset with its `unicode-range` (`400.css` has 7). The browser downloads only the subsets a page needs, but the build contains the files of every subset, among them `latin-ext`.
- Choices made during implementation and stated in the approved preview:
  - The trail of `/lozinka` is only `Promeni lozinku`, because that entry belongs to no group. The other pages show `{group} › {page}`.
  - While the narrow menu is open, focus moves to `Početna`, and the top bar and page are `inert`. The open menu closes if the window becomes wider than 860 px.
  - The `useNarrowLayout()` hook is not built here; it belongs to Slice 09.
- No material decisions were open. No contract shapes changed, because the slice is frontend only.

### Changed files

- `TransportManager-fe/package.json`, `TransportManager-fe/package-lock.json`: add `@fontsource/inter` 5.3.0 and `lucide-react` 1.70.0, pinned exactly. The lockfile adds only these two packages.
- `TransportManager-fe/src/main.tsx`: imports the four Inter weight files.
- `TransportManager-fe/src/App.tsx`: a layout route `AppLayout` inside `NormalSessionRoute` that wraps the four pages. The `AdministratorRoute` stays nested inside it.
- `TransportManager-fe/src/layouts/AppLayout.tsx` (new): the layout, side menu, user box, top bar, and the narrow-screen open and close behavior.
- `TransportManager-fe/src/layouts/menuEntries.ts` (new): menu groups and entries with their role visibility, plus the trail of each page.
- `TransportManager-fe/src/components/SignOutButton.tsx`: an optional `variant="menu"` for the menu-entry look with the `LogOut` icon. The sign-out behavior and the failure alert are unchanged.
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`: removes the three links and the sign-out button.
- `TransportManager-fe/src/utils/roleLabels.ts` (new): the role labels moved out of `UsersPage`, plus `roleLabel()`. Both the user list and the side menu use them.
- `TransportManager-fe/src/pages/UsersPage.tsx`: imports the shared role labels; no other change.
- `TransportManager-fe/src/utils/narrowLayout.ts` (new): `narrowLayoutMaxWidthPx = 860`.
- `TransportManager-fe/src/styles/_breakpoints.scss` (new): `$narrow-layout-max: 860px` and a `narrow` mixin for the media query.
- `TransportManager-fe/src/styles/_tokens.scss` (new): the mockup's colours, radii, shadows, font stack, and sizes.
- `TransportManager-fe/src/styles/_layout.scss` (new): the layout, side menu, user box, top bar, and narrow menu. Pages sit in the content area as a panel instead of a card centred on the screen.
- `TransportManager-fe/src/styles/main.scss`:
  - The old colour variables now come from the tokens. The body background is now the mockup's flat colour; body text is 14 px.
  - Inputs, selects, and textareas: 34 px high, 13 px text, 16 px text in the narrow layout, the mockup's focus ring.
  - Buttons: primary by default, plus `secondary`, `ghost`, `danger`, and `icon-button`. Their hover rules use `:where()` so that variants can override them.
  - Headings: `h1` is 22 px (19 px narrow).
  - The duplicated `select` styles of the user filters and the dialogs are removed, because the shared rule covers them.
- Implementation record: `docs/features/ui-restyle/slices/01-shared-layout-with-side-menu.implementation.md` (this file).
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` was overwritten by `npm run build`.

### Tests added or changed

- `TransportManager-fe/src/layouts/AppLayout.test.tsx` (new, 21 tests):
  - the four pages render inside the layout;
  - no menu on `/login` or `/promena-lozinke`;
  - the entries of each role, including no `Administracija` heading for Operator and Viewer;
  - the highlighted entry (`aria-current="page"`) and the trail;
  - navigation through every entry, including `Promeni lozinku`;
  - the user box: full name, role label for each of the three roles, initials hidden from screen readers;
  - sign-out from the menu;
  - narrow menu: opening moves focus to `Početna` and makes the page inert; a backdrop tap, Escape, and choosing an entry each close it and return focus to `Meni`.
- `TransportManager-fe/src/utils/narrowLayout.test.ts` (new): reads `_breakpoints.scss` with Vite's `?raw` import and compares the value with the constant.
- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`: the test "links to the voluntary password change" became "contains no links and no sign-out button; they are in the side menu".
- `TransportManager-fe/src/pages/DriversPage.test.tsx` and `UsersPage.test.tsx`: renamed tests "home page link" → "side menu". Their assertions are unchanged and now find the menu entries.
- `TransportManager-fe/src/App.test.tsx`: in "allows a normal session into the private application shell", `queryByText("Administrator")` is no longer expected to be absent. It is now expected exactly once, as the user-box role label. The original assertion came from the first sign-in slice; no document requires the role to stay hidden, and `docs/DESIGN.md` ("Further mockup parts") now adopts the role label.

### Verification performed

All on the final code in the working tree.

- `npx vitest run` for the layout, breakpoint, and home-page tests: PASS, 25 tests.
- Breakpoint test mutation: temporarily set the constant to 861. The test failed with `expected 860 to be 861`. The file was restored exactly; it is new, so the restore was checked by rewriting the original text, and `git status` shows no change to it.
- `npm test` (full suite):
  - Four early runs: three failed and one passed. The failures were the `UsersPage` tests "sends a normal Operator/Viewer session to the home page" (the 1-second `findByText` wait ran out with the redirect not yet applied), "requests the list with each changed control" (5-second test timeout), and "applies typed but unsubmitted search text" (one extra request, right after the timed-out test in the same file). One failure in `App.test.tsx` was a real assertion change caused by the slice and was fixed as described above.
  - Investigation:
    - Run alone, `UsersPage.test.tsx` passes 48 of 48.
    - Run alone, the session-monitor and session-loss files take the same time on the branch and on `master` (12.3 s against 13.1 s).
    - In a full run on an exported copy of `master` (in the scratchpad, with the same `node_modules`), the Operator test already took 1151 ms and "each changed control" took 2285 ms. Both were close to their limits before this slice.
    - The branch's full suite took more total test time in the one compared pair of runs (300 s against 224 s).
  - Repeated runs, alternating, all output captured: branch 5 of 5 PASS (432 tests), `master` 5 of 5 PASS (412 tests). No failure recurred, so the earlier failures could not be reproduced under controlled conditions.
- `npm run lint`: PASS (rerun after the last code change).
- `npm run build` (check:api, `tsc -b`, Vite build): PASS.
- Build output scan: no request to an external host.
  - All font files are served from `/assets/`; the HTML loads only `/assets/index-*.js` and `/assets/index-*.css`.
  - The only URLs in the bundle are the SVG namespace (`w3.org`), links in React and React Router error texts, and a `localhost` URL-parsing base.
- Manual browser checks: NOT VERIFIED, see the script below.

### Acceptance criteria status

- The four pages render in the layout; sign-in, `/promena-lozinke`, and the session screens do not: PASS. Covered by layout tests for each page and for `/login` and `/promena-lozinke`. The start-up session screens are rendered by `NormalSessionRoute` before the layout route, unchanged.
- Administrator sees three entries; Operator and Viewer see two and no `Administracija`: PASS (layout tests for each role).
- The current entry is highlighted and every entry navigates: PASS (layout tests).
- The user box shows full name and role label; `Promeni lozinku` opens `/lozinka`; `Odjavi se` signs out as today: PASS (layout tests; the existing sign-out tests in `App.test.tsx` and `SessionLoss.test.tsx` now go through the menu button and pass).
- The home page has no links and no sign-out button, and keeps the heading and the access-check message: PASS (home-page tests).
- At 860 px or less the menu opens and closes as required, with focus returning: PASS for the behavior (jsdom tests). NOT VERIFIED for the CSS that hides the menu and shows the `Meni` button at that width; see the manual script.
- No font, icon, or script from an external host; Serbian letters in Inter: PASS for the build output scan. NOT VERIFIED in the browser; see the manual script.
- The breakpoint test fails when the values differ: PASS (mutation above).
- In the narrow layout every input, select, and textarea has text of at least 16 px: NOT VERIFIED (jsdom applies no media queries); see the manual script.
- Route guards and the API still enforce access; an Operator who types `/korisnici` goes to `/`: PASS (existing `UsersPage` tests).

#### Manual test script (real browser, Edge or Chrome)

Signing in writes to the database, so the script starts with a backup.

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, copy `transport-manager.db` and, if they exist, `transport-manager.db-wal` and `transport-manager.db-shm` into a new folder, for example `C:\Temp\tm-backup-restyle01`.
   Expected: the copies exist.
3. In `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run build`.
   Expected: `✓ built`; the production build is written into the backend's `wwwroot`.
4. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the app listens on `https://localhost:7155`.
5. Open a new browser window, press F12, open the **Network** tab, and tick **Disable cache**. Open `https://localhost:7155` (a typed URL).
   Expected: the `Prijava` screen.
6. Sign in as your administrator (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected:
   - the home page `Dobro došli, {first name}.` with no links or sign-out button in the page;
   - on the left, the side menu: the blue square with a truck and `TransportManager`, the group `GLAVNI MENI` with `Početna` (highlighted) and `Vozači`, the group `ADMINISTRACIJA` with `Korisnici`;
   - at the bottom of the menu, your initials, full name, `Administrator`, `Promeni lozinku`, and `Odjavi se`;
   - the top bar shows `Glavni meni › Početna`.
7. In the Network tab, look at the **Domain** column (right-click a column header to add it if it is missing), then reload the page (F5).
   Expected: every request goes to `localhost:7155`. No request goes to `fonts.googleapis.com`, `fonts.gstatic.com`, `unpkg.com`, or any other host. The font requests are `inter-…woff2` files from `/assets/`.
8. Open the **Elements** tab, select the `Vozači` entry in the menu, open **Computed**, and scroll to **Rendered Fonts**.
   Expected: `Inter` (network resource), not `Segoe UI` or another font.
9. Open the **Console** tab and run `document.querySelector('h1').textContent = 'č ć š đ ž Č Ć Š Đ Ž'`. Then select the heading in **Elements** and look at **Computed › Rendered Fonts**.
   Expected: the heading shows the ten letters, and only `Inter` is listed. This changes only the page in this tab, not any data.
10. Click `Vozači` in the menu.
    Expected: the driver list, `Vozači` highlighted, the top bar `Glavni meni › Vozači`. Buttons and fields have the new look (rounded corners, blue primary buttons).
11. Click `Korisnici`.
    Expected: the user list, `Korisnici` highlighted, the top bar `Administracija › Korisnici`.
12. Click `Promeni lozinku` in the user box.
    Expected: the `Promena lozinke` page, the entry highlighted, the top bar showing only `Promeni lozinku`.
13. Make the window narrower than 860 px (drag the window edge, or use the device toolbar, Ctrl+Shift+M, with width 800).
    Expected: the side menu disappears; a menu button (three lines) appears at the left of the top bar.
14. Select the `Trenutna lozinka` field in **Elements** and look at **Computed › font-size**.
    Expected: `16px`. Repeat for one field on the `Korisnici` page (`Pretraga`) and one select (`Uloga`): also `16px`. (At more than 860 px they show `13px`.)
15. Click the menu button.
    Expected: the menu slides in from the left over a dimmed page, and `Početna` has the keyboard focus ring.
16. Press Tab several times.
    Expected: focus moves only through the menu entries, `Promeni lozinku`, and `Odjavi se`, never to the page behind.
17. Press Escape.
    Expected: the menu closes, and the menu button has the focus ring.
18. Open the menu again and click the dimmed area to the right of it.
    Expected: the menu closes, and focus is on the menu button.
19. Open the menu again and click `Vozači`.
    Expected: the menu closes, the driver list is shown, and focus is on the menu button.
20. Open the menu again, then make the window wider than 860 px.
    Expected: the menu stays at the left as in step 6, the dimming disappears, and the page can be clicked and scrolled.
21. If you have an iPhone or iPad on the same network that can open the app: tap a field on `/lozinka`. Otherwise skip this step; step 14 covers it.
    Expected: the page does not zoom in.
22. Click `Odjavi se` in the menu.
    Expected: the `Prijava` screen, without a side menu.

Restore:

23. Stop the backend (Ctrl+C).
    Expected: the process ends.
24. Copy the backed-up files from `C:\Temp\tm-backup-restyle01` back over `transport-manager.db` (and its `-wal` and `-shm`). Delete any `transport-manager.db-wal` or `transport-manager.db-shm` in `TransportManager-be\TransportManager.Api` that was not part of the backup.
    Expected: the database is in its pre-test state.

### Scope check

The change stayed inside the slice. It does not include the restyle of the sign-in, mandatory password-change, and session screens, the warnings, and the dialogs (Slice 02), the new list content (Slices 03–10), the `Vozila` entry, or `Skupi meni`. The pages keep their content structure, including the `TransportManager` label above the headings and the `Nazad` link on `/lozinka`. Those screens and pages show the new shared button, input, and typography look, as the slice requires. One small refactor: the role labels moved to `src/utils/roleLabels.ts` because two unrelated parts now use them.

### Remaining issues

- Three of the first four full test runs failed with timeouts in `UsersPage.test.tsx`. The cause was not proven. Ten later alternating runs (5 on the branch, 5 on `master`) all passed. Several `UsersPage` tests are close to their 1-second and 5-second limits already on `master`. The branch adds a side menu to every private page and 21 tests, which adds load to a full parallel run. If these failures come back, the likely remedy is a higher Testing Library `asyncUtilTimeout` or `testTimeout` in the shared test setup, which is a test-infrastructure change for the user to decide.
- The manual browser checks above are not yet performed.

### Git state

- Branch `claude/ui-restyle-shared-layout-with-side-menu`, based on `master` at `9ed7888f76b4c0d2fafe6637dafe4471e5cfda51`. HEAD is the same commit.
- The working tree contains only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The remaining items are the manual browser checks and the unreproduced timeouts, both reported above; neither hides a known defect.

## Pass 2 - 2026-11-22 - correction

### Implemented

Correction after the user's manual test of Pass 1. The user reported that in step 19 (open the narrow menu, click `Vozači`) focus was not on the menu button. The contract of this pass is that report.

Investigation in headless Chrome (800 px wide, the app's own build, simulated API answers, real mouse and key events through the Chrome DevTools Protocol):

- Closing the menu with a mouse click (on `Vozači` or on the dimmed area) did move focus to the `Meni` button. Chrome draws no focus ring there because the last action was a mouse click (its `:focus-visible` rule). So step 19 expected something that the browser deliberately does not show.
- A real defect that the jsdom tests could not see: opening the menu with a click left focus on nothing instead of `Početna`. When the effect calls `focus()`, the menu is still `visibility: hidden` at the start of its 0.2 s visibility transition, and a hidden element cannot receive focus. In step 15 the highlighted current-page entry looked like focus.

Fix: while the narrow menu is open, its visibility switches at once (`visibility 0s`). It still slides in, and closing still hides it only after the slide-out. The reduced-motion rule now also covers the open menu, because the new rule would otherwise override it.

### Decisions

- Focus ring after the menu moves focus. The question: should the ring be visible when the menu moves focus after a mouse action? Option A was to follow the browser's rule (ring only after keyboard use; focus is still on the right element). Option B was to always draw the ring when the menu moves focus. Recommended: A. The user chose A on 2026-11-22. This keeps the browser default and adds no rule, so it is recorded here and not in `docs/DESIGN.md`.
- At approval, the user asked for the manual steps that must be repeated to be listed in the plan. They are the script below.

### Changed files

- `TransportManager-fe/src/styles/_layout.scss`: the open narrow menu has `transition: transform 0.2s ease, visibility 0s`. The `prefers-reduced-motion` rule also selects `.app-layout--menu-open .side-menu`.
- `TransportManager-fe/src/layouts/sideMenuStyles.test.ts` (new): see below.
- Implementation record: this entry.
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` was overwritten by `npm run build` with the fixed build.

### Tests added or changed

- `TransportManager-fe/src/layouts/sideMenuStyles.test.ts` (new, 2 tests). jsdom applies no styles, so the test loads the compiled `_layout.scss` (Vite `?inline`) into a style sheet and checks two things: the open menu is visible with a `visibility 0s` transition, and under reduced motion the open menu has `transition: none`.

### Verification performed

All on the final code in the working tree.

- New test before the fix: FAIL, 2 of 2 (as expected).
- New test after the fix: PASS, 2 of 2. Mutation: setting the open rule back to `visibility 0.2s` made the first test fail. The file was restored by copying back the saved fixed version, and the `visibility 0s` line was checked afterwards.
- `npx vitest run src/layouts`: PASS, 2 files.
- Headless Chrome on a fixed build (scratchpad copy, not the repository):
  - after a click on `Meni`, focus is on `Početna`;
  - after a click on `Vozači`, the path is `/vozaci` and focus is on `Meni`;
  - after a click on the dimmed area, focus is on `Meni`.
  Before the fix, focus after opening was on `body`.
- Headless Chrome, keyboard expectations of the new manual script: Tab after opening puts the ring on `Vozači`; Escape closes and the ring is on `Meni`; Enter after a backdrop close and after a `Vozači` close reopens the menu. After the backdrop close, Chrome did draw the ring, because the step before it used the keyboard. The manual script therefore makes no claim about the ring after a click.
- `npm run lint`: PASS.
- `npm run build` (check:api, `tsc -b`, Vite build): PASS. The first attempt failed in `tsc -b` because the test used `node:path` and `process`, which the app's type settings do not include. The test was rewritten to use Vite's `?inline` import.
- `npm test` (full suite): the first run after the fix had 1 failure. The `UsersPage` test "sends a normal Operator session to the home page without a message" took 1450 ms and ran past its 1-second wait. This is the same timeout recorded under Remaining issues in Pass 1. After the test fix, three consecutive runs all passed: 434 tests each time.
- Manual browser checks: NOT VERIFIED, see the script below.

### Acceptance criteria status

- The four pages render in the layout; sign-in, `/promena-lozinke`, and the session screens do not: PASS (layout tests, full suite).
- Administrator sees three entries; Operator and Viewer see two and no `Administracija`: PASS (layout tests).
- The current entry is highlighted and every entry navigates: PASS (layout tests).
- The user box shows full name and role label; `Promeni lozinku` opens `/lozinka`; `Odjavi se` signs out as today: PASS (layout, `App`, and session-loss tests).
- The home page has no links and no sign-out button, and keeps the heading and the access-check message: PASS (home-page tests).
- At 860 px or less the menu opens and closes as required, with focus returning: PASS in jsdom and headless Chrome (focus on opening and after both mouse closes). NOT VERIFIED by the user in a real browser; see the script below.
- No font, icon, or script from an external host; Serbian letters in Inter: not affected by this pass; the user's Pass 1 manual run covered it (steps 7 to 9 passed).
- The breakpoint test fails when the values differ: PASS (unchanged test, full suite).
- In the narrow layout every input, select, and textarea has text of at least 16 px: not affected by this pass; the user's Pass 1 manual run covered it (step 14 passed).
- Route guards and the API still enforce access; an Operator who types `/korisnici` goes to `/`: PASS (`UsersPage` tests, full suite).

Reported defect (focus after choosing `Vozači` in step 19): focus was already correct. The missing ring is the browser's rule, accepted by the user as option A. The related defect found during the investigation (no focus on `Početna` after opening) is FIXED and needs the manual check below.

#### Manual test script (repeat only these steps; real browser, Edge or Chrome)

Pass 1 steps 7 to 12 and 14 (fonts, external hosts, page navigation, field sizes) are not affected by this pass and need no repeat.

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, copy `transport-manager.db` and, if they exist, `transport-manager.db-wal` and `transport-manager.db-shm` into a new folder, for example `C:\Temp\tm-backup-restyle01b`.
   Expected: the copies exist.
3. In `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run build`.
   Expected: `✓ built`.
4. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the app listens on `https://localhost:7155`.
5. Open `https://localhost:7155` (a typed URL) and sign in as your administrator (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected: the home page `Dobro došli, {first name}.` with the side menu.
6. Make the window narrower than 860 px (drag the window edge, or the device toolbar, Ctrl+Shift+M, width 800).
   Expected: the side menu is hidden; the menu button (three lines) is at the left of the top bar.
7. Click the menu button with the mouse.
   Expected: the menu slides in from the left over a dimmed page. (Whether a ring is drawn is up to the browser; do not judge by it.)
8. Press Tab once.
   Expected: the focus ring is on `Vozači`. This shows that focus was on `Početna` before the key press.
9. Press Tab several more times.
   Expected: the ring moves only through the menu entries, `Promeni lozinku`, and `Odjavi se`, never to the page behind.
10. Press Escape.
    Expected: the menu closes, and the ring is on the menu button.
11. Click the menu button, then click the dimmed area to the right of the menu.
    Expected: the menu closes. (A ring may or may not be drawn; the browser decides.)
12. Press Enter.
    Expected: the menu opens again. This shows that focus was on the menu button.
13. Click `Vozači` in the open menu.
    Expected: the menu closes and the driver list is shown, with `Glavni meni › Vozači` in the top bar.
14. Press Enter.
    Expected: the menu opens again over the driver list. This shows that focus was on the menu button.
15. With the menu still open, make the window wider than 860 px.
    Expected: the menu stays at the left as a normal side menu, the dimming disappears, and the page can be clicked and scrolled.
16. Click `Odjavi se` in the menu.
    Expected: the `Prijava` screen, without a side menu.

Restore:

17. Stop the backend (Ctrl+C).
    Expected: the process ends.
18. Copy the backed-up files from `C:\Temp\tm-backup-restyle01b` back over `transport-manager.db` (and its `-wal` and `-shm`). Delete any `transport-manager.db-wal` or `transport-manager.db-shm` in `TransportManager-be\TransportManager.Api` that was not part of the backup.
    Expected: the database is in its pre-test state.

### Scope check

Only the narrow menu's open-state transition, the reduced-motion rule, and one test changed. No component code changed. The open-focus defect was not in the user's report, but it is part of the same reported behavior (focus handling of the narrow menu), and the user approved fixing it in this pass.

### Remaining issues

- The `UsersPage` timeout from Pass 1 occurred once more, in the first full run of this pass, and not in the three runs after it. It remains as described in Pass 1.
- The manual steps above are not yet performed.

### Git state

- Branch `claude/ui-restyle-shared-layout-with-side-menu`, based on `master` at `9ed7888f76b4c0d2fafe6637dafe4471e5cfda51`. HEAD is the same commit.
- The working tree contains only the Pass 1 changes and the changes listed above. No unrecorded changes appeared between the passes.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice after the user's manual run of the steps above. The slice needs a new review because of this correction pass.

### Manual verification result (2026-11-22)

The user ran steps 1 to 18 of the Pass 2 script in a real browser and reported that all of them passed. The narrow-menu criterion is now PASS. With the Pass 1 manual run, every acceptance criterion is PASS. Ready for review-slice.

## Pass 3 - 2026-11-22 - correction

### Implemented

Correction after Review 1 (`CHANGES REQUIRED`). The contract is its two required findings and the user's answer to its open decision:

- Finding 1: the full test suite failed intermittently in the test "sends a normal Operator session to the home page without a message".
- Finding 2: Escape did not close the open narrow menu after a click on plain text in the menu.
- Open decision, decided by the user: every change of page closes the open narrow menu, including the browser's Back and Forward.

Delivered:

- Escape closes the open narrow menu while focus is in the menu or on nothing (the page body). Escape pressed while focus is in the session warning leaves the menu open, as the dialog rule in `docs/DESIGN.md` requires.
- Every change of page closes the open narrow menu, and focus returns to the menu button. This covers menu entries, Back, Forward, and any other navigation.
- The shared Testing Library wait limit is now 3 s instead of 1 s.

### Decisions

- Test slowdown, user's instruction of 2026-11-22: first find and remove the cause; raise the shared wait limit only if no unnecessary work can be removed, and record the measurements. The measurements are below.
  - Question asked: should the one removable cost (each test file loads the whole icon package) be removed by importing each icon from its own file, which departs from the import example in `docs/DESIGN.md` ("Font and icons")?
  - Options: keep the imports and raise the limit (recommended), or per-icon imports and raise the limit.
  - The user chose to keep the imports and raise the limit. No design record changes, because the documented import pattern stays.
- Page change closes the narrow menu (user, 2026-11-22). Recorded in `docs/DESIGN.md`, "Application look and navigation" › "Side menu".

### Measurements for finding 1

All runs were on the same machine without other load, in scratchpad copies of the branch and of the base commit `9ed7888` sharing the repository's `node_modules`. Times are averages.

| Measurement | Base commit | Branch | Branch with icons stubbed |
|---|---|---|---|
| Redirect test, five page test files run together (3 runs) | 421 ms | 533 ms | 490 ms |
| `DriversPage.test.tsx` (3 runs) | 1227 ms | 1755 ms | 1603 ms |
| `PrivateHomePage.test.tsx` (3 runs) | 606 ms | 941 ms | 804 ms |
| `UsersPage.test.tsx` (3 runs) | 7211 ms | 8208 ms | 7939 ms |
| `TemporaryPasswordContext.test.tsx` (3 runs) | 3285 ms | 3704 ms | 3624 ms |
| Redirect test in a full suite (2 runs) | 1036 ms | 1430 ms | — |
| `UsersPage.test.tsx` run alone (3 runs) | 9.3 s | 10.5 s | — |

What the measurements show:

- The extra time is roughly constant per test file that renders the app. The redirect test is the first test in its file, so it pays the file's first render. On the base commit it already took about 1036 ms in a full parallel run, at its 1-second wait. The slice pushes it past the limit.
- Replacing `lucide-react` with a stub of the 8 used icons, through a temporary test alias in the copy, removed only about a quarter to a third of the extra time. In Node the package loads as one 1.28 MB file that defines every icon, once per test file. The rest of the extra time remains with the stub.
- The remaining cost is the side menu itself. Every test now renders the layout, and Testing Library searches a larger page on every check. The slice requires this layout on every normal-session page. The application code does no unnecessary work.
- Why the cause cannot be removed: the only removable part is the icon package load, and removing it would mean departing from the documented import pattern (declined by the user). Even with that part removed, the redirect test would stay near its 1-second limit under full-suite load.
- The review's figure of a doubled file time (18.6 s against 8.8 s) came from runs made right after other heavy runs. Without other load the difference is about 13 %.

### Changed files

- `TransportManager-fe/src/layouts/AppLayout.tsx`:
  - The menu state now records whether closing returns focus (`{ open, returnFocus }`), replacing the `returnFocus` ref.
  - A change of the router location (its `key`) while the menu is open closes it with focus return. This is detected during render, because the lint rule `react-hooks/set-state-in-effect` forbids setting state in an effect.
  - The Escape handler moved from the `<aside>` to the document while the menu is open, and acts only when focus is in the menu or on nothing.
  - Closing because the window became wide still keeps focus where it is.
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`: 4 new tests, see below.
- `TransportManager-fe/src/test/setup.ts`: `configure({ asyncUtilTimeout: 3000 })`. The comment explains why. Shared test setup, approved by the user.
- `docs/DESIGN.md`: the new "Side menu" rule (design-record update).
- Implementation record: this entry.
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` was overwritten by `npm run build`.

### Tests added or changed

`TransportManager-fe/src/layouts/AppLayout.test.tsx`, narrow-menu group, 4 new tests (23 tests in the file now):

- "closes on Escape after a click on plain text in the menu has left nothing focused": opens the menu, clicks `Petar Petrović` in the user box, checks that focus is on the page body, presses Escape, and expects the menu closed and focus on `Meni`.
- "closes on browser Back navigation …" and "… Forward navigation …":
  - start at `/vozaci` (Back) or `/` (Forward) with both pages in the router history, open the menu, and navigate one step;
  - expect the other page's heading, the menu closed, and focus on `Meni`.
  - A small local render helper exposes the router's own navigation, because the test router has no browser Back button. The shared `renderApp` is unchanged.
- "stays open, with the warning, when Escape is pressed in the session warning": short session profile and the existing test clock. It opens the menu, advances to the idle warning, focuses `Nastavi sesiju`, and presses Escape. It expects the menu and the warning both still open, and focus unchanged.

No existing test changed.

### Verification performed

All on the final code, in the working tree unless stated otherwise.

- New tests before the fix: the plain-text Escape, Back, and Forward tests FAIL, each at the "menu closed" assertion. The session-warning test passes, as expected: it guards an existing rule.
- After the fix: `npx vitest run src/layouts` PASS, 25 tests in 2 files.
- Mutations of `AppLayout.tsx`, each run against `AppLayout.test.tsx`, then restored from a saved copy and compared byte for byte (identical):

  | Mutation | Caught by |
  |---|---|
  | Escape only while focus is inside the menu | the plain-text Escape test |
  | Escape always closes, wherever focus is | the session-warning test |
  | No close on page change (the edit also disabled the close on choosing an entry) | Back, Forward, and the entry test |
  | Close on page change without focus return | Back and Forward |

- `npm run lint`: PASS. A first version that closed the menu from an effect failed the rule `react-hooks/set-state-in-effect` and was rewritten.
- `npm run build` (check:api, `tsc -b`, Vite build): PASS.
- Full `npx vitest run`, 20 consecutive runs, output of each run captured: 20 of 20 PASS, 438 tests each, 41–69 s per run.
- Measurement runs: in scratchpad copies, described above. They are deleted; the links to `node_modules` were removed first, and the repository's packages are intact.
- Manual browser checks: NOT VERIFIED, see the script below.

### Acceptance criteria status

- The four pages render in the layout; sign-in, `/promena-lozinke`, and the session screens do not: PASS (layout tests; 20 full runs).
- Administrator sees three entries; Operator and Viewer see two and no `Administracija`: PASS (layout tests).
- The current entry is highlighted and every entry navigates: PASS (layout tests).
- The user box shows full name and role label; `Promeni lozinku` opens `/lozinka`; `Odjavi se` signs out as today: PASS (layout, `App`, and session-loss tests).
- The home page has no links and no sign-out button, and keeps the heading and the access-check message: PASS (home-page tests).
- At 860 px or less the menu opens and closes on backdrop, Escape, and choosing an entry, with focus returning: PASS in jsdom, including Escape after a click on plain text and the new close on page change. NOT VERIFIED in a real browser for this pass's changes; see the script below.
- No font, icon, or script from an external host; Serbian letters in Inter: not affected by this pass. Pass 1 manual run and Review 1's build scan.
- The breakpoint test fails when the values differ: PASS (unchanged test, 20 full runs).
- In the narrow layout every input, select, and textarea has text of at least 16 px: not affected by this pass (Pass 1 manual run).
- Route guards and the API still enforce access; an Operator who types `/korisnici` goes to `/`: PASS (`UsersPage` tests, 20 of 20 full runs).

Finding 1: FIXED (shared wait limit; cause measured and documented above). Finding 2: FIXED (manual check below). Open decision: implemented and recorded.

#### Manual test script (real browser, Edge or Chrome; repeat only these steps)

Signing in writes to the database, so the script starts with a backup.

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, copy `transport-manager.db` and, if they exist, `transport-manager.db-wal` and `transport-manager.db-shm` into a new folder, for example `C:\Temp\tm-backup-restyle01c`.
   Expected: the copies exist.
3. In `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run build`.
   Expected: `✓ built`.
4. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the app listens on `https://localhost:7155`.
5. Open `https://localhost:7155` (a typed URL) and sign in as your administrator (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected: the home page `Dobro došli, {first name}.` with the side menu.
6. Make the window narrower than 860 px (drag the window edge, or the device toolbar, Ctrl+Shift+M, width 800).
   Expected: the side menu is hidden; the menu button (three lines) is at the left of the top bar.
7. Click the menu button.
   Expected: the menu slides in over a dimmed page.
8. Click your full name in the user box at the bottom of the menu (the text, not `Promeni lozinku`).
   Expected: nothing changes; the menu stays open.
9. Press Escape.
   Expected: the menu closes.
10. Press Enter.
    Expected: the menu opens again. This shows that focus was on the menu button.
11. Click `Vozači` in the menu.
    Expected: the menu closes and the driver list is shown, with `Glavni meni › Vozači` in the top bar.
12. Click the menu button.
    Expected: the menu opens over the driver list.
13. Press Alt+Left arrow (browser Back, from the keyboard, so focus stays in the page).
    Expected: the home page `Dobro došli, {first name}.` is shown, the menu is closed, and the top bar shows `Glavni meni › Početna`.
14. Press Enter.
    Expected: the menu opens again over the home page. This shows that focus was on the menu button.
15. Press Alt+Right arrow (browser Forward).
    Expected: the driver list is shown and the menu is closed.
16. Press Enter.
    Expected: the menu opens again over the driver list.
17. Click `Odjavi se` in the menu.
    Expected: the `Prijava` screen, without a side menu.

Restore:

18. Stop the backend (Ctrl+C).
    Expected: the process ends.
19. Copy the backed-up files from `C:\Temp\tm-backup-restyle01c` back over `transport-manager.db` (and its `-wal` and `-shm`). Delete any `transport-manager.db-wal` or `transport-manager.db-shm` in `TransportManager-be\TransportManager.Api` that was not part of the backup.
    Expected: the database is in its pre-test state.

Escape inside the session warning is not in the script: the default idle warning appears only after 25 minutes. The automated test covers it.

### Scope check

Only the two required findings and the user's decision. No change to icon imports, to the 5-second per-test limit, or to any other slice behavior.

### Remaining issues

- The manual steps above are not yet performed.
- The shared wait limit is a margin, not a removal of the cost. Later slices that add more to every page make test files slower again. The measurements above are the baseline for comparison.

### Git state

- Branch `claude/ui-restyle-shared-layout-with-side-menu`, based on `master` at `9ed7888f76b4c0d2fafe6637dafe4471e5cfda51`. HEAD is the same commit.
- The working tree contains the Pass 1 and Pass 2 changes, the Review 1 record (`docs/features/ui-restyle/slices/01-shared-layout-with-side-menu.review.md`), and the changes listed above. No unrecorded changes appeared between the passes.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice after the user's manual run of the steps above. The slice needs a new review because of this correction pass.

### Manual verification result (2026-11-22)

The user ran steps 1 to 19 of the Pass 3 script in a real browser and reported that all of them passed. The narrow-menu criterion is now PASS in a real browser, including Escape after a click on plain text and the close on Back and Forward. With the earlier manual runs, every acceptance criterion is PASS. Ready for review-slice.
