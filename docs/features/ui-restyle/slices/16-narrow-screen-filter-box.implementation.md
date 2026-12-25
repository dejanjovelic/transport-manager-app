# Slice 16 — Filter box on narrow screens: implementation record

## Pass 1 - 2026-12-25 - initial

### Implemented

Slice 16, "Filter box on narrow screens". At 860 px or less, `/korisnici`, `/vozaci`, and `/vozila` open with their filters closed in one box. Its title shows the number of active filters, and the line under it shows what limits the list. Above 860 px, and in print, the filters are always visible, without the title and the line.

### Decisions

No material decision was open. Behavior choices approved by the user in the preview on 2026-12-25:

- the title spans the full width, with an arrow on the right (down when closed, up when open);
- focus stays on the title after opening;
- the box remembers whether it was open when the width crosses 860 px, while the user stays on the page;
- a box that was never opened is closed after a switch to narrow, also when the user was typing; the text is kept, the field loses focus.

Addition by the user with the approval: a style rule must hide the closed form, because `.filter-bar` sets `display: flex`, which overrides the browser's rule for `hidden`; a style test must fail without that rule; and the closed form must be checked in a real browser at 360 px on all three lists.

### Changed files

- `TransportManager-fe/src/components/FilterBox.tsx` (new): the shared box. It renders the filter form of each list, so the form stays mounted in both layouts.
- `TransportManager-fe/src/utils/statusSwitchLabels.ts` (new): the status texts and their types, moved from `StatusSwitch.tsx`, so the switch and the line use one source.
- `TransportManager-fe/src/components/StatusSwitch.tsx`: imports those texts and types.
- `TransportManager-fe/src/pages/UsersPage.tsx`, `TransportManager-fe/src/pages/DriversPage.tsx`, `TransportManager-fe/src/pages/VehiclesPage.tsx`: use the box and give it the status, the other active filters, and the applied search.
- `TransportManager-fe/src/styles/_lists.scss`: `.filter-bar[hidden] { display: none; }`, and the look, wrapping, and touch height of the box.
- Tests: see below.

Implementation record: `docs/features/ui-restyle/slices/16-narrow-screen-filter-box.implementation.md` (this file). `docs/DESIGN.md` was not changed.

### Tests added or changed

- `TransportManager-fe/src/components/FilterBox.test.tsx` (new): Enter and Space, announced state, focus, Tab, counting and order, 860 and 861 px, remembered open state.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`, `TransportManager-fe/src/pages/DriversPage.test.tsx`, `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: a new group for the box on each list (start, examples, sort, applied and typed search, no request and nothing lost, wide screen, print). The existing narrow-screen tests that use the filters open the box first; their checks are unchanged.
- `TransportManager-fe/src/styles/listStyles.test.tsx`: the closed form is really hidden, the line wraps, and the title is 44 px on touch screens and 34 px with a mouse.
- `TransportManager-fe/src/test/filterBox.ts` (new): test helper that finds and opens the box.

### Verification performed

On the final code, in the working tree.

