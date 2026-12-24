# Slice 15 — Driver status action as a button: implementation record

## Pass 1 - 2026-12-24 - initial

### Implemented

Slice 15, "Driver status action as a button". On the driver list, an administrator sees `Deaktiviraj` (active driver) or `Ponovo aktiviraj` (inactive driver) as a button right after `Izmeni`, in the table row and on the card. The driver list no longer has a `Još` button. The dialogs, texts, requests, and pop-ups are unchanged.

### Decisions

No material decision was open. The slice and its `docs/DESIGN.md` changes, including the neutral look of the button, were approved by the user on 2026-12-24.

Behavior choice shown in the approved preview: the status button takes focus itself when it is pressed. Safari does not focus a pressed button, so without this the dialog would have nothing to return focus to. `Izmeni` has the same gap; it is outside this slice and was not changed.

### Changed files

- `TransportManager-fe/src/pages/DriversPage.tsx`: the shared row and card actions show one `secondary` button in place of the `Još` menu. The same button element serves both states, so it keeps focus when its label changes.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`, `TransportManager-fe/src/components/DeactivateDriverDialog.test.tsx`, `TransportManager-fe/src/components/ReactivateDriverDialog.test.tsx`, `TransportManager-fe/src/components/EditDriverDialog.test.tsx`: tests that used or expected `Još` now use the button.

Implementation record: `docs/features/ui-restyle/slices/15-driver-status-action-as-button.implementation.md` (this file). `docs/DESIGN.md` needed no change.

### Tests added or changed

- `DriversPage.test.tsx`: the buttons for each role and driver state on the row and the card, no `Još`, the icons, the same style class as `Izmeni`, and that `Deaktiviraj` (row and card) and `Ponovo aktiviraj` (card) open their dialogs.
- `DeactivateDriverDialog.test.tsx`: opening from the row and the card; focus on `Ponovo aktiviraj` after success on both; focus back on `Deaktiviraj` after `Otkaži` and Escape on both; focus return when the press itself did not focus the button, as in Safari.
- `ReactivateDriverDialog.test.tsx`: the same opening, success, `Otkaži`, and Escape checks for `Ponovo aktiviraj`, with a second inactive driver in the list so that focus on the wrong row would show.
- `EditDriverDialog.test.tsx`: only an administrator has the status button next to `Izmeni`.

### Verification performed

All on the final code, in the working tree.

- `npx vitest run` on the four changed test files: **PASS**, 102 tests.
- `npm run lint`: **PASS**.
- `npm run build` (API check, type check, Vite build): **PASS**. It overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- Full frontend run, `npx vitest run` (the command behind `npm test`): **PASS**, 56 files, 1070 tests, 2 min 40 s. The user-list and vehicle-list tests are unchanged.
- Mutations, each restored afterwards (restored file compared equal), before the lint, build, and full run:
  - status action given to every role that can edit: 5 tests failed, as intended;
  - a new button element for each state, so focus is lost: 4 tests failed, as intended;
  - the button does not take focus itself: 1 test failed, as intended.
- Repeated runs: **NOT APPLICABLE**, nothing depends on timing.
- Backend build and tests: **NOT RUN**, no backend file changed.
- Real-browser checks: **NOT RUN**, see the manual script.

### Acceptance criteria status

1. Administrator's buttons on row and card, no `Još`: **PASS** (`DriversPage.test.tsx`).
2. Operator sees only `Izmeni`, Viewer sees no actions: **PASS** (`DriversPage.test.tsx`).
3. Each button opens its dialog from row and card: **PASS** (`DriversPage.test.tsx` and both dialog test files).
4. Focus on the same button after success, both directions: **PASS** (both dialog test files, row and card). The visible focus ring in a real browser: **NOT VERIFIED**, manual steps 21–26.
5. Focus on the opening button after `Otkaži` or Escape: **PASS** (both dialog test files, row and card).
6. No sideways scrolling at 1280 px and wider, buttons on one line: **NOT VERIFIED**, manual steps 9–14.
7. `Izmeni` and `Ponovo aktiviraj` on one line on a 360 px card: **NOT VERIFIED**, manual steps 15–16.
8. Card status button at least 44 px tall on touch screens: the existing style rule covers every card action button and its style test passes; on the real card **NOT VERIFIED**, manual steps 17–18.
9. User and vehicle lists unchanged and keep `Još`: **PASS** (no change to them; their tests pass unchanged).

#### Manual test script

You need Edge or Chrome and your administrator account. The script changes data, so it starts with a database backup and ends by restoring it. Do not reload the page or type a URL unless a step says so.

**Table check** used below: in the `Console` tab of the developer tools, run `(t => t.scrollWidth - t.clientWidth)(document.querySelector('.table-scroll'))`. The result `0` means the table does not scroll sideways.

**Preparation**

1. Stop any running instance of the application (Ctrl+C in its terminal).
   Expected: the prompt is back.
2. In PowerShell, back up the database:
   `New-Item -ItemType Directory C:\Temp\tm-backup-ui15; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-ui15\`
   Expected: `C:\Temp\tm-backup-ui15` holds `transport-manager.db`, and its `-wal` and `-shm` files if they existed. If PowerShell says the folder already exists, use another folder name here and in step 28.
3. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`.
4. Open `https://localhost:7155`, sign in as the administrator, and open `Vozači` from the menu.
   Expected: the page `Vozači`. Every active driver has `Izmeni` and `Deaktiviraj`, both white with a grey border, and there is no `Još`.
