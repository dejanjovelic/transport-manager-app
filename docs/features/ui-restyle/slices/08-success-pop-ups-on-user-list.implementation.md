# Implementation record — Slice 08: Confirm successful user-list writes with a pop-up

## Pass 1 - 2026-12-10 - initial

### Implemented

ui-restyle Slice 08, "Confirm successful user-list writes with a pop-up". A shared success pop-up mechanism for the private pages, and its use on the user list:

- `Podaci korisnika {username} su sačuvani.` after `Izmeni podatke`, also when the save changed nothing.
- `Uloga korisnika {username} je promenjena.` after `Promeni ulogu`, except when the saved role is the one the account already had.
- `Nalog {username} je deaktiviran.` after `Deaktiviraj`.
- `Nalog {username} je otključan.` after `Otključaj`, also when the account was no longer locked, because the text is still true.
- No pop-up after create, password reset or reactivation, and none after a failed write.

The pop-ups sit in the bottom-right corner; on a narrow screen they span the bottom with 14 px margins. They stack newest on top and disappear after 5 seconds. Each has a ✕ (`Zatvori`). The timer pauses while the pointer is over the pop-up or its ✕ has focus, and then continues with the time that was left. A pop-up never takes focus when it appears. All pop-ups are announced through one always-present `role="status"` region with `aria-atomic="false"`. The region sits inside the session content, so `Provera sesije` hides it, and leaving the private pages (sign-out or session loss) removes every pop-up. Pop-ups stay above an open dialog, and a mouse click on their ✕ works there.

### Decisions

1. **Unchanged role save.** Question: should `Uloga korisnika {username} je promenjena.` appear when `Promeni ulogu` saves the role the account already has? The server treats this as a successful no-op and returns the same version. Alternatives: no pop-up, recognised by the reply carrying the version that was sent (recommended, because the design says a pop-up appears only when its text is true); or always show it (the slice text read literally, but untrue). User's choice: no pop-up. Recorded in `docs/DESIGN.md`, "Success pop-ups", "Unchanged role".
2. **Focus after closing a pop-up with ✕.** This replaces planned behavior choice 3 at the approval gate. The plan had been to leave focus where it falls. The user's condition: when a pop-up is closed by its ✕ and the ✕ had focus (as after a mouse click in most browsers), focus returns to the element that had it before. That element is inside the dialog if one is open; otherwise it is the element focused before the ✕. If that element is gone, focus goes to the open dialog's initial focus target; with no dialog open, focus is left as it is. Also required: a test for the open-dialog case. Recorded in `docs/DESIGN.md`, "Success pop-ups", "Closing a pop-up with ✕".

### Changed files

- `TransportManager-fe/src/context/PopUpContextDefinition.ts` (new): the pop-up context, `usePopUps()`, and the 5-second duration.
- `TransportManager-fe/src/context/PopUpContext.tsx` (new): `PopUpProvider`, which holds the pop-up list (newest first), renders the always-present `role="status"` region after its children, handles the per-pop-up timer with pause and resume, and returns focus when a focused ✕ closes a pop-up.
- `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`: wraps the session content's `DialogUnderlay` in `PopUpProvider`, so the region is part of the private content (hidden by the session check, unmounted on sign-out) and comes after the dialogs, not inside the part that becomes inert under a dialog.
- `TransportManager-fe/src/components/DialogLayerDefinition.ts`, `TransportManager-fe/src/components/DialogLayer.tsx`, `TransportManager-fe/src/components/Dialog.tsx`: each registered dialog now also reports its initial focus target, and the layer exposes `topDialogInitialFocus()`. This is needed for the fallback in decision 2.
- `TransportManager-fe/src/components/EditUserProfileDialog.tsx`, `ChangeUserRoleDialog.tsx`, `DeactivateUserDialog.tsx`, `UnlockUserDialog.tsx`: show their text on success, with the username taken from the server's reply. The role dialog skips the pop-up when the reply's version equals the one sent.
- `TransportManager-fe/src/styles/main.scss`: styles for the pop-ups. z-index 35: above the dialogs (30), below the session UI (40) and the session check (50). The mockup's green is darkened to `$c-success` (#047857) so the white 13 px text has a contrast of about 5.5:1. The slide-in is skipped when the system asks for reduced motion. The ✕ is 44 × 44 px on touch screens, as the panel's ✕ is.
- `TransportManager-fe/src/test/popUps.ts` (new): test helpers that read the pop-up texts from the status region.
- Design record: `docs/DESIGN.md`, "Success pop-ups", two sub-bullets added for decisions 1 and 2.
- Implementation record: `docs/features/ui-restyle/slices/08-success-pop-ups-on-user-list.implementation.md` (this file).