- `npm run lint`: **PASS**.
- `npm run build`: **PASS**. It overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm test`: **PASS**, 57 files, 1099 tests, 253 s.
- Mutations, each restored afterwards (the diff was compared equal). Every one was caught:
  - `.filter-bar[hidden]` rule removed: the style test "really hides the closed form" failed;
  - form never hidden: 4 tests in `FilterBox.test.tsx` failed;
  - form removed from the page while closed: 2 driver-list tests failed;
  - status always counted: 4 driver-list tests failed;
  - wrapping rule removed: 1 style test failed;
  - 44 px rule reduced to 34 px: 1 style test failed;
  - search not counted: 1 test in `FilterBox.test.tsx` failed.
- Real browser: **PASS**. Headless Edge ran a production build of this code, with the project's real styles, against a small local server with sample data. The backend and the database were not used. Results were the same on all three lists unless noted:
  - 360 px, closed: the form has `display: none`, height 0, and is not visible. Fourteen Tab presses from the top never entered it; Tab goes from `Filteri` to the first card button.
  - 360 px, opened with Enter: the form is visible, the next Tab reaches the first status button, and no request is sent.
  - 360 px, several filters and one 60-letter word: the line wraps to three lines (59 px), nothing is cut off, and the page does not scroll horizontally.
  - 860 px, closed: the form is hidden. 861 px: the filters are visible without the box, the text is kept, and no request is sent.
  - Print from 360 px: at `beforeprint` the page has the table and the visible filters, without the box.
  - Title height: 34 px with a mouse; 44 px with emulated touch (measured on the vehicle list).
- Repeated runs: **NOT APPLICABLE**; the shared test setup and timing are unchanged.
- Backend build and tests: **NOT RUN**; no backend file changed.

### Acceptance criteria status

1. Opens closed; controls not visible, reachable, or read: **PASS** (page tests, real browser). No actual screen reader was used.
2. Title opens and closes with click, Enter, Space; announced as a button with its state: **PASS** (`FilterBox.test.tsx`, by role and `aria-expanded`). No actual screen reader was used.
3. Stays open after a filter, sort, or search: **PASS** (page tests).
4. Title and line match the examples; status always shown, counted only when changed: **PASS** (page tests).
5. Sort neither counted nor shown: **PASS** (page tests).
6. Typed text ignored until applied; an empty search removes it: **PASS** (page tests).
7. No request, nothing lost on opening, closing, or crossing 860 px: **PASS** (page tests, real browser).
8. Long line wraps, no horizontal scrolling: **PASS** (style test, real browser).
9. Title 44 px on touch, 34 px with a mouse: **PASS** (style test, emulated touch). A physical touch device: **NOT VERIFIED**.
10. Wide filter bars unchanged: **PASS** (existing wide-screen tests unchanged, 861 px in the real browser).
11. Print from a narrow window: **PASS** for the page content at print time (page tests, real browser). The preview as the user sees it: **NOT VERIFIED**, manual steps 17-19.
12. `Aktivni nalozi` outside the box: **PASS** (user-list test).

#### Manual test script

You need Edge and your administrator account. The script only reads data, so no backup is needed. Do not reload the page or type a URL unless a step says so.

**Preparation**

1. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`.
2. Open `https://localhost:7155` in Edge and sign in as the administrator.
   Expected: the home page.
3. Press F12, then Ctrl+Shift+M (device toolbar). Choose `Dimensions: Responsive` and set the size to 360 × 800.
   Expected: the page is shown as on a phone.

**Drivers at 360 px**

4. Click `☰`, then `Vozači`.
   Expected: under the heading `Vozači` there is `Filteri` with a down arrow and the line `Aktivni`. No filter is visible, and the list follows directly.
5. Click `Filteri`.
   Expected: the arrow points up and all filters appear.
6. In `Vozilo`, choose `Sa vozilom`.
   Expected: the title is `Filteri (1)`, the line is `Aktivni · Sa vozilom`, and the box stays open.
7. In `Pretraga`, type `petr`, but do not apply it.
   Expected: the title and the line do not change.
8. Click `Filteri (1)` twice.
   Expected: the box closes and opens again. `Sa vozilom` and `petr` are still there.
9. Click `Pretraži`.
   Expected: the title is `Filteri (2)`, the line is `Aktivni · Sa vozilom · „petr“`, and the box stays open.
10. Replace the search text with `abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghij` and press Enter.
    Expected: the line wraps to more lines, the whole word can be read, and the page does not scroll sideways. The list may show `Nema vozača za prikaz.`

**Breakpoint and title height**

11. Set the width to 860.
    Expected: the box is still open, with the same title and line.
12. Set the width to 861.
    Expected: the title and the line are gone, and the filters are visible with the same choices and text.
13. Set the width to 360. In the `Console` tab run `[matchMedia('(any-pointer: coarse)').matches, document.querySelector('.filter-box__title').offsetHeight]`.
    Expected: `[true, 44]`. If the first value is `false`, open the toolbar's `⋮` menu, choose `Add device type`, set the type to `Mobile`, and run it again.

**Users and vehicles**

14. Click `☰`, then `Korisnici`.
    Expected: the `Aktivni nalozi` card is above the list, outside the box. The box is closed with `Filteri` and `Aktivni`.
15. Open the box, click `Svi`, and in `Uloga` choose `Operater`.
    Expected: `Filteri (2)` and `Svi · Operater`.
16. Click `☰`, then `Vozila`. Open the box, click `Sva`, in `Operativni status` choose `Na servisu`, and tick `Samo sa upozorenjem`.
    Expected: `Filteri (3)` and `Sva · Na servisu · Samo sa upozorenjem`.

**Print**

