# Slice 13 — Show the driver's note from the driver list: implementation record

## Pass 1 - 2026-12-18 - initial

### Implemented

ui-restyle Slice 13, "Show the driver's note from the driver list". Every role (Viewer, Operator, Administrator) can now read a driver's `Napomena` from the driver list.

- **Icon:** a driver with a note gets a small note icon button (Lucide `StickyNote`).
  - In the table, it sits after the name in the `Prezime i ime` cell.
  - On a card, it sits right after the heading, outside the heading element.
  - A driver whose note is absent or empty gets no icon. No column is added.
- **Screen reader:** the button's name is `Napomena: {Prezime Ime}`, and its description is the note text.
- **Bubble:** it uses the same logic as the `Neaktivno` deactivation bubble (`useReasonBubble`, unchanged).
  - It opens on mouse hover, keyboard focus, and a tap.
  - A second tap, a press elsewhere, Escape, focus leaving, a scroll that moves the icon, and a window resize close it.
  - Only one bubble or menu is open at a time.
  - It is placed against the window, so the table's scroll area cannot clip it. It prefers the right of the icon, then the left, then below, then above.
- **Long notes:**
  - The note keeps its line breaks (`white-space: pre-line`), and very long words break.
  - Size limits: at most 22rem wide (and never wider than the window less 16 px), and at most 15rem tall (and never taller than half the window less 3rem). The height cap means one side always has room.
  - The text scrolls in an inner box, so the arrow is not clipped.
  - A scroll that reaches the end does not pass on to the page (`overscroll-behavior: contain`).
  - The inner box has `tabIndex={-1}`, so Chrome does not make it a Tab stop.
- **Keyboard scrolling:** this works only while the bubble is open and its text is taller than the box, and focus stays on the icon.
  - Down and Up move one line. Page Down and Page Up move the visible height less one line. Home and End go to the start and the end.
  - The key's default action is prevented only in that case.
  - Keys pressed with Ctrl, Alt, or Meta are never taken.
- **Touch screens:** the icon stays 24 px, and an invisible area around it makes the tap area 44 px.

### Decisions

- **Card placement** (decided by the user on 2026-12-18, with the preview approval):
  - Options offered: the icon inside the card heading, or right after it through a small optional slot in `CardList`. I recommended inside, as the design text said.
  - The user chose right after the heading, not inside it. Inside the heading, the button's name and the open bubble's note would become part of the heading's text.
  - Recorded in `docs/DESIGN.md`, "Application look and navigation", "Driver note in the list", and in the slice's "What to build" and "Acceptance criteria".
- **Inner scroll box not a Tab stop** (required by the user with the approval): `tabIndex={-1}` on the inner scrolling box, plus a manual step that checks it (step 15).
- **Behaviour choices accepted with the preview:**
  - a 44 px tap area on touch screens;
  - the bubble prefers the right side;
  - the scroll distances (one line; the box height less one line; start and end), with an instant jump and no keys taken while Ctrl, Alt, or Meta is held;
  - `pre-line` (repeated spaces collapse to one).

### Changed files

- `TransportManager-fe/src/components/DriverNote.tsx` (new): the note icon button, its bubble with the inner scrolling box, and the keyboard scrolling.
- `TransportManager-fe/src/pages/DriversPage.tsx`: `DriverNote` after the name in the table row, and in the card's new `headingAfter` slot.
- `TransportManager-fe/src/components/CardList.tsx`: optional `headingAfter` slot. When set, the heading and that part share one line (`record-card__heading-line`), with the part outside the `<h2>`. Cards without it are unchanged.
- `TransportManager-fe/src/styles/main.scss`: styles for the icon button, the touch tap area, and the note bubble with its size limits and inner scrolling box.
- `TransportManager-fe/src/styles/_lists.scss`: the card's heading line.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`: new note tests, and two existing tests adjusted (see below).
- `TransportManager-fe/src/components/CardList.test.tsx`: a test for the `headingAfter` slot.
- Design record: `docs/DESIGN.md`, "Driver note in the list": "in the card heading" became "right after the card heading", with the user's decision.
- Slice document: `docs/features/ui-restyle/slices/13-driver-note-in-list.md`, the same wording in "What to build" and "Acceptance criteria".
- Implementation record: `docs/features/ui-restyle/slices/13-driver-note-in-list.implementation.md` (this file).