### Tests added or changed

- `TransportManager-fe/src/context/PopUpContext.test.tsx` (new, 11 tests):
  - On exact fake time: the polite region with `aria-atomic="false"` and unchanged focus; still visible at 4 999 ms and gone at 5 000 ms; ✕ closes at once; hover pauses for 60 s and then exactly the remaining 3 000 ms runs; the same for focus on ✕; two pop-ups stack newest on top with separate timers.
  - With real user-event mouse clicks: focus returns to the page element; focus returns into the open dialog, to the control that had it (the case the user required); focus goes to the dialog's initial target when that control is gone.
  - In the whole app: a pop-up held by the pointer is inert and hidden from screen readers under `Provera sesije`; a pop-up is gone after `Odjavi se`.
- `TransportManager-fe/src/components/UnlockUserDialog.test.tsx`, `DeactivateUserDialog.test.tsx`, `EditUserProfileDialog.test.tsx`, `ChangeUserRoleDialog.test.tsx`: the exact text shown exactly once after success, also after a `DATABASE_BUSY` retry. No pop-up after rejections, generic failures, busy replies and unknown outcomes, with the dialog's error unchanged. New tests: an unchanged `Izmeni podatke` save shows its pop-up; an unchanged role save shows none.
- `TransportManager-fe/src/components/CreateUserDialog.test.tsx`, `ReactivateUserDialog.test.tsx`, `ResetUserPasswordDialog.test.tsx`: no pop-up after success (the one-time password dialog is the confirmation).

### Verification performed

All checks ran in the working tree, on the final code.

- `npx tsc -b`: PASS.
- `npx vitest run src/context/PopUpContext.test.tsx`: PASS, 11/11.
- The seven user dialog test files together: PASS, 135/135.
- Mutations (`references/testing-rigor.md`, time and order rules). Each was applied temporarily, the targeted tests were run, and the files were restored and checked by MD5:
  - pause ignored (`paused = false`): caught by both "stays while…" tests;
  - full restart after a pause instead of the remaining time: caught by both "stays while…" tests;
  - newest at the bottom: caught by the stacking test;
  - no focus return after ✕: caught by all three focus tests;
  - role pop-up always shown: caught by "shows no pop-up when the role saved is the one the account already has".
- `npm run build` (check:api, tsc -b, vite build): PASS. It overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm run lint`: PASS.
- `npm test` (full suite, from `C:\…`):
  - Run 1: 239 s, 598/601. Failures: `SessionLifetimeMonitor.test.tsx` "shows the idle warning with a countdown five minutes before idle expiry" (5 s timeout); `UsersPage.test.tsx` "sends a normal Operator session to the home page without a message" (`Dobro došli, Petar.` not found in time); `UsersPage.test.tsx` "shows every column, the role and status labels, the flags and the invalid-role marker" (5 s timeout).
  - Run 2: 162 s, 600/601. Failure: `UsersPage.test.tsx` "shows every column…" (5 s timeout).
  - That test alone: 1 721 ms; the whole `UsersPage.test.tsx` alone: PASS, 80/80.
  - Both runs took far longer than an idle run (about 60 s), so the machine was busy. All failures were timeouts in files this slice did not change, except for the shared provider now present on every private page. The failure of the first test in `UsersPage.test.tsx` repeated under load and is not explained; see "Remaining issues".
- Manual browser check: NOT RUN (script below).

### Acceptance criteria status

1. Each of the four writes shows its exact text once after success; create, reset and reactivation show none: PASS (the four dialog test files and the three no-pop-up checks).
2. An unchanged `Izmeni podatke` save still shows its pop-up: PASS ("confirms with the pop-up also a save that changed nothing").
3. A failed write shows no pop-up and its error stays where it is today: PASS (failure tests in the four dialog files).
4. A pop-up disappears after 5 seconds, earlier on ✕, and stays while hovered or while its ✕ has focus: PASS in jsdom (fake-time tests); real pointer hover is NOT VERIFIED (manual steps 4–5).
5. Two quick writes produce two stacked pop-ups, newest on top: PASS for order (stacking test); the visual stack is NOT VERIFIED (manual step 6).
6. Focus is not moved when a pop-up appears; the region has `role="status"`: PASS (tests); the screen reader announcement is NOT VERIFIED (no screen reader test in the script).
7. During `Provera sesije` no pop-up is visible; after sign-out none remains: PASS (app tests for inert and hidden state, and for sign-out); that the opaque check screen covers the pop-up visually is NOT VERIFIED (it follows from z-index 50 over 35).
- Placement (bottom right; full bottom width on a narrow screen) and focus after a real mouse click on ✕ above a dialog: NOT VERIFIED (manual steps 3, 7, 8).

#### Manual test script

Use Edge or Chrome and your own administrator account. The script changes the database, so it starts with a backup and ends with a restore.

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: the terminal shows the prompt again.
2. In File Explorer, open `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`. Create a folder `backup-slice08` and copy `transport-manager.db` into it, plus `transport-manager.db-wal` and `transport-manager.db-shm` if they exist.
   Expected: the copies are in `backup-slice08`.
3. From the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`. From `TransportManager-fe/`, run `npm run dev`. Open `https://localhost:5173/login`, sign in, and open `Korisnici`. Set the window to at least 1280 px wide. If the list has no active account other than yours, click `Novi korisnik`, fill in `Korisničko ime` `probni.korisnik`, `Ime` `Probni`, `Prezime` `Korisnik`, choose `Uloga` `Operator`, and click `Sačuvaj`, then close the one-time password dialog with `Lozinka je kopirana, zatvori`.
   Expected: no green pop-up appears after the create. A row `probni.korisnik` (or another active account) is in the list.