5. Click `Novi vozač`. Type `Aleksandar` in `Ime`, `Stojanović-Radovanović` in `Prezime`, `064 123 4567 / 065 765 4321` in `Broj telefona`, and `Proba.` in `Napomena`. Click `Sačuvaj`.
   Expected: the panel closes and a pop-up confirms the new driver.
6. Click `Novi vozač` again. Type `Test` in `Ime` and `Probni` in `Prezime`. Click `Sačuvaj`.
   Expected: the panel closes and a pop-up confirms the new driver.
7. Open `Vozila` from the menu and click `Novo vozilo`. Type `BG 12345-KLMNO` in `Registarska oznaka`, `Proba` in `Marka`, `Proba` in `Model`, and `1` in `Početna kilometraža (km)`. Choose `Stojanović-Radovanović Aleksandar` in `Vozač`. Click `Sačuvaj`.
   Expected: the panel closes and a pop-up confirms the new vehicle.
8. Open `Vozači` from the menu, and in the `Status` switch click `Svi`. On the row `Probni Test`, click `Deaktiviraj`. In the dialog `Deaktivacija vozača`, type `Proba` in `Razlog deaktivacije` and click `Deaktiviraj`.
   Expected: the dialog closes. The row `Probni Test` is muted and shows `Neaktivan`, a blocked `Izmeni`, and `Ponovo aktiviraj`.

**Table widths**

9. Press F12, turn on the device toolbar (Ctrl+Shift+M), choose `Dimensions: Responsive`, and set the size to 1280 × 800.
   Expected: the driver table with the side menu hidden, showing both `Stojanović-Radovanović Aleksandar` with `BG 12345-KLMNO` and `Probni Test`.
10. Run the table check.
    Expected: `0`.
11. Look at the `Radnje` column.
    Expected: in every row the two buttons are on one line.
12. Set the width to 1521 and run the table check.
    Expected: the side menu is shown, the result is `0`, and the buttons are on one line.
13. Set the width to 1536 and run the table check.
    Expected: the result is `0`, and the buttons are on one line.
14. Turn off the device toolbar (Ctrl+Shift+M), maximise the window, and run the table check.
    Expected: the result is `0`, and the buttons are on one line.

**Card on a phone**

15. Turn on the device toolbar again and set the size to 360 × 800.
    Expected: cards instead of the table.
16. Look at the card `Probni Test`.
    Expected: `Izmeni` and `Ponovo aktiviraj` are on one line.
17. In the console, run `matchMedia('(any-pointer: coarse)').matches`.
    Expected: `true`. If it is `false`, open the toolbar's `⋮` menu, choose `Add device type`, and set the device type to `Mobile`.
18. In the console, run `Math.min(...[...document.querySelectorAll('.record-card__actions button')].map(b => b.getBoundingClientRect().height))`.
    Expected: `44` or more.

**Keyboard only**

19. Turn off the device toolbar, close the developer tools, and maximise the window.
    Expected: the driver table, with `Probni Test` still inactive.
20. Click once in the search field, then use only the keyboard. Press Tab until `Ponovo aktiviraj` on the row `Probni Test` has the focus ring.
    Expected: the focus ring is on that button.
21. Press Enter.
    Expected: the dialog `Ponovna aktivacija vozača`, with focus on `Otkaži`.
22. Press Escape.
    Expected: the dialog closes and the focus ring is on `Ponovo aktiviraj` on the row `Probni Test`.
23. Press Enter, then Tab, then Enter on `Aktiviraj`.
    Expected: the dialog closes, and the focus ring is on the same button, which now reads `Deaktiviraj`.
24. Press Enter.
    Expected: the dialog `Deaktivacija vozača`, with focus in `Razlog deaktivacije`.
25. Press Escape.
    Expected: the dialog closes and the focus ring is on `Deaktiviraj` on the row `Probni Test`.
26. Press Enter, type `Proba`, and press Enter.
    Expected: the dialog closes, and the focus ring is on the same button, which now reads `Ponovo aktiviraj`.

**Restore**

27. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back. If the application still runs, the database files are locked and the next step fails.
28. In PowerShell, restore the backup:
    `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db, C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db-wal, C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db-shm -ErrorAction SilentlyContinue; Copy-Item C:\Temp\tm-backup-ui15\transport-manager.db* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
    Expected: the database is as before step 5; the two test drivers and the test vehicle are gone.

### Scope check

The change stayed inside the slice. The user and vehicle lists, the `Još` menu, the dialogs, permissions, styles, and the API are untouched.

### Remaining issues

- The manual script has not been run, so the real-browser parts of criteria 4 and 6–8 are **NOT VERIFIED**.
- The full frontend run took 2 min 40 s instead of about 1 minute, but passed.

### Git state

- Working branch: `claude/ui-restyle-driver-status-button`.
- Base: `master` at `e64d116c2b06eb4533836cdc2b7a6f96f95bd0ac`. HEAD is the same commit.
- The working tree contains only the slice changes listed above, plus the ignored, rebuilt `wwwroot/`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The manual script is still to be run by the user.
