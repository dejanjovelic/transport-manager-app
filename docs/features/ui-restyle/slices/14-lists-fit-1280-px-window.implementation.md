# Slice 14 — Every list fits a 1280 px window: implementation record

## Pass 1 - 2026-12-22 - initial

### Implemented

ui-restyle Slice 14, "Every list fits a 1280 px window". Frontend only.

- **Side menu breakpoint 1520 px:** at a window width of 1520 px or less, the side menu is hidden and `☰` is shown in the top bar. Above 1520 px the menu is always shown, as before. At 1520 px or less, `☰` opens the existing narrow-screen menu with all its existing rules, because those rules never depended on the width, only on the menu being open.
- **Only the menu moved:** these styles moved from the 860 px block to a new 1520 px block: the hidden menu, the open menu, the backdrop, and showing `☰`. Everything else stays at 860 px: top-bar padding, content padding, the `/lozinka` height, panel padding, list cards, and every list style.
- **An open menu closes above 1520 px:** it now stays open when the window only crosses 860 px. Focus stays where it is, as before.
- **Breakpoint in two places:** `$side-menu-hidden-max: 1520px` (with the mixin `side-menu-hidden`) in SCSS, and `sideMenuHiddenMaxWidthPx = 1520` in TypeScript, with a test that compares them.
- **Table cell padding:** 8 px at the sides of every list table cell and heading, instead of 12 px. The top and bottom padding stay as they were: 12 px in cells, 10 px in headings.
- **Vehicle table:** the `Registarska oznaka` heading may wrap onto two lines. The plates stay on one line.

### Decisions

None in this pass. Every rule was decided by the user on 2026-12-22 and recorded in `docs/DESIGN.md`, "Application look and navigation". The preview was approved with the branch name and the file name `sideMenuLayout.ts`. The user also asked for the user list and the driver list at 1280 px in the manual script. For information only, the user reported that on their laptop the page is 1536 px wide with horizontal browser tabs and 1482 px with Chrome's vertical tabs, and that the menu behind `☰` at 1482 px is expected. The 1520 px breakpoint stays.

### Changed files

- `TransportManager-fe/src/styles/_breakpoints.scss`: the new variable `$side-menu-hidden-max` and the mixin `side-menu-hidden`.
- `TransportManager-fe/src/utils/sideMenuLayout.ts` (new): the constant `sideMenuHiddenMaxWidthPx` and the query `sideMenuHiddenQuery`.
- `TransportManager-fe/src/styles/_layout.scss`: the menu rules (side menu, open menu, backdrop, `☰`) move to the 1520 px block. The top-bar padding and the other narrow rules stay in the 860 px block.
- `TransportManager-fe/src/layouts/AppLayout.tsx`: closing an open menu on widening now uses the 1520 px query instead of the 860 px one. Comments updated.
- `TransportManager-fe/src/styles/_lists.scss`: `padding: 12px 8px` on list table cells and headings, with an updated comment.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the `Registarska oznaka` heading gets the existing class `data-table__wrapping-heading`.
- `TransportManager-fe/src/test/screenWidth.ts`: the new test helper `setScreenWidth(px)` sets an exact width. `setScreen("wide" | "narrow")` is unchanged and now delegates to it.
- Tests: see below.
- Implementation record: `docs/features/ui-restyle/slices/14-lists-fit-1280-px-window.implementation.md` (this file).

### Tests added or changed

- `TransportManager-fe/src/utils/sideMenuLayout.test.ts` (new): the SCSS variable and the TypeScript constant are equal.
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`, new group "menu when the window width changes":
  - a menu opened at 390 px stays open at 861 and 1520 px;
  - a menu opened at 1280 px stays open at 860 and 861 px;
  - a menu opened at 1520 px closes at 1521 px; the page is no longer inert, focus stays on the menu entry, and does not move to `☰`;
  - a menu opened at 390 px closes at 1600 px.
  - The existing frame tests (focus return, Tab cycle, Escape, backdrop, Back/Forward, session warnings) run unchanged at the shared setup's 1280 px, which is now inside the menu-hidden range.
- `TransportManager-fe/src/layouts/sideMenuStyles.test.ts`: menu rules are now looked up in the 1520 px block, and the other narrow rules in the 860 px block. New tests:
  - the side menu is hidden at 1520 px or less;
  - the 1520 px block holds exactly the four menu selectors;
  - the 860 px block keeps the top bar, content, `/lozinka`, and panel rules, and none of the menu rules.
- `TransportManager-fe/src/styles/listStyles.test.tsx`:
  - cells and headings have 8 px left and right padding; cells keep 12 px top and bottom, and headings keep `padding-block: 10px` (read directly, because jsdom does not split `padding-block` into top and bottom values);
  - a heading marked `data-table__wrapping-heading` (`Registarska oznaka`, `Normativ potrošnje`) may wrap, an unmarked heading does not, and the plate does not.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: exactly `Registarska oznaka` and `Normativ potrošnje` carry the wrapping class.

### Verification performed

All checks ran on the final code in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe`.

