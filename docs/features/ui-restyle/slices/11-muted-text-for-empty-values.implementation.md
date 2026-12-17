# Slice 11 — Show empty values as muted text instead of `—`: implementation record

## Pass 1 - 2026-12-17 - initial

### Implemented

ui-restyle Slice 11, "Show empty values as muted text instead of `—`". Lists, narrow-screen cards, and dialogs no longer show `—` for an empty value. They show a muted italic text instead: `Bez vozača`, `Bez vozila`, `Nepoznat status`, and `nije uneto` in lists and cards, and `nema` and `nepoznat` in the two dialogs. The user list's contact column shows only the values that exist, and one `nije uneto` when both are missing. The driver picker's "no driver" option reads `— Bez vozača —` and is not italic.

### Decisions

None. All texts come from `docs/DESIGN.md`, "Application look and navigation", "Empty values" (decided by the user on 2026-12-17). Behavior choices shown in the approved preview:

- In the dialogs, the muted word (`nema`, `nepoznat`) is not bold, unlike the dialogs' real values (for example the plate), so that "nothing here" does not look like data.
- The empty-value text is plain text with no separate screen-reader label, so it is read as written (required by the slice).

### Changed files

- `TransportManager-fe/src/components/ExpiryDate.tsx`: `EmptyValue` takes the text to show (required) instead of always showing `—`; an absent deadline shows `nije uneto`.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: unknown status `Nepoznat status`, no driver `Bez vozača`, no consumption norm `nije uneto`, in the table and the card.
- `TransportManager-fe/src/pages/DriversPage.tsx`: no vehicle `Bez vozila` in the table and the card; a missing phone number shows `nije uneto` in the table only (the card still leaves the phone line out).
- `TransportManager-fe/src/pages/UsersPage.tsx`: the contact block shows only the existing email and phone lines, and `nije uneto` when both are missing. The card still leaves the block out when both are missing (unchanged condition).
- `TransportManager-fe/src/components/AssignVehicleDriverDialog.tsx`: `Trenutni vozač: nema` in muted italic; picker option `— Bez vozača —`.
- `TransportManager-fe/src/components/ChangeVehicleStatusDialog.tsx`: `Trenutni status: nepoznat` in muted italic.
- `TransportManager-fe/src/components/CreateVehicleDialog.tsx`: picker option `— Bez vozača —`.
- `TransportManager-fe/src/styles/_lists.scss`: `.empty-value` adds `font-style: italic` (colour unchanged, `$c-muted`).
- Test files: see below.
- `docs/features/ui-restyle/slices/11-muted-text-for-empty-values.implementation.md`: this record.

No backend, contract, or generated file changed.

### Tests added or changed

- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: table rows expect `Bez vozača`, `nije uneto`, `Reg. nije uneto`, `Teh. nije uneto`; the styling test lists every empty value in order (all `.empty-value`), checks the accessible names of the unknown-status vehicle's cells, and that no `—` is shown. Narrow screen: the third card's labelled lines (`Vozač` `Bez vozača`, `Normativ potrošnje`, `Registracija ističe`, `Tehnički pregled` `nije uneto`), no `—`; new test: the card of an unknown-status vehicle shows `Nepoznat status` in muted italic.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`: table row `nije uneto` and `Bez vozila` with their accessible names and class; card shows `Bez vozila`, no phone line, no `nije uneto`, no `—`.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`: the existing column test expects `nije uneto` for the users without contact; new group "empty contact values on the user list": email only, phone only, and neither in the table (one `nije uneto`, accessible name), and on a narrow screen no contact block for neither and only the existing line for the others.
- `TransportManager-fe/src/components/AssignVehicleDriverDialog.test.tsx`: `Bez vozača` in the row, `Trenutni vozač: nema` with the muted class, no `—`, option `— Bez vozača —` without the muted class.
- `TransportManager-fe/src/components/ChangeVehicleStatusDialog.test.tsx`: new test with an unknown status code: `Nepoznat status` in the row and `Trenutni status: nepoznat` with the muted class; `start()` takes an optional list row.
- `TransportManager-fe/src/components/CreateVehicleDialog.test.tsx`: option text `— Bez vozača —`.
- `TransportManager-fe/src/components/DeactivateVehicleDialog.test.tsx`: the row shows `Bez vozača` after deactivation.
- `TransportManager-fe/src/styles/listStyles.test.tsx`: `.empty-value` is italic and its colour has a contrast of at least 4.5:1 on white.

