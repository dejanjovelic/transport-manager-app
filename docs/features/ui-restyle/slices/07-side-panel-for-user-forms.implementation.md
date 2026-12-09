# Slice 07 — Open the user create and edit forms as a side panel: implementation record

## Pass 1 - 2026-12-09 - initial

### Implemented

Slice ui-restyle 07, "Open the user create and edit forms as a side panel". `Novi korisnik` and `Izmeni podatke` on `/korisnici` now open as the mockup's panel at the right edge of the screen:

- The panel is a variant of the shared `Dialog` component (`variant="panel"`), so it uses the same focus trap, inert page, session-UI companions, and Escape handling as the centred dialogs. Centred dialogs are unchanged and have no ✕.
- Layout: about 440 px wide (`min(100%, 440px)`), as tall as the screen, full width at 860 px or less. The header holds the title and a ✕ button; the body below it scrolls; the form's `Otkaži` and `Sačuvaj` stay at the bottom (sticky footer). The panel slides in over 0.25 s, with no animation when the system asks for reduced motion, and closes instantly.
- The ✕ has the accessible name `Zatvori`, a decorative `X` icon hidden from screen readers, and no hover title. It calls the same handler as Escape, which both forms set to their `Otkaži` action, and it is `disabled` when there is no handler, which in both forms is exactly while a save is waiting. Its size is 44 × 44 px on touch screens (`any-pointer: coarse`), otherwise the shared 34 px icon-button size.
- Initial focus: the panel focuses the first control of its body, never the ✕, or the panel itself while the body has no controls. That focus uses `preventScroll`, because the panel starts off-screen during the slide-in. The same rule is the fallback when a session warning closes before any panel control had focus.
  - `Novi korisnik` opens with focus in `Korisničko ime`.
  - `Izmeni podatke` opens in its loading state with focus on the panel itself; when the form first appears, focus moves once to `Ime` (now with `preventScroll`, by focusing the field directly, because react-hook-form's `setFocus` cannot pass that option). A reload after a version conflict does not move focus, as before.
- A click on the dimmed area does not close the panel. Closing discards typed input without asking. Both forms no longer show their `user-plus` / `user-pen` icon circles, as `docs/DESIGN.md` ("Centred dialogs", icons of the other dialogs) says they keep them only until they become the side panel. Fields, titles, validation, messages, and outcomes (including the one-time password dialog after create) are unchanged.

### Decisions

No material decisions were open when the preview was shown.

- Review of the preview (2026-12-09): the user asked for an explicit initial-focus rule (first field in `Novi korisnik`, the panel itself while `Izmeni podatke` loads), `preventScroll` on the initial focus with a manual no-jump check, and a list of every adjusted existing test. All three are done.
- One clarification asked and answered on 2026-12-09: whether `Izmeni podatke` should still move focus to `Ime` when the form appears (today's behaviour, option A) or leave focus on the panel (option B). Recommendation A; the user chose A (focus on the panel while loading, one move to `Ime` when the form first appears, no move after a 409 reload). This keeps existing behaviour, so no design-record update was needed.
- Approved behaviour choices (no source document specifies them): first field rather than ✕ gets initial focus; ✕ also works while `Izmeni podatke` is loading or after its load failed (as Escape does); slide-in only, no slide-out animation; no hover title on ✕.

### Changed files

- `TransportManager-fe/src/components/Dialog.tsx`: new `variant` prop (`centred` default, `panel`); the panel's header with the title and the ✕ (`Zatvori`), its scrolling body, its initial-focus rule with `preventScroll`, and the panel's backdrop class.
- `TransportManager-fe/src/components/CreateUserDialog.tsx`: uses `variant="panel"`; the `user-plus` icon removed.
- `TransportManager-fe/src/components/EditUserProfileDialog.tsx`: uses `variant="panel"`; the `user-pen` icon removed; the one focus move to `Ime` after the first load uses `focus({ preventScroll: true })` on the field instead of `setFocus`.
- `TransportManager-fe/src/styles/main.scss`: panel styles (backdrop alignment, width, height, header, ✕ and its 44 px touch size, scrolling body, sticky footer, slide-in animation, reduced-motion rule, narrow-screen full width through the shared `narrow` mixin).
- Tests: `TransportManager-fe/src/components/Dialog.test.tsx`, `TransportManager-fe/src/components/CreateUserDialog.test.tsx`, `TransportManager-fe/src/components/EditUserProfileDialog.test.tsx`, `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx`, and the new `TransportManager-fe/src/styles/panelStyles.test.ts`.
- This record: `docs/features/ui-restyle/slices/07-side-panel-for-user-forms.implementation.md`.
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` (overwritten by `npm run build`).

### Tests added or changed

New tests:

- `Dialog.test.tsx`, "side panel" (8 tests): a modal dialog named by its title, with the ✕ `Zatvori` in its header (icon hidden from screen readers), no icon circle even when an icon is passed, and the body holding the content; the first body control gets focus, not the ✕, and that focus call uses `{ preventScroll: true }`; with no body controls the panel itself gets focus; Tab from the last control reaches the ✕, then the first field, and Shift+Tab from the first field reaches the ✕; ✕ and Escape close and focus returns to the opener with the page no longer inert; a click on the dimmed area does not close it and the page behind stays inert; without a close handler the ✕ is `disabled` and ✕ and Escape do nothing; a centred dialog has no ✕ and no panel class.
- `CreateUserDialog.test.tsx`: opens as the panel without an icon, with focus in `Korisničko ime` and not on the ✕; ✕ closes, returns focus to `Novi korisnik`, and a reopened panel has empty fields.
- `EditUserProfileDialog.test.tsx`: opens as the panel without an icon, showing the loading text with focus on the panel itself and not on the ✕; when the form appears, focus moves to `Ime` with exactly one focus call on it, using `{ preventScroll: true }`; ✕ closes and discards typed input (a reopened panel shows the saved `Marko`); ✕ closes while the account is still loading.
- `panelStyles.test.ts` (4 tests, on the compiled CSS): width `min(100%, 440px)`, height `100%`, right alignment; full width in the 860 px media query; ✕ at least 44 × 44 px under `any-pointer: coarse`; scrolling body with a sticky footer at the bottom.

Existing tests adjusted (only for the panel's structure):

- `CreateUserDialog.test.tsx`, "shows the user-plus icon circle above the title, hidden from screen readers": replaced by the panel test above, because the panel has no icon circle by design.
- `EditUserProfileDialog.test.tsx`, "shows the user-pen icon circle above the title, hidden from screen readers": replaced by the panel test above, for the same reason.
- `CreateUserDialog.test.tsx` and `EditUserProfileDialog.test.tsx`, "cannot be closed while a save is in flight": additionally check that the ✕ is `disabled` and that a click on it does nothing during the pending save.
- `DialogSessionInteraction.test.tsx`, "cycles Tab through the dialog and a visible warning's controls, and wraps within the dialog without one": for the create and edit forms the cycle's first control is now the ✕, so Tab from `Sačuvaj` and from `Nastavi sesiju` reaches the ✕, not the first field. The test's control list already follows page order; an explicit check that the first control is `Zatvori` was added for these two forms.
- `DialogSessionInteraction.test.tsx`, "returns focus to the dialog control that last had it when Nastavi sesiju is clicked": the test used the dialog's first control as "the field", which in the panel is now the ✕; it now uses the first input or select, falling back to the first control for the one-time password dialog, which has no field.

No other existing test needed a change.

### Verification performed

All on the final state of the code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter, as Vitest reports `C:/Projekti/...`).

- `npx vitest run src/components/Dialog.test.tsx`: PASS, 17 tests.
- `npx vitest run src/styles/panelStyles.test.ts src/components/CreateUserDialog.test.tsx src/components/EditUserProfileDialog.test.tsx`: PASS, 46 tests in 3 files.
- `npx vitest run src/components/DialogSessionInteraction.test.tsx`, three times: PASS each time, 32 tests, about 16 s each.
- `npm run lint`: PASS, no findings.
- `npm run build` (includes `check:api` and `tsc -b`): PASS, no warnings. Overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`.
- `npm test`: PASS, 576 tests in 31 files, 66 s on an idle machine.
- Backend build and tests: NOT APPLICABLE, no backend change.
- Manual test script below: NOT RUN yet (needs a real browser).

### Acceptance criteria status

1. `Novi korisnik` and `Izmeni podatke` open the panel from the right; on a narrow screen it fills the screen: PASS for structure and CSS rules (form tests, `panelStyles.test.ts`); NOT VERIFIED for real rendering (manual steps 3–11).
2. Focus moves into the panel, Tab stays within the panel and a visible session warning, and the page behind is inert: PASS (`Dialog.test.tsx` side panel tests; form tests for initial focus; `DialogSessionInteraction.test.tsx` for both forms).
3. ✕ (`Zatvori`), `Otkaži`, and Escape close the panel and discard input; during a pending save all three do nothing and ✕ and `Otkaži` are `disabled`: PASS (`Dialog.test.tsx`; form tests, including "cannot be closed while a save is in flight").
4. A click on the dimmed area does not close the panel: PASS (`Dialog.test.tsx`); NOT VERIFIED in a real browser (manual step 6).
5. The panel is hidden during `Provera sesije` and the session warnings work above it: PASS (`DialogSessionInteraction.test.tsx`, create and edit kinds).
6. The ✕ tap area is at least 44 × 44 px on touch screens: PASS for the CSS rule (`panelStyles.test.ts`); NOT VERIFIED in a browser (manual step 10).
7. All existing create and edit dialog tests pass, adjusted only for the panel's structure: PASS (full run; adjustments listed above).

#### Manual test script

The script saves nothing, so the database is not changed and no backup is needed. Use Edge or Chrome.

1. Start the backend: `dotnet run --project TransportManager-be/TransportManager.Api` from the repository root. In another terminal, from `TransportManager-fe/`, run `npm run dev`. Open `https://localhost:5173/login` and sign in as an administrator.
   Expected: the home page `Dobro došli, …` in the shared layout.
2. Open DevTools (F12), turn on the device toolbar (Ctrl+Shift+M), choose `Responsive`, and set the size to 1280 × 800. Click `Korisnici` in the side menu.
   Expected: the user list is shown as a table.
3. Click `Novi korisnik`.
   Expected: a dimmed layer covers the whole screen, top bar included. A white panel about 440 px wide slides in from the right edge over about a quarter of a second and fills the full height. The page behind does not scroll or shift, and the panel does not jump while sliding in or when the cursor appears. The header shows `Novi korisnik` on the left and a small ✕ on the right. No icon circle is shown. The cursor is in `Korisničko ime`.
4. Press Shift+Tab once.
   Expected: the ✕ shows a focus ring.
5. Shrink the browser window's height, or set the device toolbar size to 1280 × 500.
   Expected: the fields scroll inside the panel. `Otkaži` and `Sačuvaj` stay visible at the bottom on a light grey strip with a line above it. The header stays at the top.
6. Type `test` in `Korisničko ime`, then click the dimmed area to the left of the panel.
   Expected: the panel stays open and the text is still there.
7. Click the ✕.
   Expected: the panel closes at once, with no slide-out, and focus is on `Novi korisnik`. Click `Novi korisnik` again: `Korisničko ime` is empty. Close it with Escape.
8. Set the device toolbar size back to 1280 × 800 and scroll the page down a little if the list is long enough. Click `Izmeni podatke` on your own row.
   Expected: the panel slides in with the title `Izmena podataka korisnika`, without any jump of the page or the panel. After the data loads, the cursor is in `Ime` and the panel has not shifted. No icon circle is shown.
9. Click `Otkaži`.
   Expected: the panel closes and focus is on that row's `Izmeni podatke`.
10. In the device toolbar, choose the device `iPhone 12 Pro` (390 × 844; this turns on touch emulation). Reload the page (F5) and click `Novi korisnik`.
    Expected: the panel slides in and fills the whole width and height of the screen. In the Elements panel, select the ✕ button (`button.dialog__close`). Its Computed `width` and `height` are both `44px`.
11. Close the panel with the ✕, then click `Izmeni podatke` on your own row (scroll the table sideways if needed).
    Expected: the full-screen panel slides in without a jump; after loading, the cursor is in `Ime`. Close it with the ✕.
12. In DevTools, open the Rendering tab (Ctrl+Shift+P, type `Show Rendering`), set `Emulate CSS media feature prefers-reduced-motion` to `reduce`, and click `Novi korisnik`.
    Expected: the panel appears at once, without sliding. Close it, and set the emulation back to `No emulation`.
13. Stop `npm run dev` and the backend with Ctrl+C in their terminals.

### Scope check

The change stays inside the slice: the shared dialog's panel variant, the two user forms, their styles, and tests. Not done, as agreed: other dialogs (stay centred), confirmation before discarding input, vehicle and driver forms, the mockup's subtitle above the title, the mockup's two-column first-name and last-name layout. No backend or API change.

### Remaining issues

- The manual test script has not been run, so real rendering of the slide-in, the sticky footer, the phone width, and the 44 px tap area is NOT VERIFIED until the user reports back.
- The sticky footer's spacing uses the CSS `:has()` selector (for the space between the last field and the buttons). Current Edge, Chrome, Firefox, and Safari support it. In an older browser only that 20 px gap is missing; layout and behaviour are otherwise unaffected.

### Git state

- Working branch: `claude/ui-restyle-side-panel-user-forms`, created from `master` at `b7ca1bd51dae3892349ba214cd237cb64a4cc147`. HEAD is the same commit; all changes are uncommitted.
- The working tree contains only the slice changes listed above. No unrelated changes.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser parts of acceptance criteria 1, 4, and 6 wait on the manual test script above.

## Pass 2 - 2026-12-09 - correction

### Implemented

A correction pass for the defects the user found in the Pass 1 manual test (Chrome, development server), plus one approved scope change:

1. **Focus return after a dialog closes (all dialogs; approved scope change).** After ✕, Escape, or `Otkaži`, focus went to `<body>` instead of the opener, in the panel and in centred dialogs (for example `Još` → `Resetuj lozinku` → Escape). Cause, confirmed by a failing test: `main.tsx` renders the app in `StrictMode`, which in development runs each effect twice (mount, cleanup, mount). `Dialog`'s mount effect read the opener from `document.activeElement` on each run. On the second run, focus was already on the dialog's first control, so that control became the opener; on close it no longer existed and no other dialog was open, so focus stayed on `<body>`. Fix: the opener is kept in a ref and recorded on the first run only; refs survive StrictMode's second run.
   - Production build: not affected. StrictMode's double effects run only in development, and the user checked the Pass 1 production build served by the backend at `https://localhost:7155` (`Novi korisnik`, then Escape): focus returned to `Novi korisnik`.
2. **White strip below the panel's buttons at the end of scrolling.** The rule that adds 20 px below content without buttons (for example the loading text) also matched the form, because the form is the last element of the panel body. Fix: the rule excludes the form (`> :last-child:not(form, .dialog-actions)`).
3. **✕ was 34 × 44 px on touch screens.** The shared `button.icon-button { width: 34px }` is more specific than the touch rule `.dialog__close`, so it won for the width. Fix: the touch rule is `button.dialog__close`, as specific as `button.icon-button` and later in the file.

### Decisions

- Scope change approved by the user on 2026-12-09: fix the focus return in `Dialog.tsx` in this slice, for every dialog, with a test that fails without the fix. Done; it affects centred dialogs too.
- No material decision was open. No design-record update: the fixes restore behaviour the design already requires (focus returns to the opener when a dialog closes; the panel's buttons are fixed at the bottom; a 44 × 44 px tap area).

### Changed files

- `TransportManager-fe/src/components/Dialog.tsx`: the opener is recorded once, in a ref (defect 1).
- `TransportManager-fe/src/styles/main.scss`: the touch rule's selector is `button.dialog__close` (defect 3); the space rule in the panel body excludes the form (defect 2).
- `TransportManager-fe/src/components/Dialog.test.tsx`: new "focus return under StrictMode" tests.
- `TransportManager-fe/src/styles/panelStyles.test.ts`: the touch-size test now also checks that the touch rule is at least as specific as `button.icon-button` and comes after it; new test that no bottom-margin rule matches the form in the panel body, while the loading text still gets one.
- This record (Pass 2 entry appended).
- Generated, ignored by Git: `TransportManager-be/TransportManager.Api/wwwroot/` (overwritten by `npm run build`).

### Tests added or changed

- `Dialog.test.tsx`, "focus return under StrictMode" (3 new tests, each rendered inside `<StrictMode>`): focus returns to the opener after Escape in a centred dialog; after a button inside a centred dialog closes it; after the panel's ✕ and after Escape in the panel. Before the fix all three failed with focus on `<body>`; after it they pass.
- `panelStyles.test.ts`: "gives the ✕ a tap area of at least 44 × 44 px on touch screens, overriding the icon-button size" (changed) and "adds no space below the form, so its buttons end at the bottom edge of the panel" (new). With the two old selectors temporarily restored, both failed (2 failed, 3 passed); with the fixed selectors both pass. The SCSS file was restored to the fixed version, and every check below ran after that.

### Verification performed

All on the final state of the code, in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe`.

- `npx vitest run src/components/Dialog.test.tsx -t "StrictMode"` before the fix: 3 failed (expected; focus on `<body>`).
- `npx vitest run src/components/Dialog.test.tsx` after the fix: PASS, 20 tests.
- `npx vitest run src/styles/panelStyles.test.ts`: PASS, 5 tests; with the old selectors: 2 failed (expected), as described above.
- `npx vitest run src/components/DialogSessionInteraction.test.tsx`, three times: PASS each time, 32 tests, 16–18 s.
- `npm run lint`: PASS.
- `npm run build`: PASS.
- `npm test`: PASS, 580 tests in 31 files, about 64 s (Pass 1: 576; plus the 3 StrictMode tests and 1 CSS test).
- One run of the CSS test from the lower-case `c:\` path failed with "Vitest failed to find the current suite" before any test ran, the known environment problem in `AGENTS.md`; rerun from `C:\` passed. Not a test failure.
- Not repeated from Pass 1: nothing; all automated checks ran again.
- Manual script below: NOT RUN yet.

### Acceptance criteria status

1. Panel from the right, full screen on a narrow screen: PASS for structure and CSS rules (tests). In the browser, Pass 1 steps 3, 10, and 11 matched; the footer defect is fixed and re-checked in manual step 2 below (NOT VERIFIED until run).
2. Focus moves into the panel, Tab stays within the panel and a visible session warning, the page behind is inert: PASS (tests; Pass 1 manual steps 3, 4, 8 matched). Focus return on close is fixed and covered by the StrictMode tests; manual steps 4–7 below (NOT VERIFIED until run).
3. ✕, `Otkaži`, and Escape close and discard input; during a pending save all three do nothing and ✕ and `Otkaži` are `disabled`: PASS (tests).
4. A click on the dimmed area does not close the panel: PASS (tests; Pass 1 manual step 6 matched).
5. Hidden during `Provera sesije`, session warnings work above it: PASS (tests).
6. ✕ tap area at least 44 × 44 px on touch screens: PASS for the CSS cascade (test); NOT VERIFIED in the browser until manual step 3 below.
7. Existing create and edit dialog tests pass, adjusted only for the panel's structure: PASS (full run; no further adjustment in this pass).

Defects: 1 (focus return) fixed, test PASS, manual NOT VERIFIED; 2 (white strip) fixed, test PASS, manual NOT VERIFIED; 3 (✕ width) fixed, test PASS, manual NOT VERIFIED.

#### Manual test script (only the steps the fixes affect)

Nothing is saved, so no database backup is needed. Use Chrome with the development server, where StrictMode is active and the focus defect appeared.

1. Start the backend (`dotnet run --project TransportManager-be/TransportManager.Api` from the repository root) and, from `TransportManager-fe/`, `npm run dev`. Open `https://localhost:5173/login`, sign in as an administrator, and open `Korisnici`. If the dev server was already running, reload the page (F5) so the new code is loaded. In DevTools, open the Console, click the eye icon (`Create live expression`), and enter `document.activeElement`.
   Expected: the user list; the live expression shows an element.
2. Turn on the device toolbar (Ctrl+Shift+M), choose `Responsive`, set 1280 × 500, click `Novi korisnik`, and scroll the panel's fields to the very end.
   Expected: the grey strip with `Otkaži` and `Sačuvaj` reaches the bottom edge of the panel; no white strip shows below it. Close the panel with Escape.
3. Choose the device `iPhone 12 Pro`, reload (F5), click `Novi korisnik`, and scroll the fields to the end.
   Expected: no white strip below the grey button strip. In the Elements panel, select the ✕ (`button.dialog__close`): Computed `width` and `height` are both `44px`. Close the panel with the ✕.
4. Choose `Responsive` 1280 × 800 again, click `Novi korisnik`, then click the ✕ with the mouse.
   Expected: the panel closes; the live expression shows `button` with the text `Novi korisnik`.
5. Click `Novi korisnik`, press Escape.
   Expected: the live expression shows the `Novi korisnik` button. Repeat with `Otkaži`: same result.
6. Click `Izmeni podatke` on your own row, wait for the form, press Escape.
   Expected: the live expression shows that row's `Izmeni podatke` button.
7. On another account's row, click `Još`, choose `Resetuj lozinku`, and press Escape in the dialog.
   Expected: the dialog closes; the live expression shows that row's `Još` button.
8. Stop `npm run dev` and the backend with Ctrl+C.

### Scope check

Only the three reported defects, the focus-return fix covering every dialog as an approved scope change. No other change.

### Remaining issues

- The manual script above has not been run, so defects 1–3 are NOT VERIFIED in a real browser.
- Unchanged from Pass 1: the 20 px gap before the buttons uses `:has()`, missing only that gap in older browsers.

### Git state

- Branch `claude/ui-restyle-side-panel-user-forms`, base `master` at `b7ca1bd51dae3892349ba214cd237cb64a4cc147`; HEAD is the same commit; all changes uncommitted.
- Drift check before the first edit: the working tree matched Pass 1's reported files; no unrecorded changes.
- The working tree contains only the slice changes from Pass 1 and Pass 2. No commit, push, or merge was done.

### Handoff

Ready for review-slice after the manual script; the slice needs a new review after this pass.