### Tests added or changed

- `TransportManager-fe/src/pages/DriversPage.test.tsx`, new group "the driver note":
  - For each role, in the table:
    - icons only for the drivers with a note (absent or empty notes get none);
    - each icon in the name cell, after the name, and no `Napomena` column;
    - the accessible name and description;
    - keyboard focus opens the bubble, and Escape closes it with focus kept.
  - Mouse hover opens it, and leaving closes it.
  - A tap opens it, and a second tap and a tap elsewhere close it.
  - Focus leaving (Tab) closes it.
  - One bubble at a time.
  - Line breaks kept in the text, and the scrolling box has `tabindex="-1"`.
  - Overflowing open bubble (layout simulated: 20 px line, 100 px visible, 500 px total):
    - Down, Up, Page Down, Page Up, End, and Home scroll by the expected amounts, clamped at both ends;
    - the default action is prevented;
    - focus stays on the icon, and the bubble stays open.
  - Bubble closed, with text that would overflow: none of the six keys is taken.
  - Bubble open, with text that fits: none of the six keys is taken.
  - Narrow screen, for each role: the icon is right after the card heading and outside it; none for drivers without a note; the description; a tap opens and closes the bubble; the heading's name and text stay `Petrović Marko` while the bubble is open.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`, existing tests adjusted because they checked the old behaviour with a driver who has a note:
  - Table test: the cells are compared without the closed bubble's text (`visibleText`). "Note not in the page" became "the note is only in the closed bubble".
  - Card test: "no button" became "no `Izmeni` or `Još` button". "Note not in the page" became "the note is only in the closed bubble". The card heading checks are unchanged.
- `TransportManager-fe/src/components/CardList.test.tsx`: `headingAfter` is placed right after the `<h2>`, outside it, in `record-card__heading-line`.

### Verification performed

All checks ran on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter).

| Check | Result |
|---|---|
| `npx tsc -b` | PASS |
| `npx vitest run src/pages/DriversPage.test.tsx src/components/CardList.test.tsx` (before the CardList test was added) | PASS, 39 tests |
| `npm run lint` | PASS |
| `npm run build` (includes `check:api` and `tsc -b`) | PASS; only the existing chunk-size warning |
| `npm test` | PASS, 52 files, 985 tests, 5 min 25 s |

- The full run took longer than the usual idle time (about 1 minute), but it passed with no failures or timeouts.
- `npm run build` overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- Manual test script: **NOT VERIFIED**, waiting for the user (see below).

### Acceptance criteria status

1. Icon after the name in the table and right after the card heading only for a driver with a note, and no new column: **PASS**. Tests: the role tests in the table, and the narrow-screen tests.
2. Accessible name `Napomena: {Prezime Ime}` and description = note: **PASS**. Same tests.
3. Hover, keyboard focus, and a tap open the bubble; a second tap, a press elsewhere, Escape, and focus leaving close it; one at a time: **PASS**. Tests: the hover, tap, focus-leaving, and one-at-a-time tests. Real-browser behaviour is in manual steps 8–17 and 21–24.
4. Line breaks kept, limited size, scrolls inside, not clipped, stays on screen: **PASS** for the kept line breaks (test). **NOT VERIFIED** for size, scrolling, clipping, and staying on screen, which need real layout (manual steps 8–10 and 20–25).
5. Keys scroll an overflowing open bubble, and focus stays: **PASS** in jsdom with a simulated layout. **NOT VERIFIED** in a real browser (manual steps 12–14).
6. Keys not taken when the bubble is closed or the text fits: **PASS** (tests). Manual steps 16–18.
7. Viewer, Operator, and Administrator see the icon and the note: **PASS** (role tests in the table and on cards).
8. Existing driver list tests pass: **PASS**. The two tests that checked the absent note were adjusted as listed above, and all others are unchanged.

