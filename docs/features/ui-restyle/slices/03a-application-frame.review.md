# Slice 03a — Show the application frame: review record

## Review 1 - 2026-11-24 - CHANGES REQUIRED

- Base commit: `8125feca8906fffd0dbed172900a07743b6faf2a` (`master`). HEAD: the same commit. The slice is uncommitted in the working tree.
- Reviewed: implementation record Passes 1 to 4 and the "Manual verification results - 2026-11-24" entry (the final state after Pass 4).

### Verdict

`CHANGES REQUIRED`. The frame works as specified, and the build, the linter, and all 489 tests pass in an isolated copy. One rule from the confirmed design has no permanent test: while the narrow menu is open and the `Provera sesije` screen (the full-screen session check) appears, the layout must leave Tab and Escape alone so that the check screen stays usable. The code does this today. But if this protection were removed, a keyboard user could no longer move between the screen's buttons with Tab, and no existing test would fail. The fix is one test; no product code needs to change.

The real-browser behavior (sticky top bar, hidden `☰` on a wide screen, the backdrop below the top bar, the 320 px fit, and `/lozinka` not scrolling) cannot be checked in jsdom. The user reported all of these manual steps as passed on 2026-11-24. That is user-reported evidence, not reproduced by this review.

### Findings

#### Required

**P2 — Verification gap: no permanent test that the session check screen stays usable over the open narrow menu**

- Requirement: "A visible idle or absolute session warning, or the `Provera sesije` screen, stays usable above the open menu" (slice, "Narrow screen, menu open"; `docs/DESIGN.md`, "Application frame", "Session warnings while the narrow-screen menu is open").
- Location: `TransportManager-fe/src/layouts/AppLayout.tsx`, the menu's keyboard handler, the guard `menuElement.closest("[inert]") !== null`. During the session check the whole layout is inert (`.session-content` gets `inert`), and this guard makes the layout handle no keys.
- Evidence (probe in an isolated copy, removed afterwards): menu opened on `/`, server set offline, the idle deadline passed, so `Provera sesije` appeared with `Pokušaj ponovo` while the menu stayed open. A Tab keydown on `Pokušaj ponovo` was not prevented and focus stayed on the button; Escape left the menu open. The probe passed on the current code.
- Mutation: with the guard removed, the probe failed (`expected true to be false`: Tab was captured and focus was sent into the hidden menu). All 43 existing tests in `src/layouts` still passed. In a real browser, focus cannot move into the inert menu, so Tab would do nothing on the check screen.
- The implementer disclosed this gap in every pass ("No test drives `Provera sesije` with the narrow menu open").
- Smallest correction: add one permanent test to `AppLayout.test.tsx` (the "menu on a narrow screen with the session warning" group already has the fake clock and session server needed): open the menu, let the session check appear, and assert that Tab on its button is not taken over by the layout and that Escape leaves the menu open. Confirm it fails when the guard is removed.

#### Open decisions

None.

#### Optional improvements

None.

### Acceptance criteria