### Verification performed

All on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter).

- Focused run of the 8 affected test files: PASS, 231 tests.
- `npm run build` (includes `check:api` and `tsc -b`): PASS. It rewrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm run lint`: PASS.
- `npm test` (full run, 103 s): PASS, 47 files, 890 tests.
- `grep` for `"—"` and `>—<` in the frontend sources: only the tests' "no `—`" assertions remain.
- The manual-script helper `add_empty_values.py` ran on a copy of the local database in the session scratchpad; the real database was not touched.
- Real browser rendering (italic, colour, wide and narrow layout): NOT VERIFIED, waiting for the manual script below.
- `references/testing-rigor.md`: not applicable (display text only).

### Acceptance criteria status

1. No listed list, card, or dialog shows `—` for an empty value; each shows the given text in muted italic: PASS (page and dialog tests assert the texts, the `.empty-value` class, and the absence of `—`; style test for italic). Real look: manual script.
2. `Bez vozača` (vehicle) and `Bez vozila` (driver) in table and card: PASS (vehicle and driver page tests, wide and narrow).
3. `nije uneto` for a missing consumption norm in table and card: PASS (vehicle page tests).
4. `Reg. nije uneto` / `Teh. nije uneto` in `Rokovi`, `nije uneto` on the card's date lines: PASS (vehicle page tests).
5. `Nepoznat status` in table and card, `Trenutni status: nepoznat` in the dialog: PASS (vehicle page tests, new card test, new status dialog test).
6. `Trenutni vozač: nema` in `Dodeli vozača`: PASS (assign dialog test).
7. `nije uneto` for a driver without phone in the table; no phone line on the card: PASS (driver page tests).
8. User contact: email only, phone only, one `nije uneto` for neither; card without contact block for neither: PASS (new user list tests).
9. `— Bez vozača —` in `Dodeli vozača` and `Novo vozilo`, not italic: PASS (both dialog tests; option has no muted class).
10. The texts are in the accessible text of their cells: PASS (`toHaveAccessibleName` on vehicle, driver, and user cells).
11. Existing tests pass, adjusted only for the new texts: PASS (full run; changes to existing tests are text expectations only, plus the contact-line selector `.contact > *` that now also finds the `nije uneto` span).

#### Manual test script

Needs Edge or Chrome, Python, and your administrator account. The application cannot give a vehicle an unknown status or remove a user's email, so step 3 changes the database directly; step 20 restores the backup. The helper script is `C:\Users\Dejan\AppData\Local\Temp\claude\s\720011990618\scratchpad\add_empty_values.py`. If that folder was cleared, ask for the script again.

What the helper changes: vehicle `KG 100-AA` (already without driver, norm, and dates) gets the unknown status code `LEGACY`; a new active driver `Bezbrojević Test` without phone and vehicle is added; user `bojana@gmail.com` loses the phone (email only), `maja@gmail.com` loses email and phone (neither), and your administrator account loses its email (phone only; sign-in uses the username, so it still works).

Preparation

1. Stop any running instance of the application (Ctrl+C in its terminal).
   Expected: no `dotnet` process of the application is running; the backup in the next step is then consistent.
2. In PowerShell, back up the database:
   `New-Item -ItemType Directory -Force C:\Temp\tm-backup-s11; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-s11\`
   Expected: `C:\Temp\tm-backup-s11` holds `transport-manager.db` and, if they existed, its `-wal` and `-shm` files.
3. Run `$env:PYTHONIOENCODING="utf-8"; python C:\Users\Dejan\AppData\Local\Temp\claude\s\720011990618\scratchpad\add_empty_values.py C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db`
   Expected: three lines; the first ends with `('KG 100-AA', 'LEGACY')`, the second is `[('Bezbrojević', None)]`, the third shows `bojana@gmail.com` as `1, 0`, `maja@gmail.com` as `0, 0`, and your account as `0, 1`.
4. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend in `wwwroot` was built after the last code change.
   Expected: the console reports that it listens on `https://localhost:7155`.