#### Manual test script

You need Edge or Chrome and your administrator account. Steps 5 and 6 create two drivers, so the script starts with a database backup and ends by restoring it. Use the device toolbar of the developer tools (F12, then Ctrl+Shift+M, then `Dimensions: Responsive`) to set exact window sizes. While it is on, the browser emulates a touch screen, so a mouse click acts as a tap.

**Preparation**

1. Stop any running instance of the application (Ctrl+C in its terminal).
   Expected: no `dotnet` process of the application is running, so the backup is consistent.
2. In PowerShell, back up the database:
   `New-Item -ItemType Directory -Force C:\Temp\tm-backup-s13; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-s13\`
   Expected: `C:\Temp\tm-backup-s13` holds `transport-manager.db` and, if they existed, its `-wal` and `-shm` files.
3. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. The frontend in `wwwroot` was built after the last code change.
   Expected: the console reports that it listens on `https://localhost:7155`.
4. In PowerShell, put a 16-line note of 911 characters on the clipboard:
   ``Set-Clipboard -Value ((1..16 | ForEach-Object { 'Red {0:00}: vozač preuzima kombi u 6.00 i vraća ga do 14.00.' -f $_ }) -join "`n")``
   Then, in a normal browser window (no device toolbar), sign in at `https://localhost:7155` as the administrator, and choose `Vozači` in the side menu.
   Expected: the `Vozači` page with the driver table.
5. Click `Novi vozač`. In the panel, type `Dugačka` in `Ime` and `AaTest` in `Prezime`, click into `Napomena`, press Ctrl+V, and click `Sačuvaj`.
   Expected: the panel closes. Near the top (sorted by last name) is the row `AaTest Dugačka` with a small note icon after the name.
6. Click `Novi vozač` again. Type `Kratka` in `Ime`, `AaTest` in `Prezime`, and `Samo kombi.` in `Napomena`, then click `Sačuvaj`.
   Expected: the row `AaTest Kratka` with a note icon. Drivers without a note have no icon, and the columns are still `Prezime i ime`, `Broj telefona`, `Vozilo`, `Status`, `Radnje`.

**Part A: wide screen, mouse and keyboard**

7. Keep the device toolbar off, so the mouse acts as a mouse, and make the browser window at least 1000 px wide and 700 px tall (maximised on a normal monitor).
   Expected: the driver table, not cards.
8. Move the mouse over the note icon of `AaTest Dugačka`.
   Expected:
   - a dark bubble opens next to the icon, preferably on its right;
   - each `Red 01:` … line starts on its own line;
   - the bubble is about 350 px wide and at most about 240 px tall, with a scrollbar;
   - it lies fully inside the window and over the table, not cut off at the table's edge.
9. Move the mouse onto the bubble and turn the mouse wheel down until `Red 16` shows, then keep turning.
   Expected: the text scrolls to `Red 16` and stops. The page does not scroll, and the bubble stays open.
10. Drag the bubble's scrollbar thumb back to the top with the mouse.
    Expected: the text scrolls back to `Red 01`, and the bubble stays open.
11. Move the mouse away from the icon and the bubble.
    Expected: the bubble closes shortly after.
12. Click on the `Vozači` page title, then press Tab until the note icon of `AaTest Dugačka` has a focus ring.
    Expected: the bubble opens with `Red 01` at the top.
13. Press Down three times.
    Expected: the text moves up by three lines (`Red 04` at the top). The focus ring stays on the icon, and the page does not move.
14. Press Page Down, then End, then Home.
    Expected: Page Down moves almost one box height (one line of overlap). End shows `Red 16` at the bottom. Home shows `Red 01` at the top. The focus ring stays on the icon.