4. On that account's row, click `Izmeni podatke`, change nothing, and click `Sačuvaj`.
   Expected: the panel closes. A green pop-up `Podaci korisnika {username} su sačuvani.` with a check icon and ✕ appears in the bottom-right corner and disappears after about 5 seconds.
5. Repeat step 4. When the pop-up appears, move the mouse over it and keep it there for 10 seconds, then move the mouse away.
   Expected: it stays while the mouse is over it and disappears a few seconds after the mouse leaves (the time that was left, not a new 5 seconds).
6. On the same row, click `Još`, choose `Promeni ulogu`, choose a different role (for example `Posmatrač`), click `Sačuvaj`. Within 5 seconds, click `Izmeni podatke` on the same row and click `Sačuvaj`.
   Expected: two pop-ups are stacked; `Podaci korisnika … su sačuvani.` is on top of `Uloga korisnika … je promenjena.`.
7. On the same row, click `Još`, `Promeni ulogu`, keep the current role, and click `Sačuvaj`.
   Expected: the dialog closes and no pop-up appears.
8. Show a pop-up again (`Izmeni podatke`, `Sačuvaj`). Within 5 seconds, open `Još`, `Promeni ulogu` on the same row, then click `Uloga` in the dialog. With the dialog open, click the pop-up's ✕ with the mouse. Press Tab once.
   Expected: the pop-up stays visible above the dimmed page until the click and closes on it. The dialog stays open, and Tab moves to the next control of the dialog (focus was returned to `Uloga`), not to the browser's address bar or the page behind. Close the dialog with `Otkaži`.
9. On the same row, click `Još`, choose `Deaktiviraj`, and confirm with `Deaktiviraj`.
   Expected: the pop-up `Nalog {username} je deaktiviran.` appears.
10. Press F12, turn on the device toolbar (Ctrl+Shift+M), choose `Responsive` and set the width to 800 × 700. Reactivate the account with `Ponovo aktiviraj` and close the one-time password dialog, then repeat step 4.
    Expected: no pop-up after the reactivation; after the save, the pop-up spans the bottom of the screen with a small margin on each side.
11. Stop `npm run dev` and the backend with Ctrl+C.
    Expected: both terminals show the prompt again.
12. Restore: copy the files from `backup-slice08` back into `TransportManager-be\TransportManager.Api`, replacing the existing ones. Delete any `transport-manager.db-wal` or `transport-manager.db-shm` there that was not in the backup. Then delete the `backup-slice08` folder.
    Expected: the database is as before step 1.

### Scope check

The change stays inside the slice: the shared pop-up mechanism, the user-list texts, and the styles. Approved addition: the focus return after ✕ (decision 2), which needed the small dialog-layer change. Not included: texts for drivers and vehicles, and pop-ups for errors.

### Remaining issues