Part A: wide screen

5. Open `https://localhost:7155/login` in a maximized window, press Ctrl+F5, and sign in as the administrator.
   Expected: the home page with the side menu.
6. Click `Vozila` in the side menu.
   Expected: the `KG 100-AA` row shows, in grey italic: `Nepoznat status` (Status), `Bez vozača` (Vozač), `nije uneto` (Normativ potrošnje), and in `Rokovi` `Reg. nije uneto` above `Teh. nije uneto` (`Reg.` and `Teh.` not italic). No `—` anywhere in the table.
7. On the `KG 100-AA` row, click `Još`, then `Promeni status`.
   Expected: the `Promena statusa vozila` dialog shows `Trenutni status: nepoznat`, with `nepoznat` grey italic, not bold.
8. Click `Otkaži`.
   Expected: the dialog closes; no change.
9. On the `KG 100-AA` row, click `Još`, then `Dodeli vozača`.
   Expected: the dialog shows `Trenutni vozač: nema`, with `nema` grey italic, not bold. Open the `Vozač` list: the first option reads `— Bez vozača —` with a capital `B`, in normal (not italic) text.
10. Click `Otkaži`, then click `Novo vozilo`, and open its `Vozač` list.
    Expected: the first option reads `— Bez vozača —`, not italic.
11. Click `Otkaži` in the panel.
    Expected: the panel closes.
12. Click `Vozači` in the side menu.
    Expected: the `Bezbrojević Test` row shows `nije uneto` under `Broj telefona` and `Bez vozila` under `Vozilo`, both grey italic.
13. Click `Korisnici` in the side menu.
    Expected: in the `Kontakt` column, `bojana@gmail.com` shows only the email (one line), your account shows only the phone (one line, smaller and grey, not italic), and `maja@gmail.com` shows one grey italic `nije uneto`.

Part B: narrow screen (Edge or Chrome device toolbar)

14. Press F12, then Ctrl+Shift+M. Choose `iPhone 12 Pro` in the device list and press F5. Click `☰`, then `Vozila`.
    Expected: cards instead of the table. The `KG 100-AA` card shows `Status: Nepoznat status`, `Vozač: Bez vozača`, `Normativ potrošnje: nije uneto`, `Registracija ističe: nije uneto`, `Tehnički pregled: nije uneto`, each value grey italic.
15. Click `☰`, then `Vozači`.
    Expected: the `Bezbrojević Test` card has no phone line and shows `Vozilo: Bez vozila` in grey italic.
16. Click `☰`, then `Korisnici`.
    Expected: the `maja@gmail.com` card has no contact block and no `nije uneto`; the `bojana@gmail.com` card shows only the email; your card shows only the phone.
17. Press Ctrl+Shift+M to leave the device toolbar and close DevTools.
    Expected: the table layout returns.

Clean-up

18. Sign out with `Odjavi se` in the side menu and close the browser.
    Expected: the sign-in page.
19. Stop the application with Ctrl+C in its terminal.
    Expected: the terminal returns to the prompt. The restore must not run while the application is running, because it holds the database file.