15. Press Tab once.
    Expected: the bubble closes, and the focus ring moves to `Izmeni` in the `AaTest Dugačka` row (focus does not disappear into the bubble).
16. Press Shift+Tab once, so the note icon of `AaTest Dugačka` has focus and its bubble is open, then press Escape.
    Expected: the bubble closes, and the focus ring stays on the icon.

**Part B: short wide window, keys not taken**

17. Turn the device toolbar on with Ctrl+Shift+M, keep `Responsive`, and type `1280` × `300`. Click on the `Vozači` page title, and press Tab until the note icon of `AaTest Kratka` has a focus ring.
    Expected: the bubble opens with `Samo kombi.`, which fits without a scrollbar. The page is taller than the 300 px window, so the window has a scrollbar.
18. Press Down twice.
    Expected: the page scrolls down. The bubble closes because its icon moved (the existing rule).

**Part C: phone (390 × 844), touch**

19. In the device toolbar, type `390` × `844`.
    Expected: driver cards instead of the table. On the `AaTest Dugačka` and `AaTest Kratka` cards, the note icon is right after the name on the heading line.
20. Tap (click) the note icon of `AaTest Dugačka`.
    Expected:
    - the bubble opens below or above the icon;
    - it fits fully inside the 390 px wide screen, at most about 374 px wide and 240 px tall;
    - it keeps the line breaks and has a scrollbar.
21. Drag upward inside the bubble.
    Expected: the text scrolls, the page does not, and the bubble stays open.
22. Tap the same note icon again.
    Expected: the bubble closes.
23. Tap the note icon again, then tap an empty spot of the card below it.
    Expected: the bubble opens, then closes on the second tap.
24. Tap the note icon of `AaTest Dugačka`, then the note icon of `AaTest Kratka`.
    Expected: only the `Samo kombi.` bubble is open.
25. In the device toolbar, type `844` × `390` (a phone turned sideways, still the card layout), and tap the note icon of `AaTest Dugačka`.
    Expected: the bubble fits fully inside the window, at most about 147 px tall (half of 390 less 48), and scrolls inside.

**Restore**

26. Close the device toolbar, stop the application with Ctrl+C in its terminal, and wait for the prompt.
    Expected: no `dotnet` process of the application is running. If it still runs, the database files stay locked and the restore fails.
27. In PowerShell, restore the backup:
    `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Temp\tm-backup-s13\* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
    Expected: the database folder holds exactly the files from the backup, and the two `AaTest` drivers are gone.

### Scope check

- The change stayed inside the slice. Not done: editing the note, a note column, notes on the vehicle list, any API change, and the drivers' `Neaktivan` tooltip (vehicles-and-drivers Slice 13).
- Approved deviation: the shared `CardList` got an optional `headingAfter` slot (user decision above). Cards that don't use it render exactly as before.

### Remaining issues

- The manual script has not been run yet: criteria 4 and 5 are partly **NOT VERIFIED**.
- The full frontend test run took 5 min 25 s instead of about 1 minute, but passed. No other process of this repository was started by me during the run.

### Git state

- Working branch: `claude/ui-restyle-driver-note-in-list`.
- Base: `master` at `dc21c9f6cf686af536fc0b072fffc91f0fc345bc`. HEAD is the same commit, with no new commits.
- The working tree contains only the slice changes listed above, plus the ignored, rebuilt `wwwroot/`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The manual script above is still to be run by the user for the real-layout parts of criteria 4 and 5.

## Pass 2 - 2026-12-22 - correction

### Implemented

A correction pass after the user's manual test of Pass 1. The user's report is the contract:

- **Manual results of Pass 1:** all 27 steps passed. The expected results of steps 13 and 24 were wrong, and the code is correct (see "Corrected manual steps of Pass 1").
- **Defect:**
  - Scroll a long note partway down, close the bubble, and open it again: it reopens at the old scroll position, which Chrome restores.
  - Decided by the user: a note always opens at its start, however it is opened.
  - Fixed: when the bubble opens, `DriverNote` sets the inner text box's scroll position to the start before the browser paints, so the old position never shows.

### Decisions

- **A note always opens at its start, however it is opened** (hover, keyboard focus, or a tap). Decided by the user on 2026-12-22, from the manual test of Pass 1. Recorded in `docs/DESIGN.md`, "Application look and navigation", "Driver note in the list".

### Changed files

Changed in this pass:

- `TransportManager-fe/src/components/DriverNote.tsx`: a layout effect resets the note's scroll position whenever the bubble opens.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`: the new test below.
- Design record: `docs/DESIGN.md`, "Driver note in the list": the new rule.
- Implementation record: `docs/features/ui-restyle/slices/13-driver-note-in-list.implementation.md` (this entry is appended; Pass 1 is unchanged).

