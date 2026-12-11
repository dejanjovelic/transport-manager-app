# Slice 10 — Show the driver list in the new look: implementation record

## Pass 1 - 2026-12-11 - initial

### Implemented

ui-restyle Slice 10, "Show the driver list in the new look". `/vozaci` now has the shared page head with the title `Vozači`, the list panel, the restyled table (`Prezime i ime`, `Broj telefona`, `Status` with an `Aktivan`/`Neaktivan` pill, inactive rows muted), the shared empty state, and the shared pager line `Prikazano N od M` with the page buttons. At 860 px or less it shows one card per driver instead of the table: the heading `Prezime Ime`, the phone number in the middle area, no state pill, and no bottom area. Paging uses the same state and pager in both layouts.

### Decisions

None. No material decision came up. Behavior choices shown in the approved preview:

- A card of a driver without a phone number has no middle area (no empty line); the table keeps its empty cell. This is how the user cards already treat empty contact data.
- An inactive driver's card looks like an active one until vehicles-and-drivers Slice 13 adds the pill and the inactive card, as the slice says.
- The state column keeps the heading `Status`, as on the user list.

The user added to the approved preview: the manual script prints `/vozaci` from a narrow window in Edge, Chrome, and Firefox.

### Changed files

- `TransportManager-fe/src/pages/DriversPage.tsx`: the page rebuilt on the shared list parts (`page-head`, `list-panel`, `data-table`, `EmptyState`, `ListPager`, `CardList`, `useNarrowLayout`); the driver card definition; the pill and the muted-row class on the table row. The loading, empty, and failure texts are unchanged.
- `TransportManager-fe/src/components/StatusPill.tsx` (new): the `Aktivan`/`Neaktivan` pill, moved unchanged out of `UsersPage.tsx`, so both lists use the same component.
- `TransportManager-fe/src/pages/UsersPage.tsx`: uses the moved `StatusPill`; no other change.
- `TransportManager-fe/src/components/CardList.tsx`: `actions` is optional; a card without actions has no bottom area, so a driver card does not end with an empty 12 px area. User cards always have actions and are unchanged.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`: new tests (below); existing tests unchanged.
- `TransportManager-fe/src/components/CardList.test.tsx`: one new test for a card without actions.
- `docs/features/ui-restyle/slices/10-driver-list-in-new-look.implementation.md`: this record.

No styles changed: the existing list styles cover the driver list. No backend, contract, or generated file changed.

### Tests added or changed

`TransportManager-fe/src/pages/DriversPage.test.tsx`, existing tests unchanged; added:

- the pill (`status-pill--active` / `status-pill--inactive`) and the muted class only on the inactive row;
- the `Vozači` heading in the page head and the pager line `Prikazano 2 od 27`;
- narrow screen: cards in the card list, no table, headings `Anić Marko` and `Bojić Jovan`, the phone in the middle area, no middle area without a phone, no `Aktivan`/`Neaktivan` text, no buttons, no bottom area, no note, pager line `Prikazano 2 od 2`;
- narrow screen: paging from page 1 to page 2 with the same requests (`[1, 2]`) and button states as the wide-screen paging test, and no table;
- narrow screen: an empty list shows `Nema vozača za prikaz.` and no card list.

`TransportManager-fe/src/components/CardList.test.tsx`: a card without actions has no bottom area.

### Verification performed

All on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter).

- Baseline before changes: `npx vitest run src/pages/DriversPage.test.tsx src/components/CardList.test.tsx`: PASS, 16 tests.
- Same focused run after the changes: PASS, 22 tests.
- `npm run lint`: PASS.
- `npm run build` (includes `check:api` and `tsc -b`): PASS. It rewrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm test` (full run, idle machine, 81 s): PASS, 36 files, 638 tests.
- The manual-script helper `add_test_drivers.py` ran on a copy of the local database in the session scratchpad and added 27 drivers, 1 of them inactive; the real database was not touched.
- Real browser rendering and printing: NOT VERIFIED, waiting for the manual script below.

### Acceptance criteria status