20. Restore the database in PowerShell:
    `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Temp\tm-backup-s11\* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
    Expected: the database folder holds exactly the files from the backup; no `-wal` or `-shm` file that was not in the backup remains, and the `LEGACY` status, the test driver, and the contact changes are gone.

Report the results of steps 6, 7, 9, 12, 13, 14, and 16.

### Scope check

The change stays inside the slice. Not changed: other wording, empty values elsewhere, the phone line on the driver card and the contact block on the user card (still left out when empty), filters, search, and sort. The only side effect outside the listed texts: a user card with only one contact value no longer contains an empty, invisible line for the missing one.

### Remaining issues

- Real browser rendering waits for the manual script.

### Git state

- Working branch: `claude/ui-restyle-muted-text-for-empty-values`, created from `master` at `080afe2a6dc1e650fdebd221317938238aab204f`; HEAD is the same commit.
- The working tree holds only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice. Blocker: the manual script (real rendering at wide and narrow widths) waits for the user's results. Everything else is implemented and verified.

## Manual check results of pass 1 - 2026-12-17

Reported by the user: steps 7, 9, 12, 13, 14, and 16 PASS; the database was restored from the backup. Step 6 FAIL: on a laptop about 1536 px wide, `nije uneto` in the `Rokovi` cell wraps onto two lines (`Reg. nije` / `uneto`), so each deadline takes three lines. The user asked that each deadline stay on one line, that `Nepoznat status` stay on one line like the status pill it replaces, and that the vehicle table fit a 1280 px viewport with the side menu open. If 1280 px needed other layout changes, the user wanted to decide first. Measurement showed that it does, and the user chose to fix only the wrapping in this slice and record the 1280 px overflow as a remaining issue (option A, 2026-12-17).

## Pass 2 - 2026-12-17 - correction

### Implemented

Correction of the defect from step 6 of the pass 1 manual script. In the vehicle table, `nije uneto` inside a deadline and `Nepoznat status` in the `Status` cell no longer wrap, so each deadline stays on one line (`Reg. nije uneto`, `Teh. nije uneto`). Other empty texts (for example `Bez vozača`) and every card value may still wrap, as before.

### Decisions

- Fitting a 1280 px viewport with the side menu open needs layout changes beyond this slice (see "Remaining issues"). Options offered: A, fix only the wrapping now and treat 1280 px as a separate design decision and a later slice; B, decide the 1280 px layout now inside this slice. Recommendation A. User's choice: A, with the overflow and the measurements recorded here. Not recorded in `docs/DESIGN.md`, because nothing about the layout was decided; the existing 1536 px target there stays unchanged.

### Changed files

Changed in this pass, in addition to the pass 1 files:

- `TransportManager-fe/src/styles/_lists.scss`: `.deadlines .empty-value` and `.vehicle-status .empty-value` get `white-space: nowrap`.
- `TransportManager-fe/src/pages/VehiclesPage.tsx`: the table's status cell gets the class `vehicle-status` (the card is unchanged).
- `TransportManager-fe/src/styles/listStyles.test.tsx` and `TransportManager-fe/src/pages/VehiclesPage.test.tsx`: tests below.
- `docs/features/ui-restyle/slices/11-muted-text-for-empty-values.implementation.md`: this entry.

### Tests added or changed

- `TransportManager-fe/src/styles/listStyles.test.tsx`, new test "keeps an empty value on one line in a deadline and in the status cell, and lets it wrap in a card": the cascaded `white-space` is `nowrap` for an empty value in `.deadlines` and in `.vehicle-status`, and not `nowrap` in a card's `dd`.
- `TransportManager-fe/src/pages/VehiclesPage.test.tsx`, the styling test: the status cell of the unknown-status vehicle has the class `vehicle-status`.
- Both failed before the fix (`expected '' to be 'nowrap'`; missing class) and pass after it.

### Verification performed

All on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter).

- The two new assertions before the fix: FAIL, as intended.
- Focused run (`listStyles.test.tsx`, `VehiclesPage.test.tsx`) after the fix: PASS, 43 tests. A first attempt ran from a lower-case `c:\` path and failed in the shared setup file with "failed to find the runner", the known environment problem (AGENTS.md, "Commands"); the rerun from `C:\` passed.
- `npm run build`: PASS (rewrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`).
- `npm run lint`: PASS.
- `npm test` (full run, 129 s): PASS, 47 files, 891 tests.
- Real-engine measurement: headless Edge loaded a static copy of the vehicle list (DOM rendered by the app in a temporary probe test, deleted afterwards) with the final compiled CSS, served from the session scratchpad. Two data sets: the user's three real vehicles (no dates or norms, one unknown status, two drivers) and a heavier set (a vehicle with both deadline badges, `Mercedes-Benz Actros 1845`, `Stojanović Aleksandar`, `9.999.999 km`). Administrator view, side menu open. Results with the fix, 1536 px viewport, real data: every empty text on one line, rows 71–74 px high (97 px before the fix), table 1181 px in 1181 px of space (fits). The 1280 px results are under "Remaining issues".
- Not repeated: the pass 1 manual steps 7, 9, 12–14, and 16 (dialogs, drivers, users, narrow cards), because this pass changes only two table rules that do not apply there.

### Acceptance criteria status

