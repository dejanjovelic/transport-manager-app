# Implementation record — Slice 09: Show the user list as cards on a narrow screen

## Pass 1 - 2026-12-10 - initial

### Implemented

ui-restyle Slice 09, "Show the user list as cards on a narrow screen".

- At a screen width of 860 px or less, `/korisnici` shows one card per user instead of the table, with the same data, filters, sorting, paging, and actions. Only one layout is ever in the DOM.
- Card content:
  - top: decorative initials, the full name as an `<h2>` heading, the username, and the `Aktivan`/`Neaktivan` pill;
  - middle: the role badge and the flags `Zaključan` and `Čeka promenu lozinke`, then the email and phone;
  - bottom: `Izmeni podatke`, the status action, and `Još ▾`, with the same blocked states, reason bubbles, and menu as the row.
- An inactive account's name is greyed, as in the mockup. The active-accounts card, the filter bar, and the pager stay above and below the cards.
- Shared parts for later lists:
  - `useNarrowLayout()`, which reads `window.matchMedia('screen and (max-width: 860px)')` through `useSyncExternalStore`;
  - the `CardList` component;
  - the `setScreen("wide" | "narrow")` test helper. The shared test setup defaults to wide.
- On touch screens (`any-pointer: coarse`) the card action buttons are at least 44 px tall (the user's decision below).

### Decisions

1. **Height of the card action buttons on touch screens.** At the approval gate, the user changed planned behavior choice 4 ("card buttons keep the normal control height").
   - Rule: on touch screens (`any-pointer: coarse`) the card action buttons are at least 44 px tall. This is the same rule the dialog buttons, the panel's ✕, and the pop-up ✕ follow. With a mouse only, they keep the normal control height.
   - Recorded in `docs/DESIGN.md`, "Narrow-screen list layout", "Card action buttons on touch screens".

The user approved the other behavior choices of the preview unchanged:

- the card heading is `<h2>`;
- the card list has no accessible name, matching the table;
- focus on a removed row or card control falls back to the page when the breakpoint is crossed;
- an empty list shows the existing empty-state box in both layouts.

### Changed files

- `TransportManager-fe/src/utils/narrowLayout.ts`: adds `narrowLayoutQuery` (`screen and (max-width: 860px)`), built from the existing breakpoint constant.
- `TransportManager-fe/src/utils/useNarrowLayout.ts` (new): the shared hook. It reads the query synchronously on the first render and updates on its `change` event. Without `matchMedia` it reports wide.
- `TransportManager-fe/src/components/CardList.tsx` (new): the shared card list. It renders a `<ul>` with one `<li class="record-card">` per record. The top area holds an optional leading part, the `<h2>` heading, a sub-line, and a trailing part. The middle area and the bottom actions area follow. With a leading part, the middle and action areas are indented to line up with the heading.
- `TransportManager-fe/src/pages/UsersPage.tsx`:
  - Renders `CardList` instead of the table when `useNarrowLayout()` is true.
  - The row's pill, flags, contact block, and action buttons became small shared parts (`StatusPill`, `UserFlags`, `UserContact`, `UserActions`, `UserInitials`), so the row and the card use the same rules.
  - Card actions get the ID prefix `card-` for their menu and reason bubbles. Without it, a card drawn when the screen narrows would inherit the open state of the row's `Još` menu for one render. A tightened test showed that this happened.
- `TransportManager-fe/src/styles/_lists.scss`:
  - card list and card styles, following the mockup's `.card` rules;
  - the status pill style also applies inside cards;
  - the touch-screen rule `.record-card__actions button { min-height: 44px }`;
  - the user-card badge row, contact block, and greyed inactive name.
- `TransportManager-fe/src/test/screenWidth.ts` (new): stubs `window.matchMedia` for a wide (1280 px) or narrow (390 px) screen. A later switch notifies the listeners whose query result changes, inside `act`.
- `TransportManager-fe/src/test/setup.ts`: resets the stub to wide before every test.
- `TransportManager-fe/src/test/userRows.ts`: adds `getUserCard` and `findUserCard`.
- Design record: `docs/DESIGN.md`, "Narrow-screen list layout", one sub-bullet for the decision above.
- Implementation record: `docs/features/ui-restyle/slices/09-narrow-screen-user-cards.implementation.md` (this file).

### Tests added or changed

- `TransportManager-fe/src/utils/useNarrowLayout.test.tsx` (new, 5 tests):
  - the hook asks only `screen and (max-width: 860px)`;
  - its first value is already narrow or wide;
  - it updates in both directions;
  - it removes its listener when unmounted.
- `TransportManager-fe/src/components/CardList.test.tsx` (new, 4 tests):
  - one `<li>` per record in one list;
  - the heading (`h2`) holds the name and comes before the fields and the actions;
  - the top, middle, and bottom areas hold their parts, in that order;
  - the record's own class and the with-leading marker are applied.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`:
  - The paging test and the "each changed control" test (status, role, sort, search, page) now run on both a wide and a narrow screen. Each checks that only that layout is in the DOM.
  - New block "user list on a narrow screen":
    - cards and no table on a narrow screen, the table and no cards on a wide one, with the active-accounts card, filter bar, and pager present;
    - the card's areas and its full-name heading before `Izmeni podatke`, and the inactive card;
    - from a card: `Deaktiviraj` opens the confirmation, `Izmeni podatke` opens the panel (and reads the user), and a `Još` item opens its dialog;
    - the same blocked buttons and menu items with the same reasons as on the row;
    - no table is ever added on the first render of a narrow screen (DOM observer);
    - crossing the breakpoint both ways: exactly one layout. An open `Još` menu closes and is never drawn open in the new layout, not even for one render. An open reason bubble closes. An open `Deaktiviraj` dialog and an open `Izmeni podatke` panel stay, with focus unchanged.
- `TransportManager-fe/src/styles/listStyles.test.ts`: the card action buttons have `min-height` ≥ 44 px under `any-pointer: coarse`, and no such rule outside it.

### Verification performed

All checks ran in the working tree, on the final code, from `C:\Projekti\TransportManager\TransportManager-fe`.

- `npx tsc -b`: PASS.
- Focused runs: hook and `CardList` tests PASS (9/9); `UsersPage.test.tsx` PASS (93/93); `listStyles.test.ts` PASS (7/7).
- Mutations (`references/testing-rigor.md`). Each was applied temporarily and only the targeted tests were run. Each file was restored, confirmed by `git diff` and by a grep for the restored line.
  - Both layouts rendered on a narrow screen: caught by 8 tests (both-layout filter and paging tests, layout test, first-render test, all four crossing tests).
  - Card menu and bubble IDs equal to the row's (`idPrefix=""`): at first it survived. The crossing test then also recorded menus drawn during the switch, including ones removed again, and the mutation was caught by "keeps exactly one layout and closes an open Još menu in both directions" (the menu `more-actions-id-marko` was drawn open in the new card).
  - Width read only after the first render (a state flag set in an effect): caught by "returns the layout of a narrow screen already on the first render".
  - Query without `screen`: caught by "asks the screen-only media query with the shared 860 px breakpoint".
  - Touch rule `min-height: 34px` instead of 44 px: caught by the touch-height style test.
- `npm run lint`: PASS.
- `npm run build` (check:api, tsc -b, vite build): PASS. It overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm test`, 10 full runs in a row, because the shared test setup changed: 10/10 PASS, 627/627 tests each, 79–83 s per run. No failures.
- Manual print check and real touch rendering: NOT VERIFIED, see the script below.

### Acceptance criteria status

1. Narrow screen shows cards and no table; wide shows the table and no cards: PASS ("shows one card per user, with no table, and the table with no cards on a wide screen").
2. Each card's heading is the full name and comes before its actions: PASS (`CardList` heading test; UsersPage "shows the user's data in the card's top, middle, and bottom areas…").
3. From a card, `Deaktiviraj`, `Izmeni podatke`, and `Još` work, with the same blocked items and reasons: PASS (three action tests and "blocks the same card actions with the same reasons as on the row").
4. Filters, search, sorting, and paging behave the same in both layouts: PASS (the two existing tests, run for both layouts).
5. Crossing the breakpoint leaves exactly one layout; an open menu or bubble closes; an open panel or dialog stays: PASS in jsdom (the four "crossing the breakpoint" tests). A real browser additionally fires `resize`, which already closes the menu and bubbles.
6. The table is never shown on first render on a narrow screen: PASS (DOM-observer page test and the hook's first-value test).
7. The shared card component has its own tests: PASS (`CardList.test.tsx`).
8. Manual print check: NOT VERIFIED. The user runs the script below.

Touch-screen button height (the user's decision): the compiled CSS is checked by a test; the real rendering is NOT VERIFIED (script part B).

#### Manual test script

No step changes data, so no database backup is needed. Use an administrator account that can open `/korisnici`, and a screen at least 1920 px wide with Windows scaling at 100 %.

Preparation

1. Stop any running instance of the application. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend built by `npm run build` is already in the backend's `wwwroot`.
   Expected: the console reports that it listens on `https://localhost:7155`.

Part A: print from a narrow window (run it in Edge, then repeat steps 2–9 in Chrome)

2. Open `https://localhost:7155/login`, maximize the window, and sign in as the administrator.
   Expected: the home page with the side menu.
3. Click `Korisnici` in the side menu.
   Expected: the `Korisnici` page with the table (columns `Korisnik`, `Uloga`, `Status`, `Kontakt`, `Radnje`).
4. Press Ctrl and + until the zoom shown in the address bar is 250 % (on a 1920 px screen this gives a page width of about 768 px, below 860 px). If the table is still shown, raise the zoom to 300 %.
   Expected: the side menu is replaced by the `☰` menu button in the top bar, and the table is replaced by cards. Each card shows the name in bold, the username, and the status pill on top, then the role badge, flags, email, and phone, then `Izmeni podatke`, the status action, and `Još`.
5. Press Ctrl+P.
   Expected: the print preview shows the users as a table with the column headings `Korisnik`, `Uloga`, `Status`, `Kontakt`, `Radnje`, not as cards. Note what you see.
6. Click `Otkaži` (Cancel) in the print dialog.
   Expected: the page shows the cards again, as in step 4.
7. Click `Još` on any card, then press Ctrl+P.
   Expected: the print preview again shows the table.
8. Click `Otkaži` (Cancel).
   Expected: the cards are shown; the `Još` menu is closed.
9. Press Ctrl+0 to reset the zoom.
   Expected: the table is shown again.

Part B: card button height on touch and mouse (Edge or Chrome)

10. On the `Korisnici` page, press F12, then Ctrl+Shift+M (device toolbar). In the device list at the top, choose `iPhone 12 Pro` and press F5 to reload.
    Expected: the page is 390 px wide and shows cards.
11. Right-click `Izmeni podatke` on the first card, choose Inspect, and open the Computed tab in DevTools.
    Expected: `height` is 44px (also for `Deaktiviraj` and `Još`).
12. Press Ctrl+Shift+M again to leave the device toolbar, press F5, then zoom to 250 % as in step 4.
    Expected: cards are shown, and the Computed `height` of `Izmeni podatke` is 34px.
13. Press Ctrl+0, close DevTools, and stop the application with Ctrl+C in its terminal.

Report the result of step 5 and step 7 in each browser, and of steps 11 and 12. If any print preview shows cards, the slice adds a `beforeprint` re-render, as the slice says.

### Scope check

The change stays inside the slice. Not included: driver and vehicle cards, a print view, and any change to the side menu's own width handling in `AppLayout`. That code now subscribes to the test stub, but its behavior is unchanged; all `AppLayout` tests pass.

### Remaining issues

- The print and real-rendering checks wait for the user's manual run.
- In jsdom, crossing the breakpoint does not fire `resize`, as a real browser does. The tests therefore check the stronger case, in which only the layout switch closes an open menu or bubble.

### Git state

- Branch: `claude/ui-restyle-narrow-screen-user-cards`, based on `master` at `e041999`. HEAD: `e041999`.
- The working tree contains only the files listed above.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice. Blocker: the manual print check (acceptance criterion 8) and the touch-height rendering check wait for the user's results from the manual test script. Everything else is implemented and verified.

Suggested commit message, once the manual check passes:

```
feat(ui-restyle): show the user list as cards on a narrow screen

At 860 px or less the user list shows one card per user instead of the
table, with the same data, filters, sorting, paging, and actions. Adds the
shared useNarrowLayout hook, the CardList component, and a matchMedia test
stub that defaults to a wide screen. Card action buttons are at least
44 px tall on touch screens.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

## Pass 2 - 2026-12-10 - correction

### Implemented

A correction pass for two findings from the user's manual test of pass 1.

1. **Printing from a narrow window printed the cards in Edge and Firefox.** Chrome printed the table.
   - Cause: when `beforeprint` fires, Edge and Firefox still report `screen and (max-width: 860px)` as matching. React also re-renders only after the browser has taken its print snapshot.
   - Fix: `useNarrowLayout()` now listens for `beforeprint` and `afterprint`. From `beforeprint` until `afterprint` it reports the wide layout, whatever the screen query says. The `beforeprint` handler re-renders through `flushSync`, so the table replaces the cards before the handler returns. After printing, the cards come back. A `Još` menu open on a card when printing starts closes, because the list is redrawn.
2. **`Još` menu items on cards on touch screens:** at least 44 px tall (the user's decision). With a mouse only they stay 34 px. The `Još` menu on a table row is unchanged.

Not fixed, as the user instructed: the `Radnje` column is cut off on paper, because the printed table is wider than the page. A print view is out of scope (deferred).

### Decisions

1. **Height of `Još` menu items on cards on touch screens.**
   - Rule: at least 44 px with `any-pointer: coarse`; the normal 34 px with a mouse only.
   - The user decided this in the correction request.
   - Recorded in `docs/DESIGN.md`, "Narrow-screen list layout", "`Još` menu items on cards on touch screens".
   - Why a CSS change was needed although the user measured 44 px: the pass-1 rule `.record-card__actions button` is less specific than the menu's own item rule (`.more-actions__menu button.more-actions__item`, `min-height: 34px`). By the cascade, the pass-1 code therefore gave menu items 34 px; the deliberate break of the new rule confirms this (see Verification). I do not know why the browser measurement showed 44 px. The new rule makes 44 px certain.

The behavior choice that an open `Još` menu closes when printing starts was in the approved preview.

### Changed files

- `TransportManager-fe/src/utils/useNarrowLayout.ts`: adds the printing flag and the `beforeprint` (with `flushSync`) and `afterprint` listeners. They are added and removed with the screen-query listener.
- `TransportManager-fe/src/styles/_lists.scss`: the touch-screen rule also covers `.record-card .more-actions__menu button.more-actions__item`, which is more specific than the menu's own item rule.
- `TransportManager-fe/src/styles/listStyles.test.ts` renamed to `TransportManager-fe/src/styles/listStyles.test.tsx`: the file now renders JSX, and project rules require `.tsx` for that. The pass-1 touch test is replaced by the two tests below. The rename is not staged; Git shows a deleted `.ts` file and an untracked `.tsx` file.
- `TransportManager-fe/src/utils/useNarrowLayout.test.tsx`, `TransportManager-fe/src/pages/UsersPage.test.tsx`: new print tests (below).
- Design record: `docs/DESIGN.md`, "Narrow-screen list layout", one sub-bullet for decision 1.
- Implementation record: this entry.

### Tests added or changed

- `TransportManager-fe/src/utils/useNarrowLayout.test.tsx`:
  - "reports the wide layout from beforeprint until afterprint, at once, although the screen query still matches": the check runs synchronously right after `beforeprint`, while the stubbed screen query still matches, as in Edge and Firefox;
  - "stops listening for printing when unmounted".
- `TransportManager-fe/src/pages/UsersPage.test.tsx`, block "printing":
  - "prints the table, swapped in before the print snapshot, and shows the cards again afterwards";
  - "closes a card's open Još menu when printing starts".
- `TransportManager-fe/src/styles/listStyles.test.tsx`, block "card actions on touch screens and with a mouse": renders a real card with `Izmeni podatke` and an open `Još` menu. It computes which rule wins for `min-height` among the base, narrow, and touch rules (most specific selector wins, the later one on a tie):
  - on touch: `Izmeni podatke`, `Još`, and the menu item get at least 44 px;
  - with a mouse only: the buttons get no `min-height` rule, and the menu item gets 34 px.

### Verification performed

All checks ran in the working tree, on the final code, from `C:\Projekti\TransportManager\TransportManager-fe`.

- The defect reproduced first: before the fix, all four new print tests failed (the cards stayed in the DOM after `beforeprint`, the menu stayed open, and no print listener was removed).
- After the fix: those four tests PASS.
- Deliberate breaks of the code (mutations). Each file was restored and checked with `cmp`.
  - `onChange()` instead of `flushSync(onChange)`: caught by 3 tests (the hook print test and both page print tests).
  - Printing flag removed from the snapshot: caught by the same 3 tests.
  - Menu-item selector removed from the touch rule: caught by "makes a card's action buttons and its Još menu items at least 44 px tall on touch screens" (34 px instead of 44 px).
- `listStyles.test.tsx`: PASS, 8/8.
- `npm run lint`: PASS.
- `npm run build`: PASS. It overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`, which now contains this pass's code.
- `npm test`, one full run: PASS, 36 files and 632/632 tests, 82 s.
- Not repeated: the 10 repeated full runs of pass 1. The shared test setup did not change in this pass.
- Manual print check in Edge, Chrome, and Firefox, and the menu-item height in a browser: NOT VERIFIED (script below).

### Acceptance criteria status

1. Narrow screen shows cards and no table; wide shows the table and no cards: PASS (unchanged tests pass).
2. Card heading is the full name and comes before its actions: PASS.
3. Actions from a card with the same blocked items and reasons: PASS.
4. Filters, search, sorting, and paging the same in both layouts: PASS.
5. Crossing the breakpoint: exactly one layout, popups close, dialogs and panels stay: PASS.
6. The table is never shown on first render on a narrow screen: PASS.
7. Shared card component tests: PASS.
8. Printing from a narrow window prints the table: FAILED in pass 1's manual run in Edge and Firefox. Fixed in this pass, with a test that reproduces the Edge/Firefox behavior in jsdom: PASS in tests. The real browsers are NOT VERIFIED until the user reruns Part A.

Findings of this pass:

- Finding 1 (printing): fixed; tests PASS; manual check pending.
- Finding 2 (44 px menu items on cards on touch): fixed; tests PASS; manual check pending.

#### Manual test script (replaces the script of pass 1)

No step changes data, so no database backup is needed. Use an administrator account that can open `/korisnici`, and a screen at least 1920 px wide with Windows scaling at 100 %.

Preparation

1. Stop any running instance of the application. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend in the backend's `wwwroot` was built after this pass's last code change.
   Expected: the console reports that it listens on `https://localhost:7155`.

Part A: print from a narrow window. Run steps 2–9 in Edge, then in Chrome, then in Firefox. Close the browser's other tabs of the application first, so an older page version is not used.

2. Open `https://localhost:7155/login`, maximize the window, press Ctrl+F5 to load the new build, and sign in as the administrator.
   Expected: the home page with the side menu.
3. Click `Korisnici` in the side menu.
   Expected: the `Korisnici` page with the table (columns `Korisnik`, `Uloga`, `Status`, `Kontakt`, `Radnje`).
4. Press Ctrl and + until the zoom is 250 % (Firefox offers 240 % and 300 %: use 300 %). If the table is still shown, raise the zoom one step.
   Expected: the `☰` menu button replaces the side menu, and cards replace the table.
5. Press Ctrl+P.
   Expected: the print preview shows the users as a table with the headings `Korisnik`, `Uloga`, `Status`, `Kontakt`, `Radnje`, not as cards. The `Radnje` column may be cut off at the paper's edge; that is known and out of scope.
6. Close the print dialog with its Cancel button (`Otkaži`).
   Expected: the page shows the cards again.
7. Click `Još` on any card, then press Ctrl+P.
   Expected: the print preview again shows the table.
8. Close the print dialog with its Cancel button.
   Expected: the cards are shown, and the `Još` menu is closed.
9. Press Ctrl+0 to reset the zoom.
   Expected: the table is shown again.

Part B: card button and menu-item height on touch and with a mouse (Edge or Chrome)

10. On the `Korisnici` page, press F12, then Ctrl+Shift+M (device toolbar). In the device list at the top, choose `iPhone 12 Pro` and press F5.
    Expected: the page is 390 px wide and shows cards.
11. Right-click `Izmeni podatke` on the first card, choose Inspect, and open the Computed tab.
    Expected: `height` is 44px; the same for `Deaktiviraj` and `Još`.
12. Tap `Još` on that card, right-click (or inspect) the first menu item `Promeni ulogu`, and read its Computed `height`.
    Expected: at least 44px.
13. Press Ctrl+Shift+M to leave the device toolbar, press F5, and zoom to 250 % as in step 4. Open `Još` on a card and inspect `Izmeni podatke` and `Promeni ulogu`.
    Expected: cards are shown; `Izmeni podatke` is 34px and `Promeni ulogu` is 34px.
14. Press Ctrl+0, close DevTools, and stop the application with Ctrl+C in its terminal.

Report the result of steps 5 and 7 in each of the three browsers, and of steps 11–13.

### Scope check

The pass changed only what the two findings require. The cut-off `Radnje` column is left alone, as instructed.

### Remaining issues

- The manual rerun of Part A (three browsers) and Part B is pending.
- In jsdom, printing is simulated by firing `beforeprint` and `afterprint`. Whether a real browser takes its snapshot after the `flushSync` re-render is shown only by the manual check.

### Git state

- Branch: `claude/ui-restyle-narrow-screen-user-cards`, based on `master` at `e041999`. HEAD: `e041999`.
- The working tree contains only the files of passes 1 and 2. Nothing is staged: `git mv` had staged the test-file rename, and I unstaged it with `git restore --staged`.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice. Blocker: the user's manual rerun of Part A in Edge, Chrome, and Firefox (acceptance criterion 8) and of Part B. After a passing rerun, the slice needs a review (`review-slice`) of passes 1 and 2.

### Manual verification results (reported by the user on 2026-12-10, after pass 2)

- Part A, steps 5 and 7, in Edge, Chrome, and Firefox: PASS. The print preview shows the table, not the cards. The user also saw the `Radnje` column cut off at 100 % zoom, so the cut-off predates this slice. It is not a defect of the slice, and a print view is out of scope.
- Part B, steps 11 and 13: PASS. The card buttons are 44 px on a touch screen and 34 px with a mouse.
- Part B, step 12: PASS. A `Još` menu item on a card is 44 px on a touch screen. The user measured it with `getComputedStyle` in the Console, because the menu closes when DevTools takes focus.
- Part B, step 13, the menu item with a mouse: the value was not reported separately. It is covered by the test "keeps the normal control height with a mouse only" (34 px).

Acceptance criterion 8 (printing from a narrow window prints the table): PASS (manual check in three browsers).

### Handoff (updated)

Ready for review-slice. The review covers passes 1 and 2.

## Pass 3 - 2026-12-10 - review follow-up

### Implemented

The two optional improvements of Review 1, as requested by the user before committing. No application behavior changed.

1. **Printing notes corrected.** The comment on `narrowLayoutQuery` in `TransportManager-fe/src/utils/narrowLayout.ts` and the "Printing" bullet of `docs/DESIGN.md` ("Narrow-screen list layout") no longer claim that the `screen` media query alone makes printing show the table. They now state that Edge and Firefox still report the narrow query when printing starts, and that the `beforeprint`/`afterprint` handling in `useNarrowLayout()` (with `flushSync`) prints the table (found in the manual test of this slice; decided by the user on 2026-12-10).
2. **Print tests end printing after each test.** `useNarrowLayout.test.tsx` (file-level `afterEach`) and the "printing" block of `UsersPage.test.tsx` fire `afterprint` after each test, while the component is still mounted, so a print test that fails midway cannot leave the hook's printing flag on for the next test.

### Verification performed

In the working tree, from `C:\Projekti\TransportManager\TransportManager-fe`:

- Temporary probe (removed afterwards; `git diff` shows no trace): with the first page print test made to fail after `beforeprint`, the second print test passed with the reset and failed without it.
- `useNarrowLayout.test.tsx`, `UsersPage.test.tsx`, and the breakpoint test: PASS, 103/103.
- `npm run lint`: PASS.
- `npm run build`: PASS (overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`).
- Full suite not rerun: only test cleanup and comments changed.

### Changed files

`TransportManager-fe/src/utils/narrowLayout.ts`, `TransportManager-fe/src/utils/useNarrowLayout.test.tsx`, `TransportManager-fe/src/pages/UsersPage.test.tsx`, `docs/DESIGN.md`, and this record. All were already in Review 1's commit proposal.