1. `/vozaci` shows the page head, the restyled table with the three columns, and the pager line: PASS (tests: column headers, pill and muted row, page head and pager line). The real look is in the manual script.
2. With a narrow screen stubbed, cards are shown and no table is in the DOM; heading `Prezime Ime`, phone in the middle, no state pill: PASS (narrow-screen card test).
3. Paging works identically in both layouts: PASS (wide and narrow paging tests with the same requests and button states).
4. The existing driver-list tests pass, adjusted only for the new structure: PASS (no existing test needed a change; all pass).

Printing from a narrow window and the real card rendering: NOT VERIFIED until the manual script is run.

#### Manual test script

Needs a screen at least 1920 px wide with Windows scaling at 100 %, Edge, Chrome, and Firefox, Python, and an administrator account. The application cannot create drivers yet, so step 3 adds 27 test drivers directly to the database; step 21 restores the backup. The helper script is `C:\Users\Dejan\AppData\Local\Temp\claude\s\927146138389\scratchpad\add_test_drivers.py`. If that folder was cleared, ask for the script again.

Preparation

1. Stop any running instance of the application (Ctrl+C in its terminal).
   Expected: no `dotnet` process of the application is running; the backup in the next step is then consistent.
2. In PowerShell, back up the database:
   `New-Item -ItemType Directory -Force C:\Temp\tm-backup-s10; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-s10\`
   Expected: `C:\Temp\tm-backup-s10` holds `transport-manager.db` and, if they existed, `transport-manager.db-wal` and `transport-manager.db-shm`.
3. Run `python C:\Users\Dejan\AppData\Local\Temp\claude\s\927146138389\scratchpad\add_test_drivers.py C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db`
   Expected: it prints `(27, 1)`: 27 drivers, 1 inactive (`Bojić Jovan`), and `Cvetić Ana` has no phone number.
4. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend in `wwwroot` was built after the last code change.
   Expected: the console reports that it listens on `https://localhost:7155`.

Part A: wide screen (Edge)

5. Open `https://localhost:7155/login`, maximize the window, press Ctrl+F5, and sign in as the administrator.
   Expected: the home page with the side menu.
6. Click `Vozači` in the side menu.
   Expected: the `Vozači` title, then a white panel with a table in the user list's look: headings `PREZIME I IME`, `BROJ TELEFONA`, `STATUS`; green `Aktivan` pills; the `Bojić Jovan` row is grey with a grey `Neaktivan` pill; the `Cvetić Ana` row has an empty phone cell. Below the table: `Prikazano 25 od 27` and the buttons `Prethodna` (blocked), `Strana 1 od 2`, `Sledeća`.
7. Click `Sledeća`.
   Expected: `Strana 2 od 2`, `Prikazano 2 od 27`, two rows, the last is `Živković Marko`.
8. Click `Prethodna`.
   Expected: page 1 again, as in step 6.

Part B: narrow screen and printing. Run steps 9–16 in Edge, then in Chrome, then in Firefox. Close the browser's other tabs of the application first, so an older page version is not used. In Chrome and Firefox, sign in first as in step 5 and click `Vozači`.

9. Press Ctrl and + until the zoom is 250 % (Firefox offers 240 % and 300 %: use 300 %). If the table is still shown, raise the zoom one step. At 250 % a 1920 px screen gives a page width of about 768 px, below 860 px.
   Expected: the `☰` menu button replaces the side menu, and cards replace the table. Each card shows the name in bold (`Anić Marko`), the phone number below it, no `Aktivan`/`Neaktivan` pill, and no buttons. `Cvetić Ana` shows only the name. `Bojić Jovan` looks like the other cards. Below the cards: `Prikazano 25 od 27` and the page buttons.
10. Click `Sledeća` below the cards.
    Expected: `Strana 2 od 2` and two cards, the last is `Živković Marko`.
11. Click `Prethodna`.
    Expected: page 1 with 25 cards.
12. Press Ctrl+P.
    Expected: the print preview shows the drivers as a table with the headings `Prezime i ime`, `Broj telefona`, `Status`, not as cards. Note what you see.
13. Close the print dialog with its Cancel button (`Otkaži`).
    Expected: the page shows the cards again, as in step 9.
14. Click `Sledeća`, then press Ctrl+P.
    Expected: the print preview shows a table with the two drivers of page 2.