1. No `—` for an empty value; the given text in muted italic: PASS (pass 1 tests). The wrapping defect in `Rokovi` is fixed (new tests, Edge measurement); the real look is NOT VERIFIED until the manual script below.
2. `Bez vozača` / `Bez vozila` in table and card: PASS (pass 1 tests; manual steps 12, 14 PASS).
3. `nije uneto` for a missing norm: PASS (pass 1 tests).
4. `Reg. nije uneto` / `Teh. nije uneto` and the card date lines: PASS (tests); one line per deadline: NOT VERIFIED in a real browser until manual steps 6 and 7 below.
5. `Nepoznat status` and `Trenutni status: nepoznat`: PASS (tests; manual step 7 of pass 1 PASS); one line in the table: NOT VERIFIED until manual step 6 below.
6. `Trenutni vozač: nema`: PASS (tests; manual step 9 of pass 1 PASS).
7. Driver phone `nije uneto`, no card line: PASS (tests; manual steps 12, 15 of pass 1).
8. User contact cases: PASS (tests; manual steps 13, 16 of pass 1 PASS).
9. `— Bez vozača —`, not italic: PASS (tests; manual step 9 of pass 1 PASS).
10. Accessible text: PASS (pass 1 tests).
11. Existing tests pass, adjusted only for the new texts: PASS (full run).

Addressed finding: "each deadline must stay on one line, and `Nepoznat status` too" (user, manual step 6): fixed; real-browser confirmation pending in the script below. The 1280 px fit: not fixed by the user's decision; recorded under "Remaining issues".

#### Manual test script

Needs Edge or Chrome, Python, and your administrator account, on the 1536 px laptop. Same data helper as pass 1: `C:\Users\Dejan\AppData\Local\Temp\claude\s\720011990618\scratchpad\add_empty_values.py` (if that folder was cleared, ask for the script again). It gives `KG 100-AA` the unknown status `LEGACY` (that vehicle has no driver, norm, or dates), adds driver `Bezbrojević Test`, and changes three users' contacts; step 12 restores the backup.

Preparation

1. Stop any running instance of the application (Ctrl+C in its terminal).
   Expected: no `dotnet` process of the application is running.
2. In PowerShell, back up the database:
   `New-Item -ItemType Directory -Force C:\Temp\tm-backup-s11b; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-s11b\`
   Expected: `C:\Temp\tm-backup-s11b` holds `transport-manager.db` and, if they existed, its `-wal` and `-shm` files.
3. Run `$env:PYTHONIOENCODING="utf-8"; python C:\Users\Dejan\AppData\Local\Temp\claude\s\720011990618\scratchpad\add_empty_values.py C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db`
   Expected: the first printed line ends with `('KG 100-AA', 'LEGACY')`.
4. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend in `wwwroot` was built after the last code change.
   Expected: the console reports that it listens on `https://localhost:7155`.

Part A: 1536 px (the laptop)

5. Open `https://localhost:7155/login` in a maximized window at 100 % zoom, press Ctrl+F5, and sign in as the administrator.
   Expected: the home page with the side menu open.
6. Click `Vozila` in the side menu.
   Expected: the `KG 100-AA` row shows `Nepoznat status` on one line in `Status`, and in `Rokovi` exactly two lines: `Reg. nije uneto` above `Teh. nije uneto`. All three rows are the same height, and there is no horizontal scrollbar under the table.
7. Press Ctrl+F5.
   Expected: the same as step 6 after the reload.

Part B: 1280 px viewport, side menu open

8. Press F12, then Ctrl+Shift+M. In the device toolbar choose `Responsive` (Edge: `Dimensions: Responsive`), type `1280` in the width box and `800` in the height box, set the zoom box next to them to `100%`, and press F5.
   Expected: the side menu is still shown at the left (the narrow layout starts only at 860 px or less), and the `Vozila` table is shown.
9. Look at the `KG 100-AA` row.
   Expected: `Nepoznat status` on one line; `Rokovi` exactly two lines, `Reg. nije uneto` and `Teh. nije uneto`, each on one line. `Bez vozača` in `Vozač` may break onto two lines; that column is allowed to wrap.
