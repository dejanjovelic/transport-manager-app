# Slice 05 — Open a blocked button's reason on a tap: implementation record

## Pass 1 - 2026-11-26 - initial

### Implemented

Slice ui-restyle 05, "Open a blocked button's reason on a tap". Every blocked button on `/korisnici` (`Novi korisnik`, `Izmeni podatke`, `Promeni ulogu`, `Resetuj lozinku`, `Otključaj`, and the status action) now opens its reason bubble on a tap or click:

- A tap or click toggles the bubble and does nothing else. Enter or Space on a keyboard-focused blocked button only opens it (keeps it open).
- One bubble is open at a time in the whole application: opening one closes any other.
- A second tap, a tap or press elsewhere, Escape, focus leaving the button, a scroll that moves the button, and a window resize close it.
- Mouse hover and keyboard focus still show it. Focus opens it only when it comes from the keyboard, so the focus that a tap gives on Android does not open it.
- The bubble is placed against the window (`position: fixed`), so the table's horizontal scroll area cannot clip it. It opens on its usual side, else on the other side, else below or above, kept inside the window.
- A button waiting for the server (`disabled`) has no bubble, no `aria-disabled`, and no `aria-describedby`.
- The behaviour lives in a hook that can attach to any element, so the `Neaktivno` and `Neaktivan` labels (vehicles-and-drivers Slices 10 and 13) can reuse it.

### Decisions

The user approved the preview with seven changes on 2026-11-26. The ones that decide behaviour:

1. **Placement when neither side has room** (proposed in the preview; accepted by the user as proposed): the bubble opens below the element, or above when there is no room below, kept inside the window. Recorded in `docs/DESIGN.md`, "Application look and navigation", "Row actions in lists", "Narrow-screen placement".
2. **Mouse and keyboard behaviour** (proposed in the preview, extended by the user): hover shows the bubble; a mouse click keeps it open after the pointer leaves, and a second click closes it; hover ends after about 0.15 s. Focus opens the bubble only when it comes from the keyboard (`:focus-visible`). Enter or Space keeps the bubble open; only Escape closes it. Recorded in `docs/DESIGN.md`, same section, "Mouse and keyboard".
3. **Scrolling** (the user's change; the preview proposed that the bubble follows its button): an open bubble closes on a scroll and on a resize. Recorded in `docs/DESIGN.md`, same section, "Scrolling".
   - Implementation detail: the bubble closes on a scroll that *moves the button*. When a keyboard user tabs to a button partly outside the table's visible area, the browser scrolls it into view and reports that scroll a moment later, after the bubble has opened at the button's final position. Closing on that scroll would hide the bubble that keyboard focus just opened. Any scroll by the user moves the button, so every scroll the user makes still closes the bubble.
4. **z-index** (the user asked to be told): the bubble has z-index 27, above the top bar (26), so a bubble near the top is never hidden under it. It is below the dialogs (30), the session warnings (40), and `Provera sesije` (50). Because it closes on any scroll, it never drifts over the top bar.

The user's other conditions:
- Tap tests use a touch pointer (`pointerType` `touch`).
- The reason text stays in the DOM while the bubble is closed (`hidden`).
- Also check `filter`, `backdrop-filter`, `will-change`, `contain` and `perspective` around the table. No style in `src/` sets any of them; the only `transform` rules are on the narrow-screen side menu and the search icon, which do not contain the table; the only inline style is the active-accounts card's bar width.

### Changed files

- `TransportManager-fe/src/utils/useReasonBubble.ts` (new): the shared bubble hook. It holds the application-wide "which bubble is open" record, opens on hover, keyboard focus, or a tap or click, closes in the ways listed above, and places the bubble before paint. It records whether the last input was a key or a pointer, in addition to `:focus-visible` (see Remaining issues).
- `TransportManager-fe/src/utils/reasonBubblePlacement.ts` (new): the pure placement function (side, else other side, else below, else above; centred on the element and kept inside the window, with the arrow position).
- `TransportManager-fe/src/components/RuleBlockedButton.tsx`: uses the hook; props unchanged, so `UsersPage.tsx` is not changed. A `disabled` button never has a bubble.
- `TransportManager-fe/src/styles/main.scss`: the old hover-only tooltip styles (CSS `:hover` and `:focus-visible` rules, hover bridge, dismissed class) are replaced by `.reason-bubble`: fixed position, z-index 27, width at most 18 rem and never wider than the window, and an arrow for each of the four sides at the position the hook sets. The colours and text style are unchanged.
- `TransportManager-fe/src/components/RuleBlockedButton.test.tsx` (new), `TransportManager-fe/src/utils/reasonBubblePlacement.test.ts` (new), `TransportManager-fe/src/pages/UsersPage.test.tsx`: tests (see below).
- Design record update: `docs/DESIGN.md`, three sub-bullets under "Row actions in lists" (decisions 1–3).
- This record: `docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.implementation.md`.

### Tests added or changed

- `RuleBlockedButton.test.tsx` (13 tests), with taps made by a touch pointer:
  - the reason stays in the DOM while closed and is the button's description;
  - a tap opens, a second tap closes, and the action never runs;
  - a tap that first focuses the button (not as keyboard focus) and then clicks it leaves the bubble open (Android);
  - opening a second bubble closes the first (by tap and by mouse hover);
  - a tap elsewhere closes it, and so does a press elsewhere that does not move focus (as on iOS);
  - Escape closes it, and focus stays on the button;
  - focus moving to an ordinary button closes it;
  - keyboard focus opens it; Enter, Space, Enter keep it open and run no action; Escape closes it until focus moves away;
  - hover opens it, it stays while the pointer moves onto the bubble, and it closes after the pointer leaves;
  - after a mouse click it stays when the pointer leaves, and a second click closes it;
  - a scroll that moves the button closes it (including a scroll of an inner container), a scroll that leaves it in place does not, and a resize closes it;
  - it is placed on the side where it fits (exact coordinates);
  - a `disabled` button has no bubble, no `aria-disabled`, and no `aria-describedby`, also on hover.
- `reasonBubblePlacement.test.ts` (5 tests): the preferred side; the other side at each window edge; the exact margin boundary (8 px fits, 7 px does not); below, then above, on a narrow window; the bubble kept inside the window with the arrow still on the button.
- `UsersPage.test.tsx`:
  - the test "can be reached with Tab when blocked, and Escape hides its tooltip until focus moves away" now checks that the bubble is visible or hidden, instead of the removed CSS class;
  - new test: on the user list, a tap on the own row's `Promeni ulogu` opens its bubble, a tap on a deactivated row's `Izmeni podatke` closes it and opens its own, a second tap closes that, and no dialog opens and no request for that user is sent.
  - The existing "blocked, not hidden" checks for every blocked button are unchanged and still pass.

### Verification performed

All on the final code, in the working tree, run from `C:\` (upper-case drive letter), one command at a time.

| Check | Result |
|---|---|
| Probe of jsdom and user-event before building on them | PASS. A touch tap gives `pointerdown` (touch), `mousedown`, focus with `:focus-visible` false, then a click; a Tab gives `:focus-visible` true; a keyboard click has `detail` 0. Probe file deleted afterwards. |
| `npx vitest run` on the three changed test files | PASS, 95 tests |
| Mutation checks (testing-rigor applies: order of events, one-at-a-time, closing rules) | 11 temporary code breaks, each on its own; restore checked by file hash after every run. Caught: opening a second bubble does not replace the first (one-at-a-time test); Enter/Space toggles like a tap (keyboard test); no close on a press elsewhere (tap-elsewhere test); no close on Escape (Escape and keyboard tests); no close when focus leaves (focus test, after fixing it: it first moved focus to the other blocked button, whose own bubble hid the defect); a bubble on a `disabled` button (disabled test); scroll always closes, scroll never closes (scroll test); the action runs on a blocked button (three tests); no fallback to the other side (three placement tests). **Survived:** "any focus opens the bubble" (see Remaining issues). |
| `npm run lint` | PASS |
| `npm run build` (includes `check:api` and `tsc -b`) | PASS. Overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`. |
| `npm test`, first run | FAIL, 1 of 525: `SessionLifetimeMonitor.test.tsx` "shows the idle warning with a countdown five minutes before idle expiry" timed out after 5000 ms. The run took 182 s. |
| `npm test`, rerun | PASS, 28 files, 525 tests, 159 s. |
| Manual check in a browser | NOT RUN; script below for the user. |

About the full runs: both took far longer than an idle run (about 55 s after infrastructure slice 05). No other test run or build of this repository was running; two `dotnet` processes (VS Code language services) were using little CPU. The timed-out test is in a file this slice does not touch. The timeout did not repeat on the rerun, so it is not explained; the slice 04 record describes the same slowness on this machine, including on `master`. I did not compare against `master` in this session.

### Acceptance criteria status

1. Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — **PASS** in tests (touch-pointer tap test; user-list tap test). Real touch device: NOT VERIFIED (manual steps 11–13).
2. Opening a second bubble closes the first — **PASS** (one-at-a-time test; user-list tap test).
3. A tap elsewhere, Escape, and moving focus away close the bubble — **PASS** (three tests, each caught its mutation).
4. Hover and keyboard focus still show the reason — **PASS** in tests (hover and keyboard tests, the updated user-list Escape test). Real browser: NOT VERIFIED (manual steps 3–10).
5. A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — **PASS** for the placement rules (unit tests and the placement test); **NOT VERIFIED** on a real screen, because jsdom does no layout (manual steps 11–16).
6. A button waiting for the server still uses `disabled` and shows no bubble — **PASS** (disabled test; existing user-list test "is disabled, as waiting for the server, …").

#### Manual test script

This script changes no data, so no database backup is needed. Use Edge or Chrome on a computer. The application needs no debugger. One normal session is enough; if it ends during the script, sign in again and continue from the current step.

On the admin's own row, the blocked buttons and their reasons are:
- `Promeni ulogu`: `Ulogu vašeg naloga može da promeni drugi administrator.`
- `Otključaj`: `Vaš nalog može da otključa drugi administrator.`
- `Deaktiviraj`: `Vaš nalog može da deaktivira drugi administrator.`

On any other row that is not locked, `Otključaj` shows `Nalog nije zaključan.`.

1. From the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console says the application is listening on `https://localhost:7155`. (The current build of the frontend is already in `wwwroot`.)
2. Open `https://localhost:7155` in a wide window (wider than 1200 px), sign in as an administrator, and click `Korisnici` in the side menu.
   Expected: the page with the heading `Korisnici` and the user table.
3. Move the mouse over `Otključaj` on your own row.
   Expected: a dark bubble with `Vaš nalog može da otključa drugi administrator.` opens to the left of the button, with its arrow pointing at the button.
4. Move the mouse slowly from the button onto the bubble.
   Expected: the bubble stays open.
5. Move the mouse away to an empty part of the page.
   Expected: the bubble closes after a brief moment.
6. Click `Otključaj` on your own row, then move the mouse away.
   Expected: the bubble opens and stays open after the mouse leaves; no dialog opens.
7. Click `Otključaj` on your own row again.
   Expected: the bubble closes; no dialog opens.
8. Click `Promeni ulogu` on your own row, then click `Deaktiviraj` on your own row.
   Expected: after the second click, only the `Deaktiviraj` bubble is open; the `Promeni ulogu` bubble has closed.
9. Press Escape.
   Expected: the bubble closes.
10. Click inside the `Pretraga` field, then press Tab until `Promeni ulogu` on your own row has the focus ring. Then press Enter, then Space, then Escape, then Tab.
    Expected: the bubble opens when the button gets focus; it stays open after Enter and after Space, and no dialog opens; Escape closes it while the focus ring stays on the button; Tab moves focus to `Resetuj lozinku`; the `Promeni ulogu` bubble stays closed, and the bubble of `Resetuj lozinku` (also blocked on your own row) opens instead.
11. Press F12 to open DevTools, press Ctrl+Shift+M to turn on the device toolbar, choose `iPhone SE` (375 px wide), and reload the page with F5 (the touch emulation applies only after a reload). Close the DevTools panel's other tabs if they cover the page, but keep the device toolbar on.
    Expected: the user list in a 375 px wide frame; the table scrolls sideways (the card layout comes in a later slice).
12. Swipe the table to the left until the `Deaktiviraj` button on your own row is at the frame's right edge, then tap `Deaktiviraj`.
    Expected: the bubble with `Vaš nalog može da deaktivira drugi administrator.` is fully visible inside the frame, not cut off by the table's edge. It opens to the left of the button, or below it (above it when the button is near the bottom) when there is no room on the left. Its arrow points at the button. No dialog opens.
13. Tap `Deaktiviraj` on your own row again.
    Expected: the bubble closes.
14. Tap `Otključaj` on your own row, then tap an empty part of the page (for example next to the heading `Korisnici`).
    Expected: the bubble opens with the first tap and closes with the second.
15. Swipe the table back to the right until `Promeni ulogu` on your own row is at the frame's left edge, then tap it.
    Expected: there is no room on its left, so the bubble opens on its right (or below it when the right has no room either), fully visible, with the arrow pointing at the button.
16. With that bubble open, swipe the table sideways a little.
    Expected: the bubble closes.
17. Tap `Promeni ulogu` on your own row again, then scroll the page up or down a little.
    Expected: the bubble opens, then closes when the page scrolls.
18. Tap `Promeni ulogu` on your own row again, then change the device toolbar's width (for example choose `Responsive` and drag the frame wider).
    Expected: the bubble closes.
19. In DevTools, open the `Network` tab, set throttling to `Slow 4G` (or `3G`), reload the page with F5, and tap `Novi korisnik` while `Učitavanje korisnika...` is shown.
    Expected: `Novi korisnik` is greyed out, the tap does nothing, and no bubble opens. Set throttling back to `No throttling` afterwards.
20. Close the browser tab, then stop the application with Ctrl+C in its console.
    Expected: the application stops.

### Scope check

The change stayed inside the slice: the shared blocked-button component, the new hook and placement function, its styles, the tests, and the design record of the user's decisions. `UsersPage.tsx` needed no change, because the component's props are unchanged. Not done (other slices): reasons inside the `Još` menu (Slice 06), the `Neaktivno` and `Neaktivan` labels (vehicles-and-drivers Slices 10 and 13), and the narrow-screen card layout (Slice 09).

### Remaining issues

- **The rule "pointer focus does not open the bubble" has no failing test.** Breaking the rule so that any focus opens the bubble leaves every test passing. In this design, a tap's click always ends with the bubble open, whether or not the focus opened it first, so the Android case the user described cannot go wrong through this rule. The rule can still be seen when a button gets focus from a script after a mouse or touch input, for example when focus returns to `Novi korisnik` after a dialog closes. jsdom treats that kind of focus as `:focus-visible`, while browsers follow the last input, so the case cannot be tested faithfully here. Manual step 10 covers keyboard focus; the touch steps show that a tap opens the bubble only once.
- **jsdom only approximates `:focus-visible`.** On the user list it reported `false` after a Tab from a button that had been focused by a script. The hook therefore also records whether the last input was a key (any key without Alt, Ctrl or Meta) or a pointer press, and opens on focus when either says "keyboard". In a browser, both agree for a Tab and for a tap.
- The full test run is slow on this machine (182 s and 159 s); the one timeout did not repeat. See "Verification performed".
- The manual script has not been run (criteria 1, 4 and 5 on a real screen).

### Git state

- Working branch: `claude/ui-restyle-tap-opened-reason-bubble`, created from `master` at `7002abf3a3c7835700bd64a93a86419e4bb3377f`; HEAD is the same commit (nothing committed).
- The working tree contains only this slice's changes: the files listed under "Changed files". The ignored `wwwroot/` build output was overwritten by `npm run build`.
- No commit, push, or merge was done.

Suggested commit message:

```
feat(ui-restyle): open a blocked button's reason on a tap

- a tap or click toggles the reason bubble and runs nothing; Enter
  or Space keeps it open; one bubble is open at a time
- a tap elsewhere, Escape, focus leaving, a scroll that moves the
  button, and a resize close it; keyboard focus (focus-visible) and
  hover still open it
- the bubble is fixed to the window, so the table's scroll area
  cannot clip it; it flips side, else opens below or above
- reusable hook for the later Neaktivno and Neaktivan labels
```

### Handoff

Ready for review-slice. The parts that need a real screen are listed as NOT VERIFIED, with the manual script above.

## Pass 2 - 2026-11-26 - correction

### Implemented

No code change. This pass records the user's manual test results for Pass 1 and replaces step 15 of the Pass 1 manual script, which could not be carried out. The user asked to fix step 15 in the record; earlier entries are not edited, so the replacement is given here and supersedes step 15 of Pass 1.

### Manual test results reported by the user (Pass 1 script)

Every step passed, with these notes:

- Step 7: passed. The first click kept the bubble open after the pointer left; the second click closed it.
- Step 8: passed. Moving the mouse onto `Deaktiviraj` already opened its bubble and closed the `Promeni ulogu` bubble, before the click. The user accepts this: hover counts as opening a bubble, and only one is open at a time.
- Step 15: not executable as written. `Promeni ulogu` is in the table's last column, so the table cannot scroll far enough to bring it to the frame's left edge. The user checked it at the right edge instead: the bubble opened on its left, fully visible. That shows the bubble is not clipped, but not that it switches to its other side.

### Why step 15 failed, and the replacement

Every row button prefers its left side, and the action column always has the rest of the table to its left, so a row button never lacks room on its left. A real side switch needs a button whose preferred side is its right: `Novi korisnik`. It sits at the right end of the page header and is blocked only at six or more active accounts. The replacement steps set six active accounts, so they start with a database backup and end with a restore.

The bubble of `Novi korisnik` (at most 18 rem, about 288 px wide) plus the 10 px gap and the 8 px window margin needs about 306 px of free space to the right of the button. At browser zoom 50 %, a maximized window on a normal screen leaves more than that. In a window about 1000 px wide at 100 % zoom, only the content area's 24 px padding is left, so the bubble must open on the left.

#### Replacement for step 15 (steps 15a–15l)

Run these after the rest of the Pass 1 script. They change data. The application must be stopped for the backup (15a) and the restore (15k).

15a. Make sure the application is stopped (Ctrl+C in its console) and `npm run dev` is not running. In File Explorer, open `TransportManager-be\TransportManager.Api`. Copy `transport-manager.db`, and any `transport-manager.db-wal` and `transport-manager.db-shm` files next to it, into a new folder outside the repository, for example `C:\Temp\tm-backup-05`.
     Expected: the folder contains `transport-manager.db`, and any `-wal` and `-shm` files that existed.

15b. If `C:\Temp\set_active_accounts.py` from the slice 04 manual test no longer exists, save the script given in `docs/features/ui-restyle/slices/04-active-accounts-card.implementation.md`, Pass 1, manual test step 2, under that name. It removes the test accounts it added earlier, then adds active test accounts (`test-aktivan-01`, …) until the number of active accounts equals the number given. In a terminal at the repository root, run `python C:\Temp\set_active_accounts.py TransportManager-be\TransportManager.Api\transport-manager.db 6`.
     Expected: it prints `6 active accounts`. If it says that more than 6 other accounts are already active, the limit is already exceeded, which also blocks `Novi korisnik`; continue. The script commits and closes the database, so nothing stays locked.

15c. In the same terminal, run `dotnet run --project TransportManager-be/TransportManager.Api`.
     Expected: the console says the application is listening on `https://localhost:7155`.

15d. In Edge or Chrome, with the DevTools device toolbar off and the window maximized, open `https://localhost:7155`, sign in as an administrator, and click `Korisnici` in the side menu.
     Expected: the `Korisnici` page; the `Aktivni nalozi` card shows `6 / 6` (or more), and `Novi korisnik` at the right end of the header is greyed out.

15e. Press Ctrl+Minus until the zoom shown in the address bar is 50 %.
     Expected: the page is smaller, with a wide empty area to the right of the header and the table.

15f. Move the mouse over `Novi korisnik`.
     Expected: the bubble with `Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).` opens to the **right** of the button (its usual side), fully visible, with its arrow pointing left at the button.
     If it opens on the left, there is still too little room on the right: press Ctrl+Minus once more (33 %) and repeat this step.

15g. Move the mouse away, then press Ctrl+0.
     Expected: the bubble closes; the zoom is back to 100 %.

15h. Make the window about 1000 px wide: restore it from maximized and drag its right edge, or on a 1920 px screen press Win+Left to snap it to the left half (960 px). Keep it wider than 860 px, so the side menu stays visible next to the content.
     Expected: the side menu on the left, and `Novi korisnik` at the right end of the header, close to the window's right edge.

15i. Move the mouse over `Novi korisnik`.
     Expected: the bubble opens to the **left** of the button, because there is no room on its right. It is fully visible inside the window, and its arrow points right at the button. This is the switch to the other side.

15j. Click `Novi korisnik`, move the mouse away, then click `Novi korisnik` again.
     Expected: the first click keeps the bubble open on the left after the pointer leaves, and no dialog opens; the second click closes it.

15k. Close the browser tab and stop the application with Ctrl+C in its console. In `TransportManager-be\TransportManager.Api`, delete `transport-manager.db`, and any `transport-manager.db-wal` and `transport-manager.db-shm` files. Copy the backed-up files from `C:\Temp\tm-backup-05` back into the folder.
     Expected: the folder contains exactly the backed-up files; if the backup had no `-wal` or `-shm` file, none is left there.

15l. Optional check of the restore: start the application again as in 15c, sign in, and open `Korisnici`.
     Expected: the `Aktivni nalozi` card shows the count from before 15b, and no `test-aktivan-…` account is in the list. Stop the application with Ctrl+C afterwards.

### Verification performed

- No code changed in this pass, so no build, lint, or test was rerun; the Pass 1 results still describe the code.
- Steps 15a–15l: NOT RUN (for the user).
- The width figures above come from the styles and code: bubble width `min(18rem, calc(100vw - 16px))` in `TransportManager-fe/src/styles/main.scss`, the 10 px gap and 8 px margin in `TransportManager-fe/src/utils/reasonBubblePlacement.ts`, the content area's 24 px padding in `TransportManager-fe/src/styles/_layout.scss`, and `tooltipSide="end"` on `Novi korisnik` in `TransportManager-fe/src/pages/UsersPage.tsx`.

### Acceptance criteria status

1. Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — **PASS** (tests; manual steps 11–14 passed).
2. Opening a second bubble closes the first — **PASS** (tests; manual step 8 passed, with the hover note above).
3. A tap elsewhere, Escape, and moving focus away close the bubble — **PASS** (tests; manual steps 9, 10 and 14 passed).
4. Hover and keyboard focus still show the reason — **PASS** (tests; manual steps 3–5 and 10 passed).
5. A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — fully visible: **PASS** (manual step 12 and the user's right-edge check for step 15). Opens on the other side: **PASS** in tests, **NOT VERIFIED** on a real screen until steps 15a–15l are run.
6. A button waiting for the server still uses `disabled` and shows no bubble — **PASS** (tests; manual step 19 passed).

### Scope check

Record only. No change to code, tests, or `docs/DESIGN.md`.

### Remaining issues

- The side switch on a real screen (criterion 5) waits for steps 15a–15l.
- Unchanged from Pass 1: the "pointer focus does not open the bubble" rule has no failing test, and the full test run was slow on this machine.

### Git state

- Branch `claude/ui-restyle-tap-opened-reason-bubble`, base `master` at `7002abf3a3c7835700bd64a93a86419e4bb3377f`; HEAD unchanged; nothing committed, pushed, or merged.
- Working tree: the Pass 1 changes plus this entry.

### Handoff

Ready for review-slice once the user reports steps 15a–15l. If the switch fails there, that is a defect for a new correction pass.

## Pass 3 - 2026-11-26 - correction

### Implemented

Correction pass for slice ui-restyle 05, "Open a blocked button's reason on a tap", after Review 1 (`CHANGES REQUIRED`). The user replaced the review's suggested fix with a change to the mouse rule:

- With a mouse, the bubble shows only on hover, and a mouse click on a blocked button changes nothing: it neither keeps the bubble open nor closes it. The bubble closes about 0.15 s after the pointer leaves the button and the bubble.
- A tap with a finger or a pen still opens and closes the bubble. The keyboard is unchanged: focus opens it, Enter and Space keep it open, and Escape and focus leaving close it. A click with no preceding pointer press (as some screen readers send) behaves as before.
- A bubble now forgets that a tap or the keyboard kept it open whenever it closes for any reason, including when another bubble replaces it. Without this, the review's defect stayed reachable on a touch laptop: tap A, mouse-hover B, then mouse-hover A again, and A's bubble stayed open after the mouse left.

Review findings:

1. Defect "a bubble reopened by hover stays open after the mouse leaves, once another bubble has taken over from a clicked one": **fixed**. The mouse click no longer keeps a bubble open (the user's decision), and the "kept open" mark is cleared on every close. Two new tests cover the review's sequence and the touch-laptop variant. All three new tests fail on the Pass 1 code (mutation M3 below).
2. Verification gap "no test fails if mouse or touch focus opens the bubble": **unchanged**, as accepted by the review (jsdom treats focus set by a script as keyboard focus).

### Decisions

- **Mouse rule** (the user's decision on 2026-11-26): a mouse click changes nothing, and with a mouse the bubble shows only on hover. This replaces the review's suggested fix, which kept click-to-keep-open and only cleared the stale state. Recorded in `docs/DESIGN.md`, "Application look and navigation", "Row actions in lists", "Mouse and keyboard". The sentence about the click handler in the `aria-disabled` bullet above it now says that the toggle applies to a tap and that a mouse click does nothing.
- **Pen** (proposed in the preview; the user confirmed it): a pen tap behaves like a finger tap. Recorded in the same "Mouse and keyboard" bullet.
- Clearing the "kept open" mark on every close was proposed in the preview as part of the fix and approved with it.
- The user added touch steps to the manual script (steps 12–15 below), because the click handler now depends on the pointer type.

### Changed files

- `TransportManager-fe/src/utils/useReasonBubble.ts`:
  - records the pointer type of the last press on the element;
  - ignores a click that follows a mouse press;
  - clears the "kept open" mark whenever the bubble is not open;
  - comments updated to the new mouse rule.
- `TransportManager-fe/src/components/RuleBlockedButton.test.tsx`: the pinning test replaced, and two sequence tests added (see below).
- Design record update: `docs/DESIGN.md`, "Row actions in lists": the "Mouse and keyboard" bullet and the click-handler sentence in the `aria-disabled` bullet.
- This record: `docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.implementation.md` (this entry).
- Unchanged in this pass:
  - `TransportManager-fe/src/components/RuleBlockedButton.tsx`: it already passes the hook's trigger props to the button, and they now include the pointer-press handler;
  - the styles, the placement function, and `TransportManager-fe/src/pages/UsersPage.test.tsx`.

### Tests added or changed

In `TransportManager-fe/src/components/RuleBlockedButton.test.tsx` (now 15 tests):

- Replaced "stays open after a mouse click when the pointer leaves, and a second click closes it" with "changes nothing on a mouse click: the bubble stays while hovered and closes after the pointer leaves". Two clicks on a hovered button leave the bubble open while the pointer stays, it closes after the pointer leaves, and the action never runs.
- New: "closes a bubble reopened by hover when the pointer leaves, after a click and another bubble's hover". This is the review's sequence: click A, leave, hover B, leave, hover A, leave. A closes.
- New: "forgets a tap that kept it open once another bubble replaced it, so a later hover does not keep it". Tap A, mouse-hover B (A closes), leave, hover A, leave. A closes.

### Verification performed

All checks ran on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter), one command at a time.

| Check | Result |
|---|---|
| `npx vitest run src/components/RuleBlockedButton.test.tsx` | PASS, 15 tests. |
| Mutation checks (testing-rigor applies, because the defect depends on the order of events). Each ran `RuleBlockedButton.test.tsx` and `UsersPage.test.tsx` (92 tests); the hook file was restored and checked by hash after each run. | None survived. M1, mouse clicks keep the bubble open again: caught by "changes nothing on a mouse click". M2, the "kept open" mark is never cleared: caught by "forgets a tap …". M3, both together (the Pass 1 code): caught by all three new tests, including the review's sequence. M4, taps ignored like mouse clicks: caught by six tap tests, including the user-list tap test. |
| `npm run lint` | PASS. |
| `npm run build` (includes `check:api` and `tsc -b`) | PASS. Overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`. |
| `npm test` | PASS, 28 files, 527 tests, 151 s. Slower than the 72 s run in Review 1, with no timeout; no other test run or build of this repository was running. |
| Manual check in a browser | NOT RUN; the script below is for the user. |

Not repeated from earlier passes, because this pass does not affect them: the Pass 1 and Pass 2 manual steps for the keyboard, placement and the side switch. The touch steps that exercise the click handler are repeated in the script below, because the click handler now depends on the pointer type.

### Acceptance criteria status

1. Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — **PASS** in tests (tap tests; mutation M4). On a touch screen after this change: **NOT VERIFIED** until manual steps 12–14.
2. Opening a second bubble closes the first — **PASS** in tests (one-at-a-time test, user-list tap test). By touch after this change: **NOT VERIFIED** until manual step 15.
3. A tap elsewhere, Escape, and moving focus away close the bubble — **PASS** (code and tests unchanged; tests rerun).
4. Hover and keyboard focus still show the reason — **PASS** in tests (hover, keyboard and the new mouse tests). The new mouse rule in a real browser: **NOT VERIFIED** until manual steps 3–11.
5. A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — **PASS** (placement code unchanged; Pass 1 step 12 and the user's steps 15a–15l).
6. A button waiting for the server still uses `disabled` and shows no bubble — **PASS** (disabled test; Pass 1 step 19).

#### Manual test script

This script replaces Pass 1 steps 6–8 and Pass 2 step 15j, which checked that a mouse click keeps the bubble open. It changes no data, so no database backup is needed. Use Edge or Chrome on a computer; the application needs no debugger. One normal session is enough; if it ends during the script, sign in again and continue from the current step.

On the administrator's own row, the blocked buttons and their reasons are:
- `Promeni ulogu`: `Ulogu vašeg naloga može da promeni drugi administrator.`
- `Otključaj`: `Vaš nalog može da otključa drugi administrator.`
- `Deaktiviraj`: `Vaš nalog može da deaktivira drugi administrator.`

1. From the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console says the application is listening on `https://localhost:7155`. (The current build of the frontend is already in `wwwroot`.)
2. Open `https://localhost:7155` in a wide window (wider than 1200 px), sign in as an administrator, and click `Korisnici` in the side menu.
   Expected: the page with the heading `Korisnici` and the user table.
3. Move the mouse over `Otključaj` on your own row.
   Expected: the bubble with `Vaš nalog može da otključa drugi administrator.` opens to the left of the button.
4. Without moving the mouse, click `Otključaj`.
   Expected: the bubble stays open; no dialog opens.
5. Without moving the mouse, click `Otključaj` once more.
   Expected: the bubble still stays open (a click does not close it); no dialog opens.
6. Move the mouse away to an empty part of the page.
   Expected: the bubble closes after a brief moment; the clicks did not keep it open.
7. Click `Promeni ulogu` on your own row.
   Expected: its bubble is open while the mouse is on the button; no dialog opens.
8. Move the mouse directly onto `Deaktiviraj` on your own row.
   Expected: the `Deaktiviraj` bubble opens and the `Promeni ulogu` bubble is closed.
9. Move the mouse away to an empty part of the page.
   Expected: the `Deaktiviraj` bubble closes after a brief moment.
10. Move the mouse over `Promeni ulogu` on your own row again.
    Expected: its bubble opens.
11. Move the mouse away to an empty part of the page.
    Expected: the bubble closes after a brief moment. This is the sequence from Review 1; before this pass the bubble stayed open here.
12. Press F12 to open DevTools, press Ctrl+Shift+M to turn on the device toolbar, choose `iPhone SE` (375 px wide), and reload the page with F5 (the touch emulation applies only after a reload). If `Otključaj` on your own row is not in view, swipe the table to the left until it is.
    Expected: the user list in a 375 px wide frame, with `Otključaj` on your own row visible.
13. Tap `Otključaj` on your own row.
    Expected: the bubble with `Vaš nalog može da otključa drugi administrator.` opens and stays open after the tap, fully visible inside the frame; no dialog opens.
14. Tap `Otključaj` on your own row again.
    Expected: the bubble closes; no dialog opens.
15. Tap `Promeni ulogu` on your own row, then tap `Deaktiviraj` on your own row.
    Expected: after the first tap, the `Promeni ulogu` bubble is open; after the second tap, only the `Deaktiviraj` bubble is open. No dialog opens.
16. Close the browser tab, then stop the application with Ctrl+C in its console.
    Expected: the application stops.

### Scope check

The change stayed inside the correction: the mouse rule, the cleared "kept open" mark, their tests, and the design record of the user's decision. Touch, keyboard, placement and styles are unchanged. No optional review improvement was made.

### Remaining issues

- Unchanged from Pass 1: no test fails if focus from a mouse or touch input opens the bubble. Review 1 accepted this as a non-blocking gap.
- The full test run is still slow on this machine (151 s, against about 60–70 s on an idle machine), without failures.
- The manual script above has not been run.

### Git state

- Branch `claude/ui-restyle-tap-opened-reason-bubble`, base `master` at `7002abf3a3c7835700bd64a93a86419e4bb3377f`; HEAD unchanged; nothing committed, pushed, or merged.
- Working tree: the Pass 1 changes, this pass's changes, this record, and the Review 1 record `docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.review.md`. Nothing unrelated.

### Handoff

Ready for review-slice. The slice needs a new review after this pass. The new mouse rule and the touch steps on a real screen stay NOT VERIFIED until the user reports the manual script above.

## Pass 4 - 2026-11-26 - correction

### Implemented

Correction pass for slice ui-restyle 05, "Open a blocked button's reason on a tap", after Review 2 (`CHANGES REQUIRED`). Tests only; no application code changed.

Review findings:

1. Required, verification gap "no test fails if a pen tap is treated like a mouse click": **fixed**. New test: a pen tap opens the bubble, a second pen tap closes it, and the action never runs.
2. Optional, "a click with no pointer press before it (as some screen readers send) has no test": **fixed**, at the user's request, keeping the current behaviour (such a click toggles the bubble).
3. Optional, "the closing listeners are re-registered on every render": **skipped**, at the user's request.

User-reported manual evidence received before this pass: all 16 steps of the Pass 3 manual script passed (stated in the Review 2 request).

### Decisions

- The user chose, in this session, to add the test for a click with no preceding press and keep the current behaviour, and to skip the listener change. This sets no new design rule, so `docs/DESIGN.md` is unchanged.

### Changed files

- `TransportManager-fe/src/components/RuleBlockedButton.test.tsx`: two tests added (see below).
- This record: `docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.implementation.md` (this entry).
- Unchanged in this pass: all application code, styles, `TransportManager-fe/src/pages/UsersPage.test.tsx`, and `docs/DESIGN.md`.

### Tests added or changed

In `TransportManager-fe/src/components/RuleBlockedButton.test.tsx` (now 17 tests):

- "opens and closes on a pen tap like a finger tap": `fireEvent.pointerDown` with `pointerType: "pen"`, then `fireEvent.click` with `detail: 1`, twice. user-event cannot simulate a pen, so the events are sent directly.
- "toggles on a click with no press before it, as some screen readers send": `fireEvent.click` with `detail: 1`, twice, with no pointer press.

Both check that the bubble opens, then closes, and that the action never runs.

### Verification performed

All checks ran on the final code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter), one command at a time.

| Check | Result |
|---|---|
| `npx vitest run src/components/RuleBlockedButton.test.tsx` | PASS, 17 tests. |
| Mutation checks on `TransportManager-fe/src/utils/useReasonBubble.ts`, each running `RuleBlockedButton.test.tsx` and `UsersPage.test.tsx` (94 tests); the file was restored from a copy and checked by hash after each run. | M5, pen taps ignored like mouse clicks: caught by the pen test (1 failed, 93 passed). M6, a click with no press ignored like a mouse click: caught by the no-press test (1 failed, 93 passed). A first attempt from Git Bash (lower-case `c:` path) printed no test results and is not counted as evidence. |
| `npm run lint` | PASS. |
| `npm run build` (includes `check:api` and `tsc -b`) | PASS. Overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` (the same bundle names as before, as the application code is unchanged). |
| `npm test` | PASS, 28 files, 529 tests, 143 s, no timeout. |
| Manual check in a browser | NOT APPLICABLE: no application code changed. |

Not repeated: the manual scripts of Passes 1–3, as this pass changes no application code.

### Acceptance criteria status

1. Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — **PASS** (tap tests, now also for a pen and for a click with no press; mutations M5 and M6; Pass 3 manual steps 12–14). A pen tap on a real screen is not verified manually.
2. Opening a second bubble closes the first — **PASS** (one-at-a-time and user-list tap tests; Pass 3 manual steps 8 and 15).
3. A tap elsewhere, Escape, and moving focus away close the bubble — **PASS** (tests unchanged and rerun; Pass 1 manual steps).
4. Hover and keyboard focus still show the reason as before — **PASS** (hover, keyboard and mouse tests; Pass 3 manual steps 3–11).
5. A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — **PASS** (placement tests; Pass 1 step 12, Pass 2 steps 15a–15l, Pass 3 step 13).
6. A button waiting for the server still uses `disabled` and shows no bubble — **PASS** (disabled test; Pass 1 step 19).

### Scope check

Only the required finding and the one optional finding the user approved. No application code changed.

### Remaining issues

- Unchanged from Pass 1: no test fails if focus from a mouse or touch input opens the bubble (accepted by Review 1 as non-blocking).
- A pen tap has not been tried on a real device.
- The full test run stays slow on this machine (143 s, against about 60–70 s on an idle machine), without failures.

### Git state

- Branch `claude/ui-restyle-tap-opened-reason-bubble`, base `master` at `7002abf3a3c7835700bd64a93a86419e4bb3377f`; HEAD unchanged; nothing committed, pushed, or merged.
- Working tree: the earlier slice changes, this pass's test change, this record, and the review record with Reviews 1 and 2. Nothing unrelated.

### Handoff

Ready for review-slice. The slice needs a new review after this pass.
