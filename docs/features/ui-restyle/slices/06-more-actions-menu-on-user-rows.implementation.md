# Slice 06 — Move the less frequent user actions into the `Još` menu: implementation record

## Pass 1 - 2026-11-27 - initial

### Implemented

Slice ui-restyle 06, "Move the less frequent user actions into the `Još` menu". Each row on `/korisnici` now shows `Izmeni podatke`, its status action (`Deaktiviraj` or `Ponovo aktiviraj`), and a `Još ▾` button. The menu holds `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj`:

- Each item opens its existing centred dialog. Choosing an item closes the menu and puts focus back on `Još` first, so closing the dialog returns focus to `Još`.
- A blocked item stays in the menu, greyed out, with its existing reason as visible small text on a second line. It has `aria-disabled="true"` (not `disabled`) and the reason as its description (`aria-describedby`). A click, tap, Enter, or Space on it does nothing and leaves the menu open.
- Keyboard: Enter or Space on `Još` opens on the first item; Down opens on the first and Up on the last item. The arrow keys move through every item, blocked ones included, and wrap; Home and End go to the first and last item. Escape closes and returns focus to `Još`. Tab closes and moves to the control after `Još`; Shift+Tab closes and moves to `Još`.
- A mouse moves focus to the item under it, so only one item is highlighted. Opened by a mouse or a tap, the first item has focus but no focus ring; the ring shows only after a key.
- The menu is placed against the window (`position: fixed`), so the table's scroll area cannot clip it. It opens below `Još`, right-aligned with it, and opens upward when there is not enough room below and more room above. It is placed before its first item gets focus, and that focus uses `preventScroll`.
- A press or tap outside closes it without stopping the press, so the control under the pointer still works (as with the reason bubble). A scroll that moves `Još` and a window resize also close it.
- Only one popup is open at a time: opening `Još` closes an open reason bubble or another `Još` menu, and opening a reason bubble closes the menu.
- The menu is a shared component (`MoreActionsMenu`) that takes a list of items, so the vehicle list can reuse it.

### Decisions

No material decisions were open. The user approved the preview on 2026-11-27 with seven changes to the behaviour choices:

1. Hover moves focus to the item (the preview proposed hover highlighting without moving focus).
2. Tab focuses the control after `Još`, Shift+Tab focuses `Još`, with the menu kept right after `Još` in the DOM, with tests for both.
3. The menu is placed before its first item is focused, and the focus uses `preventScroll`, covered in the manual script.
4. An outside press behaves as with the reason bubble from Slice 05. That bubble closes on the press and does not stop it, so the control under the pointer is also activated. The menu does the same.
5. No focus ring when opened by a mouse or tap; the ring shows only when opened by keyboard.
6. One popup at a time across `Još` menus and reason bubbles.
7. The manual script gives one exact DevTools size and makes sure the data can put the last row at the bottom of the window.