15. Close the print dialog with Cancel.
    Expected: the two cards of page 2 are shown again.
16. Press Ctrl+0 to reset the zoom.
    Expected: the side menu and the table return, still on page 2 (`Strana 2 od 2`).

Part C: touch-screen view (Edge or Chrome)

17. On `Vozači`, press F12, then Ctrl+Shift+M (device toolbar). Choose `iPhone 12 Pro` in the device list and press F5.
    Expected: the page is 390 px wide and shows the cards of page 1, as in step 9.
18. Press Ctrl+Shift+M to leave the device toolbar, close DevTools, and press F5.
    Expected: the table is shown.

Clean-up

19. Sign out with `Odjavi se` in the side menu and close the browsers.
    Expected: the sign-in page.
20. Stop the application with Ctrl+C in its terminal.
    Expected: the terminal returns to the prompt. The restore must not run while the application is running, because it holds the database file.
21. Restore the database in PowerShell:
    `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Temp\tm-backup-s10\* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
    Expected: the database folder holds exactly the files from the backup; no `-wal` or `-shm` file that was not in the backup remains.

Report the results of steps 6, 9, 12, and 14 in each browser.

### Scope check

The change stays inside the slice. Not included: filters, search, and sort; `Novi vozač` and every row action; the `Vozilo` column; the pill and the inactive look on the card. The `StatusPill` move and the optional bottom area of a card were in the approved preview.

### Remaining issues

- The real rendering and the printing in Edge, Chrome, and Firefox wait for the manual script.
- Unrelated, not changed: after this slice no page uses the base `.users-table` table rules in `TransportManager-fe/src/styles/main.scss` any more. Its `.users-table__row--inactive` rule is still used by both lists to mute inactive rows.

### Git state

- Working branch: `claude/ui-restyle-driver-list`, created from `master` at `b7eb076c9fd039e42e244a697ecf8e0765a83d3a`; HEAD is the same commit.
- The working tree holds only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice. Blocker: the manual script (real card rendering, and printing from a narrow window in Edge, Chrome, and Firefox) waits for the user's results. Everything else is implemented and verified.

Suggested commit message, once the manual check passes:

```
feat(ui-restyle): show the driver list in the new look

The driver list gets the shared page head, list panel, table look with
the Aktivan/Neaktivan pill and muted inactive rows, empty state, and
pager line. At 860 px or less it shows one card per driver with the
name and the phone number. The status pill moves into a shared
component, and a card without actions has no bottom area.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

## Manual check results - 2026-12-11

Reported by the user for the manual test script of pass 1. No code changed after pass 1, so the automated results of pass 1 still apply to the final code.

- Edge, Chrome, and Firefox: PASS, with the counts corrected by the user to the 26 active drivers.
- Error in the pass 1 script: steps 6, 7, and 9 expected all 27 test drivers (`Prikazano 25 od 27`) and a grey `Bojić Jovan` row. The driver list API returns only active drivers (`DriverService.GetDriversAsync` filters on `IsActive`, as built by vehicles-and-drivers Slice 01), so the list shows 26 drivers (`Prikazano 25 od 26`) and `Bojić Jovan` does not appear. The code is correct; only the script's expectations were wrong.
- Consequence: the grey `Neaktivan` pill and the muted inactive row were not seen in a real browser, because the list cannot show an inactive driver until vehicles-and-drivers Slice 14 adds the `Neaktivni`/`Svi` filter. They are covered by the page test with an inactive driver and use the same styles as the inactive rows of the user list.
- Printing from a narrow window (steps 12 and 14): PASS in all three browsers. The printout is a table, and the cards return after printing.
- Observation, Edge only: while the print dialog is open, the page behind it shows the table; the cards return when the dialog closes. Chrome shows the cards behind the dialog. This follows from the confirmed printing rule: `useNarrowLayout()` reports the wide layout from `beforeprint` until `afterprint`, and Edge fires `afterprint` only when its dialog closes. No code change is needed (decided by the user on 2026-12-11).

Acceptance criteria status after the manual check: criteria 1–4 PASS; the real card rendering and the printing from a narrow window, NOT VERIFIED after pass 1, are now PASS.

### Handoff

Ready for review-slice. The suggested commit message of pass 1 stays unchanged.