- The full test suite failed in both runs. The first test of `UsersPage.test.tsx` ("shows every column…") timed out at 5 s in both runs, which both took much longer than an idle run; alone it takes 1.7 s. Under load, the first render of a test file sits close to the default 5 s limit of that `describe`, which has no longer timeout. The slice adds one provider and one empty region to every private page, which may add a little render time. A rerun on an idle machine is needed to tell whether the failure depends on the slice.
- The manual script has not been run, so placement, real hover, the visual stack and the real mouse focus case are NOT VERIFIED.
- When a session warning is shown, the connection notice moves to the bottom of the screen (`.session-warning + .connection-notice`) and can overlap the pop-ups; the notice is above them (z-index 40). This is rare and not covered by the slice.

### Git state

- Branch `claude/ui-restyle-success-pop-ups`, base `master` at `366b3e20060d20b5317013e63aa2b53af456864d`; HEAD is the same commit, and all changes are uncommitted.
- The working tree contains only the changes listed above. No commit, push or merge was done.

### Handoff

Not ready for review-slice: the full frontend test suite failed in both runs (timeouts under load; see "Remaining issues"), and the manual script has not been run. Ready once a full run on an idle machine passes and the manual script is reported.

## Pass 2 - 2026-12-10 - correction (pop-up placement)

### Contract

Dejan's report after the manual script: all 12 steps matched, and an idle full test run passed (33 files, 601/601, 56 s). One finding from step 6: the bottom-right pop-up stack covers the side panel's button row, so `Sačuvaj` in `Izmeni podatke` is hard to click, and hovering the pop-up to reach the button pauses its timer. Decision: bottom centre on a wide screen for all pages and dialogs, with no special rule while a panel is open; the narrow-screen placement was proposed in the preview and approved: full width at the bottom, raised above the side panel's button row while a side panel is open. Also requested: a manual check at 320 px wide with a panel open.

### Drift check

The working tree matched the state Pass 1 reported; no unrecorded change.

### Implemented

- `main.scss`, `.pop-ups`: on a wide screen `left: 50%` with `translateX(-50%)`, `width: max-content` (a centred fixed box would otherwise shrink to half the screen), bottom 20 px, maximum width unchanged. On a narrow screen: left, right and bottom 14 px, no transform. New rule on a narrow screen: `body:has(.dialog--panel) .pop-ups { bottom: 88px }`, above the panel's button row (73 px on a touch screen: border 1, padding 14, buttons 44, padding 14) with a 14 px gap.
- `docs/DESIGN.md`, "Success pop-ups", Placement: the new placement, dated 2026-12-10, with the reason.

### Changed files (this pass)

- `TransportManager-fe/src/styles/main.scss` (pop-up placement)
- `TransportManager-fe/src/styles/popUpStyles.test.ts` (new)
- `docs/DESIGN.md` (Placement bullet)
- this record

### Tests added

`popUpStyles.test.ts` checks the compiled stylesheet, as `panelStyles.test.ts` does, because jsdom computes no layout. It applies the rules to real elements with `element.matches`, so the `:has()` rule is checked by whether a side panel is in the dialog layer (jsdom evaluates `:has()`; confirmed by the passing tests and by mutation 4):
- wide screen, with and without a panel: bottom 20 px, left 50 %, centred by transform, no right offset, maximum width 400 px;
- narrow screen without a panel: left, right and bottom 14 px, no transform;
- narrow screen with a panel: bottom at least the button row plus 14 px.

### Verification performed

- `npx vitest run src/styles/popUpStyles.test.ts`: 3/3 PASS.
- Mutations, each applied to `main.scss` alone and caught by one failing test: centring replaced by `right: 20px`; narrow `transform: none` removed; raised bottom set to 14 px; `:has(.dialog--panel)` removed from the raise rule. `main.scss` was restored from a copy and checked by MD5 (`8D8939BD095AB48FDC729C2753B16417` before and after), then the test was rerun: 3/3.
- `npm run lint`: PASS. `npm run build` (check:api, tsc -b, vite build): PASS.
- `npm test` (full, nothing else running, right after the build): 34 files, 604/604 PASS, 111 s.
- Not repeated: the Pass 1 behavior mutations, because this pass changes only CSS.

### Acceptance criteria status