All Pass 1 changes remain as reported there.

### Tests added or changed

- `TransportManager-fe/src/pages/DriversPage.test.tsx`, "opens a scrolled note at its start again, however it is reopened". With the layout simulated, it:
  1. opens the bubble by keyboard focus, scrolls it to the end with End, closes it with Escape, and reopens it with a tap: back at the start;
  2. scrolls it partway, closes it with a tap elsewhere, and reopens it with mouse hover: back at the start;
  3. scrolls it again, closes it by moving focus away, and reopens it by keyboard focus: back at the start.
- Before the fix, the test failed at the first reopen (`expected 400 to be +0`), which reproduced the defect.

### Verification performed

All checks ran on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe`.

| Check | Result |
|---|---|
| New test before the fix | FAIL, as expected (defect reproduced) |
| `npx vitest run src/pages/DriversPage.test.tsx src/components/CardList.test.tsx` | PASS, 41 tests |
| `npm run lint` | PASS |
| `npm run build` | PASS; only the existing chunk-size warning |
| `npm test` | PASS, 52 files, 986 tests, 3 min 14 s |

- `npm run build` overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- New manual steps below: **NOT VERIFIED**, waiting for the user.

### Corrected manual steps of Pass 1

Pass 1 is history and stays unchanged. These replace its steps 13 and 24 for any later run.

13. Press Down three times.
    Expected: the text moves up by three rendered lines. Each `Red NN` line wraps onto two lines in the bubble, so this is about one and a half `Red NN` lines. The focus ring stays on the icon, and the page does not move.
24. Tap the note icon of `AaTest Kratka`, then the note icon of `AaTest Dugačka`. (In the other order, the open `AaTest Dugačka` bubble covers the `AaTest Kratka` icon.)
    Expected: only the `AaTest Dugačka` bubble is open.

User's result of the Pass 1 script: all steps passed, with steps 13 and 24 behaving as described above.

### Manual test script for this pass

Same preparation as Pass 1. Step 3 creates a driver, so the script starts with a backup and ends with a restore.

1. Stop any running instance of the application (Ctrl+C in its terminal), then back up the database in PowerShell:
   `New-Item -ItemType Directory -Force C:\Temp\tm-backup-s13; Copy-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db* C:\Temp\tm-backup-s13\`
   Expected: `C:\Temp\tm-backup-s13` holds `transport-manager.db` and, if they existed, its `-wal` and `-shm` files.
2. In a terminal at `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`. Then, in PowerShell, put the long note on the clipboard:
   ``Set-Clipboard -Value ((1..16 | ForEach-Object { 'Red {0:00}: vozač preuzima kombi u 6.00 i vraća ga do 14.00.' -f $_ }) -join "`n")``
   Expected: the console reports that it listens on `https://localhost:7155`.
3. In a maximised Edge or Chrome window with the device toolbar off, sign in at `https://localhost:7155` as the administrator and open `Vozači`. Click `Novi vozač`, type `Dugačka` in `Ime` and `AaTest` in `Prezime`, paste the clipboard into `Napomena` with Ctrl+V, and click `Sačuvaj`.
   Expected: the row `AaTest Dugačka` with a note icon.