| Check | Result |
|---|---|
| Focused run: `sideMenuLayout.test.ts`, `src/layouts`, `src/styles`, `VehiclesPage.test.tsx` | First run: 1 FAIL in my own new heading-padding assertion (jsdom does not expand `padding-block`). Fixed the assertion; the full run below covers it |
| `npm run lint` | PASS |
| `npm run build` | PASS; only the existing chunk-size warning. It rewrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/` |
| `npm test` | PASS, 53 files, 993 tests, 5 min 40 s (an idle run takes about 1 min; nothing else of this repository ran at the same time) |
| Mutation: `AppLayout` closes the menu on the old 860 px query | 3 of the 4 new width tests FAIL, as expected. Then restored from a byte-for-byte copy of the final file; no check needs rerunning |

`references/testing-rigor.md` did not apply. The slice involves no security, time, concurrency or locale, and no test depends on an order the environment decides.

### Acceptance criteria status

1. Menu hidden and `☰` shown at ≤1520 px; menu shown above it: **PASS** (style tests on the 1520 px block). Real rendering: **NOT VERIFIED**, manual steps 8 and 13–16.
2. Every narrow-menu rule applies at ≤1520 px: **PASS** (the existing frame tests run at 1280 px). Real rendering: **NOT VERIFIED**, manual step 17.
3. An open menu closes above 1520 px and stays open when the window only crosses 860 px: **PASS** (new layout tests). Real browser: **NOT VERIFIED**, manual steps 17–20.
4. Table-to-card switch and other narrow styles stay at 860 px: **PASS** (style test on the 860 px block; list tests unchanged). Real browser: **NOT VERIFIED**, manual steps 18–19.
5. 1520 px defined once in SCSS and once in TS, with a test: **PASS** (`sideMenuLayout.test.ts`).
6. 8 px horizontal padding, top and bottom padding unchanged: **PASS** (`listStyles.test.tsx`).
7. `Registarska oznaka` may wrap; plates never wrap; other rules unchanged: **PASS** (`listStyles.test.tsx`, `VehiclesPage.test.tsx`; the rule for `Rokovi` and the other headings keeps passing its existing tests).
8. `Izmeni` keeps its visible text: **PASS** (unchanged; existing tests). Real rendering: manual step 11.
9. Existing frame, list, and style tests pass: **PASS** (`npm test`).
- Slice goal, the lists fit at 1280, 1521 and 1536 px in a real browser: **NOT VERIFIED**, manual steps 7–16 and 21–25.

#### Manual test script

You need Edge or Chrome and your administrator account. Steps 5 and 6 create a driver and a vehicle, so the script starts with a database backup and ends by restoring it.

Exact widths are set with the device toolbar of the developer tools: F12, then Ctrl+Shift+M, then `Dimensions: Responsive`, and type the width and height into the two number fields next to it. The toolbar's scrollbars take no space, so steps 23–25 repeat the vehicle check in your real browser window, where the scrollbar takes space.

Two console checks are used. Type them into the `Console` tab of the developer tools and press Enter:

- **Page check:** `document.documentElement.scrollWidth - document.documentElement.clientWidth`. The result `0` means the page does not scroll sideways.
- **Table check:** `(t => t.scrollWidth - t.clientWidth)(document.querySelector('.table-scroll'))`. The result `0` means the list table does not scroll sideways inside its panel.

**Preparation**

1. Stop any running instance of the application (Ctrl+C in its terminal).
   Expected: no `dotnet` process of the application is running, so the backup is consistent.
2. In PowerShell, back up the database:
   `New-Item -ItemType Directory -Force C:\Temp\tm-backup-s14; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-s14\`
   Expected: `C:\Temp\tm-backup-s14` holds `transport-manager.db` and, if they existed, its `-wal` and `-shm` files.
3. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend in `wwwroot` was built after the last code change.
   Expected: the console reports that it listens on `https://localhost:7155`.
4. Sign in at `https://localhost:7155` as the administrator. Open the developer tools (F12), turn on the device toolbar (Ctrl+Shift+M), choose `Dimensions: Responsive`, and set the size to 1280 × 800.
   Expected: the home page with `☰` at the left of the top bar and no side menu.

**Reference data**

5. Click `☰`, choose `Vozači`, and click `Novi vozač`. In the `Novi vozač` panel, type `Aleksandar` in `Ime`, `Stojanović` in `Prezime`, `+381 64 1234567` in `Broj telefona`, and `Preuzima kamion u 6.00.` in `Napomena`. Click `Sačuvaj`.
   Expected: the panel closes and the table shows the row `Stojanović Aleksandar` with a note icon.