1. Four texts once each; none after create, reset or reactivation: PASS (unchanged; full suite).
2. An unchanged `Izmeni podatke` save shows its pop-up: PASS (unchanged; manual step 4 of Pass 1).
3. A failed write shows no pop-up; its error stays: PASS (unchanged).
4. 5 seconds, ✕, pause on hover and focus: PASS (tests and Pass 1 manual steps 4–5).
5. Two quick writes stack newest on top: PASS (test and Pass 1 manual step 6); the new placement of the stack is NOT VERIFIED until the script below is run.
6. No focus move, `role="status"`: PASS (tests; Pass 1 manual step 8); the screen reader announcement remains NOT VERIFIED.
7. Hidden during `Provera sesije`, gone after sign-out: PASS (tests).
- Finding "the stack covers the panel's `Sačuvaj`": fixed in CSS and tests; visual placement NOT VERIFIED until the script below is run.

#### Manual test script (placement)

Use Edge or Chrome and your own administrator account. `Sačuvaj` in `Izmeni podatke` writes to the database, so the script starts with a backup and ends with a restore.

1. Stop the backend if it runs (Ctrl+C in its terminal).
   Expected: the terminal shows the prompt again.
2. In File Explorer, open `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`. Create a folder `backup-slice08b` and copy `transport-manager.db` into it, plus `transport-manager.db-wal` and `transport-manager.db-shm` if they exist.
   Expected: the copies are in `backup-slice08b`.
3. From the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`. From `TransportManager-fe/`, run `npm run dev`. Open `https://localhost:5173/login`, sign in, and open `Korisnici`. Press F12, turn on the device toolbar (Ctrl+Shift+M), choose `Responsive` and set 1280 × 800.
   Expected: the user list with at least one active account other than yours (step 3 of Pass 1's script creates one if needed).
4. On that account's row, click `Izmeni podatke`, change nothing, and click `Sačuvaj`.
   Expected: the panel closes; the green pop-up `Podaci korisnika {username} su sačuvani.` appears centred at the bottom of the screen, about 20 px above the bottom edge.
5. Within 5 seconds, click `Izmeni podatke` on the same row again.
   Expected: the panel opens at the right; the pop-up stays at the bottom centre, left of the panel's `Otkaži` and `Sačuvaj`, which are fully visible. Click `Sačuvaj` without moving over the pop-up: the panel closes and a second pop-up stacks on top of the first.
6. Set the size to 861 × 700. Repeat steps 4 and 5.
   Expected: the stack is still centred and ends left of `Otkaži`, with a visible gap between them; `Sačuvaj` can be clicked.
7. Set the size to 390 × 700. Repeat step 4.
   Expected: the pop-up spans the bottom of the screen with about 14 px on the left, right and bottom.
8. Within 5 seconds, click `Izmeni podatke` on the same row again.
   Expected: the panel fills the screen; the pop-up now sits just above the panel's button row (a gap of about 14 px), and `Otkaži` and `Sačuvaj` are fully visible and can be tapped. Click `Otkaži` while the pop-up is still visible: the panel closes and the pop-up moves back down to about 14 px above the bottom edge.
9. Set the size to 320 × 640. Repeat steps 4 and 8, but instead of `Otkaži`, click `Sačuvaj` in the panel.
   Expected: in the panel, `Otkaži` and `Sačuvaj` are side by side on one line; the pop-up sits above that row and covers no part of it; after `Sačuvaj`, the panel closes and two pop-ups are stacked at the bottom.
10. Turn off the device toolbar. Stop `npm run dev` and the backend with Ctrl+C.
    Expected: both terminals show the prompt again.
11. Restore: copy the files from `backup-slice08b` back into `TransportManager-be\TransportManager.Api`, replacing the existing ones. Delete any `transport-manager.db-wal` or `transport-manager.db-shm` there that was not in the backup. Then delete the `backup-slice08b` folder.
    Expected: the database is as before step 1.

### Remaining issues

- The full run took 111 s against Dejan's 56 s idle run; it passed, so no failure needs explaining.
- On a wide screen below about 1280 px, the centred stack can cover the empty left part of the panel's button row and its lowest fields, as accepted in the decision.
- Unchanged from Pass 1: the connection notice can overlap the pop-ups when a session warning is shown.

### Git state

Branch `claude/ui-restyle-success-pop-ups`, base `master` at `366b3e20060d20b5317013e63aa2b53af456864d`; all changes uncommitted. No commit, push or merge was done.

### Handoff

Ready for review-slice once the placement script above is reported as matching. The slice needs a new review after this pass.