4. Move the mouse over that note icon, move onto the bubble, and turn the mouse wheel down until `Red 05` is at the top.
   Expected: the bubble shows `Red 05` at the top.
5. Move the mouse away from the icon and the bubble, wait until the bubble closes, and move the mouse over the icon again.
   Expected: the bubble opens with `Red 01` at the top, not `Red 05`.
6. Click on the `Vozači` page title, and press Tab until the note icon has a focus ring. Press End, then Escape. Press Tab once and Shift+Tab once.
   Expected: after End, `Red 16` is at the bottom. Escape closes the bubble. Tab moves to `Izmeni`, and Shift+Tab returns to the icon, which opens the bubble with `Red 01` at the top.
7. Press F12, then Ctrl+Shift+M, choose `Responsive`, and type `390` × `844`. Tap (click) the note icon on the `AaTest Dugačka` card, drag upward inside the bubble until `Red 05` is near the top, and tap the icon again.
   Expected: the bubble scrolls, then closes on the second tap.
8. Tap the note icon again.
   Expected: the bubble opens with `Red 01` at the top.
9. Close the device toolbar, stop the application with Ctrl+C in its terminal, and wait for the prompt. Then restore in PowerShell:
   `Remove-Item C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Temp\tm-backup-s13\* C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api\`
   Expected: the database folder holds exactly the files from the backup, and `AaTest Dugačka` is gone. If the application still runs, the files stay locked and the restore fails.

### Acceptance criteria status

1. Icon after the name in the table and right after the card heading only for a driver with a note, no new column: **PASS** (tests; Pass 1 manual steps 6 and 19).
2. Accessible name and description: **PASS** (tests).
3. Opening, closing, and one at a time: **PASS** (tests; Pass 1 manual steps 8–24, with step 24 corrected above).
4. Line breaks, limited size, scrolling inside, not clipped, inside the screen: **PASS** (test; Pass 1 manual steps 8–10 and 20–25).
5. Keys scroll an overflowing open bubble, with focus kept: **PASS** (tests; Pass 1 manual steps 12–14, with step 13 corrected above).
6. Keys not taken when the bubble is closed or the text fits: **PASS** (tests; Pass 1 manual steps 16–18).
7. All three roles: **PASS** (tests).
8. Existing driver list tests pass: **PASS** (`npm test`, 986 tests).

Status of the reported defect, "a note reopens at its old scroll position": fixed. The automated test passes, and the real-browser check (steps 4–8 above) is **NOT VERIFIED** until the user runs it.

### Scope check

Only the reported defect and the record corrections were changed. Nothing else was touched.

### Remaining issues

The manual steps of this pass have not been run yet.

### Git state

- Working branch: `claude/ui-restyle-driver-note-in-list`.
- Base: `master` at `dc21c9f6cf686af536fc0b072fffc91f0fc345bc`. HEAD is unchanged.
- Drift check: the working tree matched the Pass 1 report before this pass.
- The working tree contains only the slice changes, plus the ignored, rebuilt `wwwroot/`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The slice needs a new review after this correction pass. The manual steps of this pass are still to be run by the user.

### Manual test results of Pass 2 (reported by the user on 2026-12-22, appended)

- **First run:** step 5 failed. After hover reopened the note, it showed `Red 05`, not `Red 01`.
- **Investigation:**
  - The `wwwroot` build contained the fix.
  - Replaying steps 4–5 against the real `DriverNote` in headless Chrome, with a real mouse wheel, reopened the note at the start.
  - The server serves `index.html` without `Cache-Control`, so Chrome can reuse an older cached copy of the app.
  - No code was changed.
- **Second run, after Ctrl+Shift+R:** all steps 1–9 passed.
- **Result:** the reported defect "a note reopens at its old scroll position" is fixed and verified, and every acceptance criterion is **PASS**.
- **Outside this slice:** serving `index.html` with `Cache-Control: no-cache`. The user will plan it as separate work.
- **Handoff:** Ready for review-slice. A new review is needed after the correction pass.