10. Scroll down to the end of the table panel.
    Expected: the table panel has its own horizontal scrollbar, because the table is wider than the space (about 1114 px in about 925 px). The whole page has no horizontal scrollbar, and the side menu and the title stay in place. Drag the panel's scrollbar to the right: the `Stanje` and `Radnje` columns come into view. This is the known overflow recorded under "Remaining issues", not a defect of this pass.

Clean-up

11. Press Ctrl+Shift+M to leave the device toolbar, close DevTools, sign out with `Odjavi se`, close the browser, and stop the application with Ctrl+C in its terminal.
    Expected: the terminal returns to the prompt. The restore must not run while the application is running, because it holds the database file.
12. Restore the database in PowerShell:
    `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Temp\tm-backup-s11b\* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
    Expected: the database folder holds exactly the files from the backup; no `-wal` or `-shm` file that was not in the backup remains.

Report the results of steps 6, 9, and 10.

### Scope check

Only the two no-wrap rules and the status cell class, as approved. No column width, padding, heading, or other wrapping changed.

### Remaining issues

- The vehicle table does not fit a 1280 px viewport with the side menu open (user's requirement for a 14" laptop, raised on 2026-12-17). This is not caused by this slice: it overflowed before. It needs a separate design decision and a later slice. Measured in headless Edge with the compiled CSS, administrator view (with the `Radnje` column), side menu open (240 px). At a 1280 px viewport the table has 925 px of space:

  | Data and styles | Table width | Over by |
  |---|---|---|
  | User's 3 vehicles, before this slice (`—`) | 1065 px | 140 px |
  | User's 3 vehicles, pass 1 with this fix | 1114 px | 189 px |
  | Heavier data (both badges, long names), with this fix | 1262 px | 337 px |
  | User's data with three small changes together: `Registarska oznaka` heading may wrap, 8 px cell padding instead of 12 px, `Izmeni` as an icon only | 940 px | 15 px |
  | Heavier data with the same three changes | 1089 px | 164 px |
  | Side menu hidden (1165 px of space): user's data / heavier data | 1165 / 1262 px | fits / 97 px |

  Widest parts at 1280 px with the heavier data: `Rokovi` with badges 232 px, `Radnje` (`Izmeni` and `Još`) 193 px, `Registarska oznaka` (one-line heading) 161 px. Fitting it would need larger changes, for example moving `Izmeni` into the `Još` menu, merging `Stanje` into `Status`, or showing the deadline badges as small coloured marks with a tooltip; the other lists may need the same treatment for consistency.
- Also measured: with the heavier data, the table is too wide even at 1536 px (1262 px in 1181 px of space, mainly `Rokovi` with two badges). With the user's current data it fits at 1536 px. The 1536 px target in `docs/DESIGN.md` ("Vehicle table headings and values") was checked with lighter data; this belongs to the same later decision.
- Real browser confirmation of this pass waits for the manual script above.

### Git state

- Working branch: `claude/ui-restyle-muted-text-for-empty-values`, based on `master` at `080afe2a6dc1e650fdebd221317938238aab204f`; HEAD is the same commit.
- The working tree holds only the slice changes listed in pass 1 and this pass; the temporary probe test and measurement server were removed and stopped.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice. Blocker: the manual script of this pass (steps 6, 9, and 10) waits for the user's results. After that, the slice needs a new review, because this correction pass changed code.

## Manual check results of pass 2 - 2026-12-17

Reported by the user for the manual test script of pass 2: steps 6, 9, and 10 PASS; the database was restored from the backup. No code changed after pass 2, so its automated results still apply to the final code.

- Step 6 (1536 px): each deadline and `Nepoznat status` on one line, no horizontal scrollbar: PASS.
- Step 9 (1280 px viewport, side menu open): no break in `Status` or `Rokovi`: PASS.
- Step 10 (1280 px): the table scrolls horizontally inside its panel, not the whole page: PASS. The overflow itself stays a remaining issue of pass 2, by the user's decision.

Acceptance criteria status after the manual check: criteria 1–11 PASS. The parts of criteria 1, 4, and 5 that were NOT VERIFIED after pass 2 are now PASS.

### Handoff

Ready for review-slice. The 1280 px overflow, recorded under "Remaining issues" of pass 2, is a known limitation outside this slice, not a blocker.