6. Click `☰`, choose `Vozila`, and click `Novo vozilo`. In the `Novo vozilo` panel, type `BG 999-ZZ` in `Registarska oznaka`, `Mercedes-Benz` in `Marka`, `Actros 1845` in `Model`, `9999999` in `Početna kilometraža (km)`, `32,5` in `Normativ potrošnje (l/100 km)`, `10.01.2027.` in `Registracija ističe`, and `01.12.2026.` in `Tehnički pregled`. Choose `Stojanović Aleksandar` in `Vozač`, then click `Sačuvaj`. (If you run this after 10.01.2027, use a registration date within the next 30 days and any past inspection date.)
   Expected: the panel closes. Type `BG 999` in the search field and press Enter. The table shows only `BG 999-ZZ`, with `Mercedes-Benz` over `Actros 1845`, `Stojanović Aleksandar`, `9.999.999 km`, and in `Rokovi` the line `Reg. 10.01.2027.` with `Uskoro ističe` above the line `Teh. 01.12.2026.` with `Isteklo`. The `Radnje` column has `Izmeni` and `Još ▾`.

**Vehicle list, 1280 px, menu hidden**

7. Keep the size at 1280 × 800 and the search `BG 999` on the `Vozila` page.
   Expected: the table, not cards; `☰` in the top bar; no side menu.
8. Run the page check in the console.
   Expected: `0`.
9. Run the table check in the console.
   Expected: `0`. No sideways scrollbar under the table.
10. Look at the plate cell and the `Registarska oznaka` heading.
    Expected: `BG 999-ZZ` is on one line. The heading is on one or two lines, whichever the room requires.
11. Look at the `Radnje` cell.
    Expected: `Izmeni` shows its pencil icon and its text, and `Izmeni` and `Još ▾` are on one line.
12. Look at the cell spacing.
    Expected: the cells are closer together at the sides than before (8 px), the rows are as tall as before, and nothing overlaps or is cut off.

**Both sides of the breakpoint**

13. Set the width to 1520.
    Expected: still `☰` and no side menu. The table check gives `0`.
14. Set the width to 1521.
    Expected: the side menu is shown at the left and `☰` is gone. The page check and the table check both give `0`.
15. Set the width to 1536.
    Expected: the side menu is shown. The page check and the table check both give `0`.
16. Set the width back to 1520.
    Expected: the side menu is hidden again and `☰` is back.

**Menu at the new width**

17. Set the width to 1280 and click `☰`.
    Expected: the menu opens below the top bar, the page below is dimmed, and focus is on `Početna`. Press Tab repeatedly: focus moves only through `☰`, the brand, the menu entries, `Promeni lozinku`, and `Odjavi se`, never into the dimmed page. Press Escape: the menu closes and focus is on `☰`.
18. Click `☰` again, then set the width to 1000.
    Expected: the menu stays open. Behind the backdrop the list still shows the table, not cards.
19. Set the width to 800.
    Expected: the menu stays open. Behind the backdrop the list now shows cards (the 860 px switch).
20. Set the width to 1521.
    Expected: the menu closes by itself and is shown at the side; the page is no longer dimmed and the table is back.

**User and driver lists, 1280 px**

21. Set the width to 1280, click `☰`, and choose `Korisnici`.
    Expected: the user table. The page check and the table check both give `0`. The rows look as before with tighter side spacing, and `Izmeni` keeps its text.
22. Click `☰` and choose `Vozači`.
    Expected: the driver table with `Stojanović Aleksandar`, the note icon, and `BG 999-ZZ` in `Vozilo`. The page check and the table check both give `0`. `Izmeni` keeps its text.

**Your real browser window (scrollbar takes space)**

23. Turn off the device toolbar (Ctrl+Shift+M) and maximise the window with horizontal tabs. Choose `Vozila` from the side menu, search `BG 999`, and run `innerWidth` in the console.
    Expected: `1536` (the width you reported), and the side menu is shown.
24. Run the page check and the table check.
    Expected: both `0`.
25. Optional: switch Chrome to vertical tabs, reload, and run `innerWidth`, the page check, and the table check.
    Expected: `1482`, `☰` shown and no side menu, and both checks `0`.

**Restore**

26. Stop the application with Ctrl+C in its terminal and wait for the prompt.
    Expected: no `dotnet` process of the application is running. If it still runs, the database files stay locked and the restore fails.
27. In PowerShell, restore the backup:
    `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Temp\tm-backup-s14\* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
    Expected: the database folder holds exactly the files from the backup; `BG 999-ZZ` and `Stojanović Aleksandar` are gone.

### Scope check

- The change stayed inside the slice. Not done: an icon-only `Izmeni`, an icon-only menu strip, moving any other breakpoint, card layout changes, and any API change. `docs/DESIGN.md` needed no change.
- `setScreenWidth` in the shared test helper is new; the existing `setScreen` calls behave exactly as before.

### Remaining issues

- The manual script has not been run yet: the real-browser parts of criteria 1–4 and the slice goal are **NOT VERIFIED**.
- The full frontend test run took 5 min 40 s instead of about 1 minute, but passed.

### Git state

- Working branch: `claude/ui-restyle-lists-fit-1280-px`.
- Base: `master` at `1df7f2a7dcaadf8cd8306faaa4bf9f2e9261b62f`. HEAD is the same commit, with no new commits.
- The working tree contains only the slice changes listed above, plus the ignored, rebuilt `wwwroot/`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The manual script above is still to be run by the user for the real-browser parts.