1. Top bar with `☰` and the brand link on `/`, `/lozinka`, `/vozaci`, `/korisnici`; no brand in the side menu — PASS. `AppLayout.tsx` renders `<header class="top-bar">` with the button and `<Brand homeLink />` outside the side menu; the "inside the layout" test runs for all four pages and checks the side menu has no `.brand` and no `TransportManager` text.
2. Brand link to `/`, name `TransportManager – Početna stranica`, opens the home page — PASS. `Brand.tsx` renders a `Link to="/"` with that exact `aria-label` (en dash checked in the source); tests check `href`, the name, and navigation from `/vozaci`.
3. Tab order — PASS for the narrow case (Tab from `☰` lands on the brand link) and for the structure (the top bar's only focusables are `☰` and the brand link). The wide case depends on `☰` being `display: none`, checked in the compiled CSS by `sideMenuStyles.test.ts`. Real rendering: user-reported manual pass.
4. Plain-text brand on the screens without the side menu — PASS. `Brand` without `homeLink` stays a `div`; `ScreensWithoutMenu.test.tsx` now checks `DIV`, no link inside or around it, and no link named `TransportManager` on all four screens.
5. Breadcrumbs (superseded on 2026-11-24: nothing above the title, no breadcrumbs anywhere) — PASS. `pageTrail` and the trail markup are gone; the test checks that the title (or the page head on `/korisnici`) has no element before it, for all four pages.
6. No `TransportManager` line on any page in the layout — PASS. The `eyebrow` lines are removed from `PrivateHomePage.tsx` and `DriversPage.tsx`; the same test checks no `.eyebrow` and no `TransportManager` text inside `main`.
7. Narrow menu: top bar not inert, page inert, `☰` toggles with focus on `☰`, brand link opens `/` and closes, Escape / backdrop / entry close with focus on `☰` — PASS. `inert` is now only on `.app-layout__main`; tests cover each closing path, including the brand link from `/` itself. Real browser: user-reported manual pass.
8. Tab and Shift+Tab cycle only through `☰`, the brand link, the entries, and the user box — PASS. The full-round test on `/korisnici` (a page with its own buttons) checks the exact order both ways.
9. Session warning joins the cycle, no automatic focus move, Escape in it leaves the menu open — PASS for the idle warning (cycle test and Escape test). The `Provera sesije` part of the same rule is implemented but has no permanent test: see the required finding.
10. Backdrop starts below the top bar, which stays visible — PASS for the compiled CSS (`top: 60px` for the narrow menu and backdrop; top bar layer 26 above them, below dialogs at 30; session UI at 40 and 50 stays above it). Real rendering: user-reported manual pass.
11. 320 px fit of `☰` and the whole brand — NOT VERIFIED by this review (no layout in jsdom). The user reported manual step 12 as passed.
12. Existing tests pass, adjusted only for the brand, the trail, and the `TransportManager` line — PASS. 489/489 reproduced. The changed pre-existing tests only drop trail assertions and the side-menu brand check; one test's setup was moved into a shared helper with unchanged assertions.

Added at approval — sticky top bar: PASS for the compiled CSS (`position: sticky`, `top: 0`); real scrolling user-reported.

### Tests and verification

- What the tests prove: the frame's structure, the brand link's target and name, which parts are inert, every way of closing the narrow menu with focus return, the exact Tab cycle with and without the idle warning, and the CSS values for sticky positioning, the hidden `☰`, the offsets below the top bar, the layer order, the content padding, and the `/lozinka` height.
- What they do not prove: real rendering and scrolling (jsdom has no layout), and the session check screen over the open menu (required finding).
- Independently reproduced, in an isolated copy of `TransportManager-fe` in the session scratchpad (with a link to the real `node_modules`), from an upper-case `C:\` path:
  - `npm run build` (including `check:api`): PASS.
  - `npm run lint`: PASS.
  - `npx vitest run`: PASS, 26 files, 489/489, 54.1 s.
  - Probe and one mutation of the inert guard, as described in the finding; the mutated file was restored and its hash matched the working tree.
  - `src/layouts` and `ScreensWithoutMenu.test.tsx`, 10 runs: 47/47 every run, no failures.
- Implementer-reported, not reproduced: mutations M1 to M6 and the Pass 2 to 4 mutations, the full-suite timeout comparison with `master`, and all manual browser checks (reported by the user).
- Required checks not run by this review: the manual browser steps.
- Artifacts: the build in the copy wrote into the copy's own `TransportManager-be/TransportManager.Api/wwwroot/`, not the repository's. The whole copy, including its logs and the probe, was deleted; the `node_modules` link was removed first and the real `node_modules` checked to be intact. Nothing in the repository was changed except this record.

### Scope assessment

The change stays within the slice. Necessary supporting work: moving the focus helper from `Dialog.tsx` to `src/utils/focusables.ts` so the dialog and the layout share it (dialog behavior unchanged, its tests pass), and the top bar padding matching the mockup.

Two additions came from user decisions during the slice, not from the original slice text: removing the breadcrumbs (Pass 2, recorded in `docs/DESIGN.md`, `CONTEXT.md`, the slice file, and slice 10) and fixing the `/lozinka` scroll (Pass 4). The `/lozinka` problem already existed on `master`, but the user asked for it to be fixed here, and the fix only touches `.app-layout .auth-page`, so the screens without the menu are unaffected. Pass 3 restored a rule that Pass 2 had deleted by mistake; the diff against `master` no longer touches `.app-layout__content`.

### Completion-report assessment

- Accurate: the changed-file list matches the diff (including files that Pass 2 returned to their `master` state, `UsersPage.tsx` and `PasswordChangePage.tsx`, and the deleted `Breadcrumbs.tsx`); test descriptions match the test code; the test count 489 and the build and lint results were reproduced; the gap for `Provera sesije` was disclosed in every pass.
- Accurate cause analysis in Pass 3 (the lost rule) and Pass 4 (`min-height: 100vh` plus the top bar and padding).
- Not independently confirmed: the manual results and the implementer's mutation runs.
- No contradicted claims found.

### Handoff

Return to implementation with one correction: add a permanent test in `TransportManager-fe/src/layouts/AppLayout.test.tsx` showing that, with the narrow menu open, the `Provera sesije` screen keeps Tab (not taken over by the layout) and Escape (menu stays open), and confirm the test fails when the inert guard in the menu's keyboard handler is removed. No product code change is needed. Then request a new review.

## Review 2 - 2026-11-24 - ACCEPT

- Base commit: `8125feca8906fffd0dbed172900a07743b6faf2a` (`master`). HEAD: the same commit. The slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 5 (the correction for Review 1), on top of the state Review 1 examined (Passes 1 to 4 and the manual results of 2026-11-24).

### Verdict

`ACCEPT`. The one required finding of Review 1 is fixed: a permanent test now shows that, while the narrow menu is open and the `Provera sesije` screen (the full-screen session check) appears, the layout leaves Tab and Escape to that screen. This review removed the protecting guard itself, and exactly the new test failed. No app code changed in Pass 5. Build, lint, and all 490 tests pass in an isolated copy.

The real-browser behavior (sticky top bar, hidden `☰` on a wide screen, the backdrop below the top bar, the 320 px fit, `/lozinka` not scrolling) cannot be checked in jsdom. The user reported all those manual steps as passed on 2026-11-24; this review did not reproduce them.

### Findings

#### Required

None.

#### Open decisions

None.

#### Optional improvements

None.

### Acceptance criteria

1. Top bar with `☰` and the brand link on all four pages, no brand in the side menu — PASS (unchanged since Review 1).
2. Brand link to `/`, exact accessible name, opens the home page — PASS (unchanged).
3. Tab order, narrow and wide — PASS for the narrow case and the structure; wide-screen rendering user-reported (unchanged).
4. Plain-text brand on the screens without the side menu — PASS (unchanged).
5. Breadcrumbs, superseded on 2026-11-24: nothing above the title, no breadcrumbs anywhere — PASS (unchanged).
6. No `TransportManager` line on any page in the layout — PASS (unchanged).
7. Narrow menu: top bar usable, page inert, every closing path returns focus to `☰` — PASS (unchanged); real browser user-reported.
8. Tab and Shift+Tab cycle only through the top bar, entries, and user box — PASS (unchanged).
9. Session warning or `Provera sesije` stays usable above the open menu — PASS. The idle warning is covered by the existing cycle and Escape tests. `Provera sesije` is now covered by "leaves Tab and Escape to the session check screen while the layout is inert" in `TransportManager-fe/src/layouts/AppLayout.test.tsx`: it opens the menu, lets the idle deadline pass with the server offline, checks that the menu is inside an inert element, that Tab and Shift+Tab on `Pokušaj ponovo` are not prevented and leave focus outside the menu, and that Escape keeps both the menu and the check screen.
10. Backdrop below the top bar — PASS for the compiled CSS; rendering user-reported (unchanged).
11. 320 px fit — NOT VERIFIED by this review (no layout in jsdom); user-reported as passed.
12. Existing tests pass, adjusted only for the brand, trail, and `TransportManager` line — PASS, 490/490 reproduced. Pass 5 changed no existing test.

Added at approval — sticky top bar: PASS for the compiled CSS; real scrolling user-reported.

### Tests and verification

- What the new test proves: with the layout inert, its keyboard handler does not take Tab or Shift+Tab, and focus does not move into the hidden menu. The guard `menuElement.closest("[inert]") !== null` in `AppLayout.tsx` is now protected.
- What it does not prove: the Escape assertion would also pass without the guard, because the handler only closes the menu when focus is in the top bar, the menu, or nowhere, and focus is on `Pokušaj ponovo`. It still checks the required outcome (the menu stays open), so this is not a gap. Real browser Tab behavior on the check screen stays user-reported.
- Only `AppLayout.test.tsx` changed after Review 1: every other slice file is older than the Review 1 record (file times), and the test diff adds only this test and the `fireEvent` import.
- Independently reproduced, in an isolated copy of `TransportManager-fe` in the session scratchpad (with a junction to the real `node_modules` and a copy of the backend OpenAPI document), from an upper-case `C:\` path:
  - the new test alone: PASS;
  - mutation, guard removed from `AppLayout.tsx`: `src/layouts` 1 failed / 43 passed, the failing test being the new one (`expected false to be true`); the file was restored and its hash matched the original;
  - `npx vitest run`: PASS, 26 files, 490/490, 105.8 s;
  - `npm run build` (including `check:api`): PASS;
  - `npm run lint`: PASS;
  - `src/layouts`, 10 runs: 44/44 every run, no failures.
- Implementer-reported, not reproduced: the Pass 5 first full run with one timeout in `UsersPage.test.tsx` (the known load-dependent timeouts), earlier mutations, and all manual browser checks.
- Required checks not run by this review: the manual browser steps.
- Artifacts: the build wrote into the copy's own `wwwroot/`, not the repository's. The copy was deleted after removing the junction first; the real `node_modules` is intact. Nothing in the repository was changed except this record.

### Scope assessment

Pass 5 stayed within the correction Review 1 asked for: one test and one import, no app code. The slice as a whole is as assessed in Review 1: within scope, with the breadcrumb removal and the `/lozinka` scroll fix as user decisions made during the slice.

### Completion-report assessment

- Accurate: the changed-file list (one test file and the record), the test description, the mutation result, the 490 test count, build and lint, and the Git state.
- Not independently confirmed: the first full run's timeout and the manual results.
- No contradicted claims found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 03a, Review 2

Paths that belong to the slice:

```
CONTEXT.md
TransportManager-fe/src/components/Brand.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/layouts/AppLayout.tsx
TransportManager-fe/src/layouts/menuEntries.ts
TransportManager-fe/src/layouts/sideMenuStyles.test.ts
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/PrivateHomePage.tsx
TransportManager-fe/src/routes/ScreensWithoutMenu.test.tsx
TransportManager-fe/src/styles/_layout.scss
TransportManager-fe/src/utils/focusables.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/03a-application-frame.md
docs/features/ui-restyle/slices/03a-application-frame.implementation.md
docs/features/ui-restyle/slices/03a-application-frame.review.md
docs/features/ui-restyle/slices/10-driver-list-in-new-look.md
```

Not to include: the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` and the ignored `TransportManager-be/TransportManager.Api/openapi/` folder (both Git-ignored, so they will not be staged). Nothing unexpected was found in the working tree.

Suggested commit message:

```
feat(ui-restyle): show the application frame with the brand in the top bar

- Full-width sticky top bar with the menu button and the brand, which is
  now a link to the home page; the side menu no longer shows the brand.
- No breadcrumbs and no TransportManager line above page titles.
- Narrow menu opens below the top bar; only the page is inert, the menu
  button toggles, and Tab cycles through the top bar, menu, and session
  warnings.
- /lozinka fits below the top bar without scrolling.
- Focus helper shared by the dialog and the layout.
```