17. Turn off the device toolbar (Ctrl+Shift+M) and close the developer tools (F12). Make the Edge window itself as narrow as it goes.
    Expected: the narrow layout with the filter box.
18. Click `☰`, then `Vozači`, and press Ctrl+P.
    Expected: the preview shows the driver table and the filters as on a wide screen, without `Filteri`. If there are no active drivers, it shows `Nema vozača za prikaz.` instead of the table.
19. Click `Otkaži` / `Cancel` in the print window.
    Expected: the narrow page with the filter box is back.

**End**

20. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back.

### Scope check

The change stayed inside the slice. The API, filter options, search rules, and wide-screen layout are unchanged. The trip, client, and city lists, a clear-all button, and remembering the state after leaving the page are not included.

### Remaining issues

- The manual script has not been run by the user.
- The full test run took 253 s; an idle run normally takes about 1 minute. No test failed or timed out, and the cause was not investigated.

### Git state

- Working branch: `claude/ui-restyle-narrow-screen-filter-box`.
- Base: `master` at `e41a6e12d888c9b0864456e22bbaa3d941b9cba4`. HEAD is the same commit.
- The working tree contains only the slice changes listed above, plus the ignored, rebuilt `wwwroot/`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The manual script is still to be run by the user.

## Pass 2 - 2026-12-25 - correction

Requested by the user before the review: the opened filters were hard to tell apart from the list. The user also reported that all 20 steps of the Pass 1 manual script matched. The slice still needs its review.

### Implemented

Slice 16, "Filter box on narrow screens": the filter box is pale blue on narrow screens, on all three lists. The wide layout, printing, texts, and behavior are unchanged.

### Decisions

Decided by the user on 2026-12-25 and recorded in `docs/DESIGN.md`, "Narrow-screen filter box", "Colours", and in two new acceptance criteria of the slice:

- the colours of the box, its text, fields, and status switch, with no line between the title part and the opened form;
- from the preview, approved by the user: the `$c-primary-border` hover background, the solid focus ring, the unchanged checkbox text colour, and the rounded top corners;
- added by the user with the approval: the hover background only on devices that really have hover, and neither it nor the old grey hover after a tap on a touch-only device; hover elsewhere is unchanged.

### Changed files

- `TransportManager-fe/src/styles/_lists.scss`: the colours, border, corners, hover, and focus of the box, all inside the narrow layout. The box's earlier border and text colours moved there.
- `TransportManager-fe/src/components/FilterBox.tsx`: the class `filter-box--open` while the box is open, which removes the inner line.
- `TransportManager-fe/src/styles/listStyles.test.tsx`: see below.
- `docs/DESIGN.md`: the decision.
- `docs/features/ui-restyle/slices/16-narrow-screen-filter-box.md`: two criteria added; the wide-screen criterion now also names the colours.
- `docs/features/ui-restyle/slices/16-narrow-screen-filter-box.implementation.md`: this entry.

### Tests added or changed

`TransportManager-fe/src/styles/listStyles.test.tsx`, five new tests: background and border closed and open; text colours and contrast; hover only with `hover: hover` and no colour change after a tap; focus rings; current colours kept on a wide screen and in print. The shared helper that works out the winning style can now also check a wide screen, hover, and keyboard focus. Its weighing of `:where()` selectors with nested brackets was wrong and is fixed.

### Verification performed

On the final code, in the working tree.

- `npm run lint`: **PASS**. `npm run build`: **PASS**; it overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm test`: **PASS**, 57 files, 1104 tests, 146.42 s.
- Mutations, each restored afterwards (file checksums equal). Each made exactly one style test fail: hover rule not limited to hover devices; old grey hover left on touch; label colour also outside the narrow layout; line between title and form; `$c-muted` labels; pale focus ring.
- Real browser: **PASS**. Headless Edge, a production build whose style file is identical to the final build, a local server with sample data; the backend and the database were not used. Same results on `/korisnici`, `/vozaci`, and `/vozila`:
  - 360 px, closed and open: background `#eff6ff`, bottom border `#bfdbfe` only at the bottom of the box, no gap or line between the title part and the form, and all decided text and control colours. The status switch keeps its height of 34 px.
  - Mouse hover: `#bfdbfe` on the title, an unselected status button, and `Pretraži`; the selected status button does not change.
  - Keyboard focus: the 2 px blue outline or ring on every control, including the title and the checkbox.
  - 861 px: the previous colours, no box.
  - Print from 360 px: no box at `beforeprint`, and the previous colours with print styles.
  - Touch emulation (`hover: hover` false): real touch events opened and closed the box. Edge kept the title in the hover state after the tap, and its colour stayed the same, `#1d4ed8` on the pale blue. `Pretraži` kept its colours after a tap. A tapped status button takes the selected colours, because it becomes selected; an unselected one in a forced hover state kept its normal colours. As a control, the same forced hover changed the colours with a mouse.
  - A first version of the touch check was discarded: its simulated taps did not reach the page.