All of them, together with the proposed choices the user accepted (open on the first item, Down/Up open on first/last, wrapping, Home/End, closing on a scroll that moves `Još` and on a resize, right-aligned placement, the focus return to `Još`, and the `Još` button's screen-reader announcement), are recorded in `docs/DESIGN.md`, "Application look and navigation", "Row actions in lists", "Menu details".

Implementation detail: "one popup at a time" needs one shared record of the open popup. The record that `useReasonBubble` kept for bubbles moved unchanged into `src/utils/openPopup.ts`, and the menu uses it too.

### Changed files

- `TransportManager-fe/src/components/MoreActionsMenu.tsx` (new): the shared `Još ▾` button and menu, with the behaviour above.
- `TransportManager-fe/src/utils/menuPlacement.ts` (new): the pure placement function (below, right-aligned; upward when there is no room below and more room above; kept inside the window).
- `TransportManager-fe/src/utils/openPopup.ts` (new): the application-wide record of the one open popup (reason bubble or menu), moved out of `useReasonBubble`.
- `TransportManager-fe/src/utils/useReasonBubble.ts`: uses `openPopup.ts` instead of its own copy of the record; behaviour unchanged.
- `TransportManager-fe/src/pages/UsersPage.tsx`: the row keeps `Izmeni podatke` and the status action and adds `MoreActionsMenu` with the three actions, their icons from the mockup (`Shield`, `KeyRound`, `LockOpen`), and their existing reasons.
- `TransportManager-fe/src/styles/main.scss`: styles for `.more-actions` (the mockup's white panel, rounded corners, shadow, z-index 27 like the reason bubble), the greyed blocked item with its second-line reason, and the highlight and focus ring rules.
- `TransportManager-fe/src/test/userRows.ts`: helpers `openRowMenuItem` and `chooseRowMenuItem`, which open a row's `Još` and return or choose an item.
- Tests: `MoreActionsMenu.test.tsx` (new), `menuPlacement.test.ts` (new), `UsersPage.test.tsx`, and the dialog tests `ChangeUserRoleDialog.test.tsx`, `ResetUserPasswordDialog.test.tsx`, `UnlockUserDialog.test.tsx`, `DialogSessionInteraction.test.tsx` (all under `TransportManager-fe/src/`).
- Design record update: `docs/DESIGN.md`, the "Menu details" sub-bullets under "Row actions in lists".
- This record: `docs/features/ui-restyle/slices/06-more-actions-menu-on-user-rows.implementation.md`.
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` (overwritten by `npm run build`).

### Tests added or changed

- `MoreActionsMenu.test.tsx` (20 tests):
  - `Još` is a closed menu button (`aria-haspopup="menu"`, `aria-expanded`) with the arrow icon hidden from screen readers;
  - a click opens on the first item without the keyboard ring, and a second click closes; a tap opens on the first item;
  - Enter and Space open on the first item with the ring; Down opens on the first, Up on the last;
  - arrow keys through all items including the blocked one, wrapping both ways, Home and End;
  - Escape closes and focuses `Još`; Tab closes and focuses the control after `Još`; Shift+Tab closes and focuses `Još`;
  - hover moves focus to the item and switches off the ring; a following arrow key switches it on;
  - choosing an item runs it once, with focus already on `Još` when it runs, and the menu closed;
  - Enter and Space run an allowed item;
  - a blocked item: `aria-disabled`, not `disabled`, its reason as visible text and description; click, Enter, Space, and tap do nothing and keep the menu open;
  - a press outside closes it, and the pressed button still runs; also a tap outside, and a press that does not move focus;
  - one popup at a time: another menu, a tapped reason bubble, and a keyboard-focused reason bubble;
  - closes on a scroll that moves `Još`, not on one that leaves it in place, and on a resize;
  - opens upward near the window's bottom at the exact coordinates, and its first item is focused only after placement, with `preventScroll`;
  - closes when its row is removed.
- `menuPlacement.test.ts` (5 tests): below and right-aligned; the exact boundary between fitting below and opening upward; upward near the bottom; staying below when there is even less room above; moved sideways inside the window.
- `UsersPage.test.tsx`:
  - the columns test now checks that the actions cell shows `Izmeni podatke`, the status action, and `Još`, and lists each row's menu items with the own-row, not-locked, and locked texts;
  - the role, reset, and unlock tests check the menu items (allowed, or blocked with their visible reason) and open the dialogs through the menu;
  - the two reason-bubble tests that used the role button as their blocked example ("can be reached with Tab when blocked …" and "opens a blocked button's reason on a tap …") now use the own row's `Deaktiviraj`, which stays on the row, and moved to the deactivate tests. They still assert the same bubble behaviour;
  - new group "more-actions menu on the user list": exactly three buttons on active and deactivated rows; the menu is gone when the dialog opens and `Otkaži` returns focus to `Još`; on the last row of a full page (25 rows) the menu opens upward, inside the window, with focus on its first item.
- Dialog tests: open `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj` through the menu helper instead of a row button; nothing else changed. In `UnlockUserDialog.test.tsx`, the check that `Otključaj` becomes blocked after a successful unlock now reads the menu item.

### Verification performed

All on the final code in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe`:

- `npm run build` (check:api, tsc, vite build): PASS. It overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm run lint`: PASS.
- `npm test`: PASS, 30 files, 557 tests, 44 s.
- Focused runs during the work: the menu tests, the placement tests, and `UsersPage`, the four dialog test files, and `RuleBlockedButton` tests (186 tests): PASS.
- Temporary code breaks, each restored and checked with `cmp` against a copy:
  - choosing an item without putting focus back on `Još`: 2 tests failed;
  - focusing the first item without `preventScroll`: 1 test failed;
  - always opening below: 2 tests failed;
  - running a blocked item: 9 tests failed;
  - no outside-press listener: at first not caught, because focus leaving the menu also closed it. A test with a press that keeps focus was added; then 1 test failed;
  - Tab without the extra step through `Još`: no test failed. The step turned out to be unnecessary (the items are not in the tab order and the menu follows `Još` in the DOM, so the browser's Tab already goes to the control after `Još`), so it was removed.
- The data-setup script in the manual test was run on a copy of the current database made with SQLite's backup function (the real file was only read): it added 28 deactivated `Viewer` accounts, giving 30 accounts, 28 of them deactivated.
- Manual browser check: NOT RUN (see the script below).

### Acceptance criteria status

1. Every user row shows exactly `Izmeni podatke`, the status action, and `Još ▾`: PASS (`UsersPage.test.tsx`, columns test and "leaves exactly Izmeni podatke, the status action, and Još on every row").
2. The menu lists `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj`, each opening its dialog: PASS (columns test; the "opens the … dialog / confirmation for the row's account" tests; dialog tests).
3. On the own row and on a deactivated account, blocked items are present, greyed out, `aria-disabled="true"`, with their reasons as visible text; `Otključaj` on an account that is not locked shows `Nalog nije zaključan.`: PASS for the attributes, visible text, and descriptions (role, reset, and unlock tests). The greyed look is NOT VERIFIED until the manual script (it is CSS only).
4. Activating a blocked item does nothing: PASS (`expectBlockedMenuItem` in `UsersPage.test.tsx`; menu test for blocked items).
5. The keyboard rules work; Escape returns focus to `Još`: PASS in jsdom (menu tests). The focus ring only after a key is NOT VERIFIED until the manual script.
6. An outside click closes the menu; on the last row of a full page the menu opens upward and is fully visible: outside click PASS (menu test). Upward placement PASS with simulated sizes (menu test, `UsersPage` full-page test, placement tests). Real rendering, no clipping, and no page scroll on opening are NOT VERIFIED until the manual script.
7. All existing dialog tests pass, adjusted only for opening the action through the menu: PASS (dialog tests unchanged apart from the opening step and the one unlock check that reads the menu item).

### Manual test script

Use Edge or Chrome. Use your own administrator account. The script changes the database, so it starts with a backup and ends with a restore.

**Backup and test data**

1. Stop the application: in the terminal running `dotnet run`, press Ctrl+C.
   Expected: the terminal shows the prompt again. (Copying the files while the application runs can produce an inconsistent backup.)
2. In File Explorer, open `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`. Create a folder `backup-slice06` there, and copy `transport-manager.db`, plus `transport-manager.db-wal` and `transport-manager.db-shm` if they exist, into it.
   Expected: the folder contains the copied files.
3. Save this script as `C:\Projekti\TransportManager\add_test_users.py` (outside the API folder):

   ```python
   import sqlite3, sys, uuid

   db = sys.argv[1] if len(sys.argv) > 1 else "transport-manager.db"
   c = sqlite3.connect(db)
   viewer = c.execute("SELECT Id FROM AspNetRoles WHERE Name = 'Viewer'").fetchone()[0]
   for n in range(1, 29):
       uid = str(uuid.uuid4())
       name = f"proba{n:02d}"
       c.execute(
           "INSERT INTO AspNetUsers (Id, FirstName, LastName, IsActive, MustChangePassword, UserName, NormalizedUserName,"
           " EmailConfirmed, SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,"
           " AccessFailedCount) VALUES (?, 'Proba', ?, 0, 0, ?, ?, 0, ?, ?, 0, 0, 1, 0)",
           (uid, f"Test{n:02d}", name, name.upper(), str(uuid.uuid4()).replace("-", "").upper(), str(uuid.uuid4())),
       )
       c.execute("INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (?, ?)", (uid, viewer))
   c.commit()
   print(c.execute("SELECT COUNT(*), SUM(IsActive = 0) FROM AspNetUsers").fetchone())
   c.close()
   ```

4. In a terminal at `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, run `python ..\..\add_test_users.py`.
   Expected: it prints the total and the deactivated count. Today that is `(30, 28)`: your 2 active accounts and the 28 new deactivated accounts `proba01`–`proba28` (Proba Test01 … Proba Test28). The script commits and closes the database itself.
5. From the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`. (The frontend served by it is the build from this slice.)
   Expected: the application starts on https://localhost:7155.

**The last row of a full page**

6. Open https://localhost:7155 in Edge or Chrome, sign in with your administrator account.
   Expected: the welcome page `Dobro došli, …`.
7. Press F12, then Ctrl+Shift+M (device toolbar). In the toolbar choose `Dimensions: Responsive`, enter width `1280` and height `720`, zoom `100%`.
   Expected: the page is shown at 1280 × 720 with the side menu on the left (wide layout).
8. In the side menu, click `Korisnici`.
   Expected: the page `Korisnici` lists your two active accounts.
9. In the `Status` switch, click `Neaktivni`.
   Expected: 25 rows, Proba Test01 to Proba Test25 (sorted by `Prezime`); below the table `Prikazano 25 od 28` and `Strana 1 od 2`.
10. Scroll the page with the mouse wheel to the very bottom.
    Expected: the last row, Proba Test25 (`proba25`), is just above the pager, near the bottom of the window. With 25 rows the page is much taller than 720 px, so this always holds.
11. Click `Još` on the `proba25` row.
    Expected:
    - the menu opens above the button and is fully visible;
    - the page does not jump, and the menu stays open;
    - all three items are greyed out, each with its reason as small text on a second line: `Promeni ulogu` with `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.`, `Resetuj lozinku` with `Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.`, and `Otključaj` with `Nalog je neaktivan i ne može se otključati.`;
    - no item shows a blue focus ring.
12. Move the mouse slowly from the first item down to the third.
    Expected: only the item under the pointer has the grey highlight; there is never more than one highlighted item.
13. Click `Resetuj lozinku` in the menu.
    Expected: nothing happens; the menu stays open and no dialog appears.
14. Press Escape.
    Expected: the menu closes; `Još` on the `proba25` row has the focus outline.
15. Press Enter.
    Expected: the menu opens upward again, the page does not move, and `Promeni ulogu` has a blue focus ring.
16. Press the Down arrow twice.
    Expected: the ring moves to `Resetuj lozinku`, then to `Otključaj`.
17. Press Tab.
    Expected: the menu closes and focus moves to `Prethodna` or `Sledeća` below the table (`Prethodna` is disabled on page 1, so focus goes to `Sledeća`).

**No clipping by the table's scroll area**

18. Click `Sledeća`.
    Expected: `Strana 2 od 2` with 3 rows, Proba Test26 to Proba Test28.
19. Click `Još` on the `proba28` row (the last row).
    Expected: there is enough room below, so the menu opens below the button. It reaches beyond the table's bottom edge over the pager and is fully visible, not cut off at the table's edge.
20. Click on the empty area to the right of the `Korisnici` heading.
    Expected: the menu closes.

**Restore**

21. Close DevTools. Stop the application with Ctrl+C in its terminal.
    Expected: the terminal shows the prompt again.
22. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, delete `transport-manager.db`, `transport-manager.db-wal`, and `transport-manager.db-shm`. Copy the files from `backup-slice06` back into the folder. If the backup had no `-wal` or `-shm` file, make sure none is left in the folder.
    Expected: the folder has the same database files as at step 2, and the 28 test accounts are gone.
23. Delete the folder `backup-slice06` and the file `C:\Projekti\TransportManager\add_test_users.py`.

Send back the step numbers whose result differed, with what you saw. A screenshot helps for steps 11, 12, and 19.

### Scope check

The change stays inside the slice: the user-list rows, the shared menu, its styles, and its tests. Moving the open-popup record out of `useReasonBubble` was needed for "one popup at a time" and changes no bubble behaviour (all bubble tests pass unchanged). Left out as planned: the narrow-screen cards (Slice 09), hiding `Otključaj` on an account that is not locked (not adopted), and vehicle-list use of the menu.

### Remaining issues

- The real rendering is checked only by the manual script: the greyed look, the focus ring only after a key, upward opening, no clipping, and no page scroll on opening. jsdom does not lay out the page, so the tests simulate the sizes.
- The data-setup script was checked against the current schema on a copy of the database, but the list was not read through the running application with that data. The rows match accounts created through the application except that they have no password, which a deactivated account does not need for this check.

### Git state

- Branch `claude/ui-restyle-more-actions-menu`, created from `master` at `b2c3946c2142ef29ea26a90e8f57bed038c32ff7`; HEAD is the same commit (nothing committed).
- The working tree contains only the files listed above.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice until the manual script is reported: criteria 3, 5, and 6 have parts that are NOT VERIFIED because they depend on real browser rendering. Everything else is implemented and verified. If the manual script passes: Ready for review-slice.

## Pass 2 - 2026-12-09 - correction

### Implemented

Correction pass after the user's manual check (Firefox, DevTools Responsive 1280 × 720). The user's report is the contract:

1. **Escape left `Još` without a focus outline (defect, fixed).** After Escape the menu moves focus to `Još` by script. Firefox shows a `:focus-visible` ring on focus moved by script only when the element that had focus showed one; the menu had been used with the mouse, so `Još` got none. `Još` now carries `data-focus-ring="true"` after Escape and after Shift+Tab (which returns focus the same way), and the stylesheet draws the same outline as `:focus-visible` for it. The marker is removed when `Još` loses focus. Choosing an item with the mouse does not set it. Shift+Tab was included with the user's approval.
2. **Step 19 opened upward (script error, not a code defect).** Measured in headless Edge with the compiled project styles, the menu of a deactivated row is 320 × 204 px (items 67.4, 67.4, and 51.2 px; the first two reasons wrap to two lines). From the user's screenshot, `Još` on the `proba28` row ends about 573 px from the top of the 720 px window: about 133 px are left below for the 204 px menu and about 540 px above, so the placement rule correctly opens it upward. Opening below needs `Još` to end at or above about 502 px, which the three-row page cannot reach by scrolling. The user confirmed the upward menu was fully visible and not cut off. The script below checks the downward case at 1280 × 1000 instead.
3. **Backup and restore skipped by the user.** The 28 test accounts `proba01`–`proba28` stay in the database on purpose for Slice 09. The script below changes no data and needs no backup.

### Decisions

No material decisions. Behaviour choice approved by the user on 2026-12-09: Escape and Shift+Tab return focus to `Još` with its focus ring visible, also when the menu was opened by a mouse (common practice: browsers' `:focus-visible` rules and the WAI-ARIA menu button pattern show the ring after a key). Recorded in `docs/DESIGN.md`, "Application look and navigation", "Row actions in lists", "Menu details".

### Changed files

- `TransportManager-fe/src/components/MoreActionsMenu.tsx`: `closeToButton` takes whether a key closed the menu; Escape and Shift+Tab set the focus-ring marker on `Još`, an item choice does not; `Još` drops it on blur. Doc comment updated.
- `TransportManager-fe/src/styles/main.scss`: outline rule for `.more-actions > button[data-focus-ring]:focus`, the same as the buttons' `:focus-visible` outline.
- `TransportManager-fe/src/components/MoreActionsMenu.test.tsx`: tests below.
- Design record update: `docs/DESIGN.md`, one sub-bullet under "Menu details".
- This record: `docs/features/ui-restyle/slices/06-more-actions-menu-on-user-rows.implementation.md` (this entry).
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` (overwritten by `npm run build`).

### Tests added or changed

`MoreActionsMenu.test.tsx`:

- new: "shows Još's focus ring after Escape, also when the menu was opened and used with a mouse" (the user's path: click `Još`, hover and click a blocked item, Escape);
- new: "drops Još's focus ring when focus leaves it";
- "closes on Shift+Tab and moves to Još" now also checks the marker;
- "closes before running the chosen action, with focus back on Još" now checks that a mouse choice sets no marker.

Before the fix, the new Escape test and the extended Shift+Tab test failed (2 failed, 20 passed); after it, all pass.

### Verification performed

All on the final code in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe`:

- `npx vitest run` on `MoreActionsMenu.test.tsx` before the fix: 2 FAIL as expected (reproduction).
- Same file plus `UsersPage.test.tsx` after the fix: PASS, 102 tests.
- `npm run build`: PASS. It overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm run lint`: PASS.
- `npm test`: PASS, 30 files, 559 tests, 94 s (run alone, after the build and lint finished).
- Menu-size measurement: `sass` compiled `src/styles/main.scss` into the scratchpad, and headless Edge rendered the three blocked items of a deactivated row with it: 320 × 204 px.
- Not repeated: the placement tests and the other earlier focused runs (no placement or dialog code changed; all are included in `npm test`). Manual browser check of this pass: NOT RUN (script below).

### Acceptance criteria status

1. Every user row shows exactly `Izmeni podatke`, the status action, and `Još ▾`: PASS (unchanged; `UsersPage.test.tsx`; manual check of pass 1 matched).
2. The menu lists the three items, each opening its dialog: PASS (unchanged; tests; manual check of pass 1 matched).
3. Blocked items present, greyed out, `aria-disabled="true"`, reasons visible; `Otključaj` shows `Nalog nije zaključan.`: PASS (tests; greyed look confirmed by the user's manual check).
4. Activating a blocked item does nothing: PASS (tests; manual check of pass 1 matched).
5. Keyboard rules; Escape returns focus to `Još`: PASS in jsdom, including the focus-ring marker. The visible outline in Firefox is NOT VERIFIED until steps 5–8 below.
6. Outside click closes; on the last row of a full page the menu opens upward and is fully visible: PASS for outside click and upward opening (tests; user's manual check, including `proba28` fully visible upward). Not clipped when opening below past the table's edge: NOT VERIFIED until steps 11–13 below.
7. Existing dialog tests pass, adjusted only for opening through the menu: PASS (unchanged in this pass).

### Manual test script

Use Firefox with your own administrator account. The 28 test accounts from pass 1 must still be in the database. Nothing in this script changes data.

1. If the application is not running, start it from the repository root with `dotnet run --project TransportManager-be/TransportManager.Api`. If it is running, leave it.
   Expected: https://localhost:7155 responds. (The served frontend is the build from this pass.)
2. Open https://localhost:7155 in Firefox and sign in. Press Ctrl+Shift+R to load the new build. Press Ctrl+Shift+M and set the responsive size to `1280` × `720`.
   Expected: the page at 1280 × 720 with the side menu on the left.
3. In the side menu, click `Korisnici`, then in the `Status` switch click `Neaktivni`.
   Expected: 25 rows, `Prikazano 25 od 28`, `Strana 1 od 2`.
4. Scroll to the very bottom and click `Još` on the `proba25` row.
   Expected: the menu opens above the button; no item has a blue focus ring.
5. Click `Resetuj lozinku` in the menu.
   Expected: nothing happens; the menu stays open.
6. Press Escape.
   Expected: the menu closes and `Još` on the `proba25` row has a blue outline.
7. Press Enter, then press Shift+Tab.
   Expected: Enter opens the menu with a ring on `Promeni ulogu`; Shift+Tab closes it and `Još` again has the blue outline.
8. Click the empty area to the right of the `Korisnici` heading.
   Expected: the blue outline on `Još` disappears.
9. Click `Sledeća`.
   Expected: `Strana 2 od 2` with Proba Test26 to Proba Test28.
10. In the responsive toolbar, change the height from `720` to `1000`.
    Expected: the window is taller; the three rows and the pager are unchanged.
11. Click `Još` on the `proba28` row (the last row).
    Expected: the menu opens below the button, right-aligned with it. About 200 px tall, it reaches past the last row, over the pager, and past the card's bottom edge.
12. Look at the menu's bottom part.
    Expected: all three items with their reasons are fully visible, with nothing cut off at the table's or the card's edge.
13. Click the empty area to the right of the `Korisnici` heading.
    Expected: the menu closes.

Send back the step numbers whose result differed, with what you saw. A screenshot helps for steps 6 and 11.

### Scope check

Only the reported items were changed: the focus ring after Escape (and, approved, Shift+Tab) and the manual script. No placement code changed.

Follow-up outside this slice (not changed): the pager's disabled `Prethodna`/`Sledeća` show the normal cursor, while the mockup (`docs/ui/maketa-korisnici.html`, `.btn:disabled`) uses `cursor: not-allowed`. Where the styling lives:
- `TransportManager-fe/src/styles/main.scss`, base `button:disabled`: `cursor: wait` and opacity 0.65. This is deliberate: `docs/DESIGN.md` ("Buttons blocked by a rule") says only a button waiting for the server is `disabled` and keeps the wait cursor.
- `TransportManager-fe/src/styles/main.scss`, `.pagination button:disabled`: `cursor: default`, added on 2026-11-05 with the first user list (before the restyle), because the pager buttons are disabled at the first or last page, not waiting.
- Also note that `docs/DESIGN.md` uses `not-allowed` for buttons blocked by a rule (`aria-disabled`). Choosing `not-allowed` for the pager's disabled state is a small look decision for a later slice.

### Remaining issues

- The Firefox outline after Escape and Shift+Tab and the downward opening at 1280 × 1000 are NOT VERIFIED until the script above is run.
- `add_test_users_slice06.py` in the repository root (created 2026-12-08) is the user's copy of the pass 1 data script; not part of the slice and not touched.

### Git state

- Branch `claude/ui-restyle-more-actions-menu`, base `master` at `b2c3946c2142ef29ea26a90e8f57bed038c32ff7`; HEAD is the same commit (nothing committed).
- The working tree contains the slice files of pass 1 and this pass, plus the user's untracked `add_test_users_slice06.py`.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice until the manual script above is reported: the Firefox focus outline (criterion 5) and the downward opening without clipping (criterion 6) are NOT VERIFIED. If it passes: Ready for review-slice. The slice needs a new review after this pass.

## Pass 3 - 2026-12-09 - correction

### Implemented

Investigation of the user's report on pass 2 (Firefox): step 6 failed. The user clicked `Još` with the mouse, pressed Escape right away, and the menu closed, but `Još` had no blue outline. The user asked whether the marker is not set on this path or a CSS rule hides the outline, for a check in real Firefox, and for a test of the exact path.

Findings:

- **No CSS rule hides it.** The only `outline: none` rules in the styles are for text fields and for menu items, not `Još`. The `.more-actions > button[data-focus-ring]:focus` rule applies.
- **The marker is set and the outline is drawn on the user's path in real Firefox.** The system Firefox was driven through WebDriver BiDi with real mouse and key input (`puppeteer-core`, installed only in the session scratchpad). The target was a second instance of the application on a throwaway database (port 7166, administrator `qa_admin`, the 28 deactivated `proba` accounts) at 1280 × 720, on the `Neaktivni` list scrolled to the bottom. After a click on `Još` on the `proba25` row and Escape right away, focus was on `Još` and `data-focus-ring="true"` was set. Firefox's own `:focus-visible` did not match, as the diagnosis of pass 2 expected, and the computed outline was `solid` in the primary blue. A full-window screenshot shows the blue outline around `Još`, both headless (1×) and in a visible window (1.25× scaling). The same holds after opening with Enter and after Shift+Tab, and on an isolated page with the component.
- **The application the user tested served the current build.** `https://localhost:7155/` loads `index-DUkJcsX8.js`, the bundle of pass 2's build (13:37); the server process started at 13:46.
- **Not reproduced.** The code path works in real Firefox. The remaining difference to the user's run is Firefox's own window with DevTools open (Responsive Design Mode). The leading hypothesis: Escape did not reach the page. If DevTools took the key (for example to toggle its split console), the page lost focus, the menu closed because focus left it, and focus was never moved to `Još`, so no marker was set. The steps in the manual script below tell this apart.

No product code changed in this pass.

### Decisions

None.

### Changed files

- `TransportManager-fe/src/components/MoreActionsMenu.test.tsx`: new test "shows Još's focus ring after a click on Još and Escape right away".
- This record: `docs/features/ui-restyle/slices/06-more-actions-menu-on-user-rows.implementation.md` (this entry).
- Outside the repository, in the session scratchpad: the Firefox scripts, the test page, the throwaway database, and the screenshots.

### Tests added or changed

- `MoreActionsMenu.test.tsx`, "shows Još's focus ring after a click on Još and Escape right away": the user's exact path (mouse click on `Još`, menu opened in pointer mode, Escape), checking that the menu is closed, `Još` has focus, and the marker is set. With the fix temporarily switched off (Escape passing no keyboard close), this test failed; the file was restored and checked with `cmp`.
- The real-Firefox check is not an automated project test: it would need a browser-automation dependency, which this slice does not add.

### Verification performed

On the final code in the working tree:

- `npx vitest run src/components/MoreActionsMenu.test.tsx`: PASS, 23 tests.
- `npm run lint`: PASS.
- `npm test`: PASS, 30 files, 560 tests, 94 s, run alone.
- `npm run build`: NOT RUN in this pass (only a test file changed; the build of pass 2 is current).
- Real Firefox (system Firefox, WebDriver BiDi, real input) against the real application on a throwaway database: PASS for the outline after a click and Escape, after Enter and Escape, and after Shift+Tab.
- The user's own Firefox with DevTools Responsive Design Mode: NOT VERIFIED (steps below).

### Acceptance criteria status

1. Exactly three buttons per row: PASS (unchanged).
2. Menu items open their dialogs: PASS (unchanged).
3. Blocked items greyed, `aria-disabled`, visible reasons: PASS (unchanged).
4. Blocked item does nothing: PASS (unchanged).
5. Keyboard rules; Escape returns focus to `Još` with its outline: PASS in jsdom and in real Firefox driven by automation. NOT VERIFIED in the user's Firefox with DevTools open until the steps below.
6. Outside click, upward opening, no clipping: PASS (user's manual check of pass 2, steps 9–13 matched).
7. Dialog tests: PASS (unchanged).

### Manual test script

Firefox, the same setup as pass 2 (application on https://localhost:7155, `Korisnici`, `Neaktivni`, page 1, scrolled to the bottom). No data changes.

1. Close DevTools (F12), so that no DevTools panel is open. Press Ctrl+Shift+R.
   Expected: the page reloads; the list shows `Prikazano 25 od 28`.
2. Click `Neaktivni` if needed, scroll to the bottom, and click `Još` on the `proba25` row.
   Expected: the menu opens; no item has a blue ring.
3. Press Escape.
   Expected: the menu closes and `Još` on `proba25` has a blue outline.
4. Press Enter.
   Expected: the menu opens again, with a blue ring on `Promeni ulogu`. (This shows that focus was on `Još`.) Press Escape to close it.
5. Click the empty area to the right of the `Korisnici` heading. Open DevTools with F12 and switch on Responsive Design Mode with Ctrl+Shift+M at 1280 × 720.
   Expected: the page at 1280 × 720.
6. Click `Još` on the `proba25` row, then press Escape.
   Expected: the menu closes and `Još` has a blue outline. If it has none, look at DevTools: note whether a console panel opened or closed at the bottom of DevTools when you pressed Escape. Then press Enter: note whether the menu opens again.

Send back the results of steps 3, 4, and 6, with what DevTools did in step 6.

### Scope check

Only the requested test was added. No product code, style, or design record changed. The follow-up on the pager's disabled cursor from pass 2 stands.

### Remaining issues

- The user's failure is not reproduced. If Escape fails only with DevTools open, the cause is Firefox's DevTools taking the key, not the application, and no code change is needed. If it also fails without DevTools, the result of step 4 shows whether focus reached `Još`. That case needs a further correction pass.
- `add_test_users_slice06.py` in the repository root is the user's file, not part of the slice.

### Git state

- Branch `claude/ui-restyle-more-actions-menu`, base `master` at `b2c3946c2142ef29ea26a90e8f57bed038c32ff7`; HEAD is the same commit (nothing committed).
- The working tree contains the slice files of passes 1–3, plus the user's untracked `add_test_users_slice06.py`.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice until the user reports the steps above: criterion 5's outline in the user's Firefox is NOT VERIFIED. If steps 3 and 6 show the outline (or step 6 fails only because DevTools took Escape): Ready for review-slice. The slice needs a new review after the correction passes.

## Pass 4 - 2026-12-09 - correction

### Implemented

Record correction after the user's report on the pass 3 manual script. No code changed.

**Cause of the pass 2 step 6 failure, corrected.** Pass 3's leading hypothesis, that Firefox DevTools took the Escape key, was wrong. The user's Firefox tab had been open since before the pass 2 build, so it was still running the old frontend code, which had no focus-ring marker. The server already served the new build, as pass 3 found, but the open page had not loaded it. After a reload, pass 3 step 6 (click `Još` on `proba25`, Escape, with DevTools and Responsive Design Mode open) passed: `Još` showed the blue outline. Pass 3's other findings still hold: the marker is set on this path and no CSS rule hides the outline.

### Decisions

None.

### Changed files

- This record: `docs/features/ui-restyle/slices/06-more-actions-menu-on-user-rows.implementation.md` (this entry).

### Tests added or changed

None (no code changed).

### Verification performed

- User's manual check of the pass 3 script in Firefox: step 6 PASS after a reload, with DevTools open. Steps 3 and 4 (DevTools closed): the user's report leaves their result open. Step 6 covers the same click-and-Escape path.
- No automated checks rerun: nothing changed since pass 3 (lint PASS, `npm test` PASS with 560 tests).

### Acceptance criteria status

1. Exactly three buttons per row: PASS.
2. Menu items open their dialogs: PASS.
3. Blocked items greyed, `aria-disabled`, visible reasons: PASS.
4. Blocked item does nothing: PASS.
5. Keyboard rules; Escape returns focus to `Još` with its outline: PASS (tests; real Firefox by automation; user's Firefox, pass 3 step 6).
6. Outside click, upward opening, no clipping: PASS (user's manual check of pass 2).
7. Dialog tests: PASS.

### Scope check

Record correction only. The follow-up on the pager's disabled cursor from pass 2 stands.

### Remaining issues

- Result of pass 3 steps 3 and 4 not reported; not blocking, because step 6 verified the same path.
- `add_test_users_slice06.py` in the repository root is the user's file, not part of the slice.

### Git state

- Branch `claude/ui-restyle-more-actions-menu`, base `master` at `b2c3946c2142ef29ea26a90e8f57bed038c32ff7`; HEAD is the same commit (nothing committed).
- The working tree contains the slice files of passes 1–4, plus the user's untracked `add_test_users_slice06.py`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The slice needs a new review after the correction passes.