- Not repeated from Pass 1: the browser checks of the long line, the Tab order while closed, and requests; the code behind them did not change, and their tests ran in the full run.
- Backend build and tests: **NOT RUN**; no backend file changed.

### Acceptance criteria status

1. Opens closed; controls not visible, reachable, or read: **PASS** (page tests; Pass 1 browser check and manual test).
2. Title opens and closes with click, Enter, Space; announced with its state: **PASS** (`FilterBox.test.tsx`, by role and `aria-expanded`). No actual screen reader was used.
3. Stays open after a filter, sort, or search: **PASS** (page tests, manual test).
4. Title and line match the examples: **PASS** (page tests, manual test).
5. Sort neither counted nor shown: **PASS** (page tests).
6. Typed text ignored until applied: **PASS** (page tests, manual test).
7. No request, nothing lost: **PASS** (page tests).
8. Long line wraps, no horizontal scrolling: **PASS** (style test, manual test).
9. Title 44 px on touch, 34 px with a mouse: **PASS** (style test, manual test with emulated touch). A physical touch device: **NOT VERIFIED**.
10. Pale blue box with the decided colours and contrast: **PASS** (style tests, real browser). How it looks to the user: **NOT VERIFIED**, manual steps 4-6.
11. Clear hover and focus; hover colour only with real hover: **PASS** (style tests, real browser with emulated touch). A physical touch device: **NOT VERIFIED**.
12. Wide filter bars unchanged, including colours: **PASS** (style test, 861 px in the real browser).
13. Print from a narrow window: **PASS** (page tests, real browser; manual test in Pass 1, before the new colours).
14. `Aktivni nalozi` outside the box: **PASS** (user-list test, manual test).

#### Manual test script

It only reads data, so no backup is needed. Do not reload the page or type a URL unless a step says so.

1. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: it listens on `https://localhost:7155`.
2. Open `https://localhost:7155` in Edge and sign in as the administrator.
   Expected: the home page.
3. Make the Edge window as narrow as it goes, without the developer tools.
   Expected: the narrow layout.
4. Click `☰`, then `Vozači`.
   Expected: the closed box is pale blue with a blue title and arrow and a blue line at its bottom.
5. Click `Filteri` and move the mouse away.
   Expected: the title, line, and filters are one pale blue box without a line inside it. The fields are white and `Aktivni` is blue with white text.
6. Move the mouse over `Filteri`, then `Neaktivni`, then `Pretraži`, without clicking.
   Expected: each turns darker blue under the mouse and back when the mouse leaves.
7. Click `☰`, then `Vozila`, open the box, click `Aktivna`, and press Tab until focus has passed `Samo sa upozorenjem` and reached `Pretraži`.
   Expected: every control you reach has a clear blue ring.
8. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive`, set 360 × 800, and in the `Console` tab run `matchMedia('(hover: hover)').matches`.
   Expected: `false`. If it is `true`, open the toolbar's `⋮` menu, choose `Add device type`, set `Mobile`, and run it again.
9. Click the title of the box twice.
   Expected: the box closes and opens, and the title does not stay darker blue.
10. Set the width to 861.
    Expected: the filters are white and grey, as before this change.
11. Press Ctrl+C in the terminal.
    Expected: the application stops.

### Scope check

Only the look of the box changed. Hover and focus outside the box are unchanged. No new colour token was added.

### Remaining issues

- The new manual script has not been run by the user.

### Git state

- Working branch: `claude/ui-restyle-narrow-screen-filter-box`. Base: `master` at `e41a6e12d888c9b0864456e22bbaa3d941b9cba4`. HEAD is the same commit.
- The working tree contains only the slice changes of both passes, plus the ignored, rebuilt `wwwroot/`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The new manual script is still to be run by the user.
