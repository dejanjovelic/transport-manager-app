# Slice 01 — Show every normal-session page in the shared layout with the side menu: review

## Review 1 - 2026-11-22 - CHANGES REQUIRED

- Base commit: `9ed7888f76b4c0d2fafe6637dafe4471e5cfda51` (`master`). HEAD: the same commit; every slice change is uncommitted in the working tree.
- Reviewed: implementation record Pass 1 and Pass 2 (correction), including the user's manual verification result of 2026-11-22.

### Verdict

CHANGES REQUIRED.

The layout, menu, user box, home page, font, icons, and breakpoint are implemented as the slice requires, and the user's manual browser runs cover what the automated tests cannot see. Two findings remain:

- The full frontend test suite is not reliably green on this branch. The test that proves an Operator typing `/korisnici` is sent to `/` fails intermittently. It never failed on the base commit.
- Escape does not close the open narrow menu after the user has clicked a part of the menu that cannot receive focus, such as their own name.

Limitation even after the fixes: the CSS that hides the menu at 860 px or less, the 16 px field text, and the rendered font can only be checked in a real browser. The user's manual runs reported them as passing; this review did not repeat them.

### Findings

#### Required

**1. P2 Verification gap — the full test suite fails intermittently, and the failing test covers an acceptance criterion**

- Requirement: the slice's verification requires `npm test` to pass. The criterion "an `Operator` who types `/korisnici` is still sent to `/`" relies on the test `UsersPage.test.tsx` › "sends a normal Operator session to the home page without a message".
- Evidence (independently reproduced):
  - Branch, 3 full runs in an isolated copy: 1 failed. The message: `Unable to find an element with the text: Dobro došli, Petar.` after 1310 ms. At that moment the address was still `/korisnici`: the layout was drawn with the trail `Administracija › Korisnici` and an empty content area, so the redirect had not yet happened within the 1-second wait.
  - Base commit, 3 full runs on an export of `9ed7888`: 3 passed. The implementer's 5 base runs also all passed.
  - The implementer reported the same failure in 4 of about 13 branch runs across both passes.
  - Running `UsersPage.test.tsx` alone: 18.6 s on the branch against 8.8 s on the base. The redirect test took 393 ms against 122 ms. Full-suite time was 47–62 s on the branch against 34–37 s on the base.
- Why it matters: a red test run, which happens in roughly one run of three, hides real failures, and the wait being exceeded is attributable to this slice (the branch roughly doubles the time of test files that render the app).
- Cause: not proven. Importing `lucide-react` costs about 0.1 s in Node, so the icon package alone does not explain the slowdown.
- Smallest correction: make the full suite pass reliably on the branch. Either find and remove the extra per-render cost the slice adds in tests, or raise the shared wait limit (`asyncUtilTimeout`) in the test setup. The second is a change to the shared test setup, which the implementation record already names as the user's decision.

**2. P3 Defect — Escape does not close the narrow menu when focus is outside the menu's focusable items**

- Requirement: "A tap on the backdrop, Escape, or choosing an entry closes it" (slice, "Layout and side menu").
- Location: `TransportManager-fe/src/layouts/AppLayout.tsx`, the `onKeyDown={onMenuKeyDown}` on the `<aside>`. The handler only receives keys while focus is inside the menu element.
- Scenario: on a narrow screen, open the menu with the menu button, click the user's name `Petar Petrović` (plain text), press Escape.
  - Expected: the menu closes and focus returns to the menu button.
  - Actual: focus has moved to the page body, the key never reaches the menu, and the menu stays open.
  - Confirmed with a temporary test in an isolated copy, using Testing Library's user-event, which mirrors the browser's focus rule: a click on plain text moves focus to the page body. The test was deleted afterwards. Not confirmed in a real browser.
- For comparison, the shared `Dialog` component listens for Escape on the whole document (`src/components/Dialog.tsx`).
- Smallest correction: Escape closes the open narrow menu wherever focus is on the page. Keep the confirmed rule that Escape pressed inside a session warning does nothing (`docs/DESIGN.md`, dialog rules). Add a test for this scenario.

#### Open decisions

- The open narrow menu stays open when the page changes without a menu entry, for example with the browser's Back button. The new page is then inert (cannot be clicked or scrolled) until the menu is closed. This was seen in the code, not run. The documents do not define it. Decision needed: should any change of page close the menu?

#### Optional improvements

None.

### Acceptance criteria

| Criterion | Status | Evidence | Limitation |
|---|---|---|---|
| `/`, `/lozinka`, `/vozaci`, `/korisnici` in the layout; sign-in, `/promena-lozinke`, start-up screens not | PASS | `App.tsx` nests the four routes in `AppLayout` inside `NormalSessionRoute`; the start-up screens render before it. Layout tests for each page, `/login`, and `/promena-lozinke`. | — |
| Administrator sees three entries; Operator and Viewer two, no `Administracija` | PASS | `menuEntries.ts` filter. Tests per role. A mutation that ignores the role made both Operator and Viewer tests fail. | — |
| Current entry highlighted; every entry navigates | PASS | `NavLink` with `aria-current`. Highlight and navigation tests. | — |
| User box: full name, role label; `Promeni lozinku` opens `/lozinka`; `Odjavi se` as today | PASS | `AppLayout.tsx` user box, `SignOutButton` behavior unchanged apart from its look. Layout tests; the existing sign-out tests in `App.test.tsx` and `SessionLoss.test.tsx` now use the menu button and pass. | — |
| Home page without the three links and sign-out; keeps heading and access message | PASS | `PrivateHomePage.tsx` diff. Home-page tests check no link and no button inside the page. | — |
| At 860 px or less: opens from the button; closes on backdrop, Escape, entry; focus returns | FAIL | Backdrop and entry: tests, plus a mutation that removes the focus return made all three close tests fail. Escape fails after a click on a non-focusable part of the menu (finding 2). | The narrow CSS is visible only in a real browser; the user reported the Pass 2 manual steps as passing. |
| No external font, icon, or script; Serbian letters in Inter | PASS | Isolated build: `index.html` loads only `/assets/`; fonts are `/assets/inter-*.woff2`; the only URLs in the bundle are XML namespaces and React and React Router error-text links. Icons are imported by name, with no `DynamicIcon` or `import *`. | The rendering of Serbian letters in Inter was checked only by the user's manual run. |
| Breakpoint test fails when the values differ | PASS | `narrowLayout.test.ts` parses `$narrow-layout-max` in `_breakpoints.scss`. Mutation reported by the implementer; the logic was read and is sound. | — |
| Narrow layout: every input, select, textarea at least 16 px | PASS | One shared rule in `main.scss` sets 16 px inside the narrow media query; no other rule sets a font size on fields. No checkbox or radio inputs exist. | jsdom applies no media queries; the user reported the real-browser check as passing. |
| Route guards and API still enforce access; Operator on `/korisnici` sent to `/` | NOT VERIFIED | Guard unchanged and nested correctly. The covering test fails intermittently in the full suite (finding 1). | — |

### Tests and verification

- What the tests prove: menu entries per role, highlight, navigation, user box, sign-out from the menu, the home page without links, the narrow menu's open and close behavior and focus return in jsdom, the open-menu visibility rule in the compiled CSS, and the breakpoint equality.
- What they do not prove: Escape after focus has left the menu's items; the narrow-screen CSS and real font rendering, which need a real browser; the menu closing when the window becomes wider (a choice stated in the approved preview, with no test).
- Independently reproduced, in an isolated copy in the scratchpad (frontend copied without `node_modules`, linked to the repository's `node_modules`; the backend's OpenAPI document copied for `check:api`; build output written into the copy, not into the backend's `wwwroot`):
  - `npm run lint`: PASS.
  - `npm run build`: PASS.
  - Build-output scan for external hosts: PASS.
  - Full `vitest run` 3 times: 1 failure, then 2 passes (434 tests).
  - The same 3 runs on an export of the base commit: 3 passes (412 tests).
  - `UsersPage.test.tsx` alone on both, for timing.
  - Mutations: ignoring the role filter (caught); removing the focus return (caught); dropping `end` from the menu links (no effect, because React Router never marks `/` active on `/vozaci`; an equivalent change, not a gap). Each file was restored from the repository and compared byte for byte.
  - A temporary Escape probe test (finding 2), deleted with the copy.
- Implementer-reported and not independently confirmed: the breakpoint-test mutation, the headless-Chrome focus checks, and the user's manual browser runs (Pass 1 steps 7–9 and 14, and all steps of Pass 2).
- Required checks not run by this review: the manual browser checks.
- Artifacts: both scratchpad copies were deleted after the links to `node_modules` were removed first. The repository's `git status` was the same before and after. Vitest may have updated its cache inside the shared `node_modules`; nothing else outside the scratchpad was written.

### Scope assessment

The change stays within the slice. Necessary supporting work:

- moving the role labels to `src/utils/roleLabels.ts`, because the user list and the side menu both use them;
- the `menu` look of `SignOutButton`;
- the `:where()` hover rules, so that button variants can override them;
- removing the duplicated `select` styles;
- updating existing tests whose assertions the slice changed. The `App.test.tsx` change now expects the role label once; this is backed by "Further mockup parts" in `docs/DESIGN.md`.

Font subsets: the slice text says "only ... the `latin-ext` subset". The build contains every Inter subset (also Cyrillic, Greek, and Vietnamese), and the browser downloads only those a page needs. The user chose this at preview approval, and it is recorded in Pass 1. It meets `docs/DESIGN.md` ("with the `latin-ext` subset enabled"). Not a finding.

### Completion-report assessment

- Accurate: the changed-file set (matches `git status`, and the lockfile adds only the two packages), the descriptions of the changes, the build and lint results, the external-host scan, and the disclosed limitations.
- Accurate and important: the intermittent `UsersPage` timeout is disclosed in both passes. But "the earlier failures could not be reproduced under controlled conditions" understates it. It recurred in Pass 2 and in this review, and never on the base commit.
- Inaccurate: Pass 1 says `AppLayout.test.tsx` has 21 tests; it has 19.
- Incomplete: the Escape scenario of finding 2 is not covered by the tests or the manual script.

### Handoff

Return to implementation with these corrections:

1. Make the full suite pass reliably on the branch (finding 1). If the fix is raising the shared test wait limit, the user decides that first.
2. Make Escape close the open narrow menu wherever focus is, without changing Escape inside a session warning, and add a test (finding 2).
3. Optionally, the user decides whether a page change by other means (the Back button) closes the menu.

## Review 2 - 2026-11-22 - ACCEPT

- Base commit: `9ed7888f76b4c0d2fafe6637dafe4471e5cfda51` (`master`). HEAD: the same commit; every slice change is uncommitted in the working tree.
- Reviewed: implementation record Pass 3 (correction after Review 1), including the user's manual verification result of 2026-11-22, on top of Passes 1 and 2 already reviewed in Review 1.

### Verdict

ACCEPT.

Both required findings of Review 1 are fixed:

- Escape now closes the open narrow menu also after a click on plain text in the menu. Escape inside the session warning still leaves the menu open, as the dialog rules in `docs/DESIGN.md` require.
- The full test suite no longer fails in the redirect test of `UsersPage`. The shared wait limit of Testing Library (how long `findBy…` and `waitFor` keep looking) is now 3 s. The user approved this after the implementer's measurements.

The user's decision on Review 1's open question is implemented and recorded in `docs/DESIGN.md` ("Side menu"): every change of page, including the browser's Back and Forward, closes the open narrow menu and returns focus to the menu button.

One non-blocking finding remains. A different, unchanged session test failed once in 15 of this review's full runs. It is reported below as a verification gap.

Limitation: the narrow-screen CSS, the 16 px field text, the rendered font, and the real browser's Back and Forward can only be checked in a real browser. The user's manual runs of Passes 1 to 3 reported them as passing; this review did not repeat them.

### Findings

#### Required

None.

#### Non-blocking

**1. P3 Verification gap: a session test that the slice made slower failed once in 15 full runs**

- What failed: `SessionLifetimeMonitor.test.tsx` › "server errors" › "still reports the connection at local zero on 502". The message: `Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"`. The test took 4790 ms against its 5-second limit. It failed in the first of 10 consecutive runs of this review and passed in the other 14 branch runs. The implementer's 20 runs of Pass 3 all passed.
- Why it is linked to the slice: the test opens `/lozinka`, which now renders inside the layout. In 5 alternating full runs, the slowest of the "local zero" tests took 384–506 ms on the base commit and 755–875 ms on the branch. All 5 base runs passed.
- Why it does not block: the test is not added or changed by the slice. It covers session behavior, not a slice criterion. The cause is not proven: the warning did not appear within the 3-second wait, which is longer than a slow render explains. A plausible but unconfirmed cause is a race in the test: the fake clock is advanced before the session monitor has started its idle timer.
- Smallest correction boundary, if the user wants one: find the cause in that test's start-up sequence. It should wait for a concrete condition, for example that the session answer has arrived, before advancing the clock. Do not raise the time limits further.

#### Open decisions

None.

#### Optional improvements

- The rule "an open menu closes when the window becomes wide, without moving focus" still has no automated test (noted in Review 1). It was a choice made in the approved preview, and the user checked it manually in Pass 2, step 15.

### Acceptance criteria

| Criterion | Status | Evidence | Limitation |
|---|---|---|---|
| `/`, `/lozinka`, `/vozaci`, `/korisnici` in the layout; sign-in, `/promena-lozinke`, start-up screens not | PASS | Unchanged since Review 1. Layout tests pass in 15 of 15 runs of this review. | — |
| Administrator sees three entries; Operator and Viewer two, no `Administracija` | PASS | Unchanged since Review 1; tests per role. | — |
| Current entry highlighted; every entry navigates | PASS | Unchanged since Review 1. | — |
| User box: full name, role label; `Promeni lozinku` opens `/lozinka`; `Odjavi se` as today | PASS | Unchanged since Review 1. | — |
| Home page without the three links and sign-out; keeps heading and access message | PASS | Unchanged since Review 1. | — |
| At 860 px or less: opens from the button; closes on backdrop, Escape, entry; focus returns | PASS | `AppLayout.tsx`: a document-level Escape listener while the menu is open, acting when focus is in the menu or on the page body. Close on any change of the router location key during render. Tests for Escape after a plain-text click, Back, Forward, and Escape in the session warning. This review's mutations: each was caught by the intended test (see below). | The CSS that hides the menu, and the real browser's Back and Forward, were checked only in the user's manual runs. |
| No external font, icon, or script; Serbian letters in Inter | PASS | This review's isolated build: `index.html` loads only `/assets/`; the only URLs in the bundle are `localhost`, `w3.org`, `react.dev`, and `reactrouter.com` error-text links; no `DynamicIcon`. | Serbian letters in Inter were checked only in the user's Pass 1 manual run. |
| Breakpoint test fails when the values differ | PASS | Unchanged; passes in all runs. | — |
| Narrow layout: every input, select, textarea at least 16 px | PASS | Unchanged since Review 1. | jsdom applies no media queries; the user's Pass 1 manual run covered it. |
| Route guards and API still enforce access; Operator on `/korisnici` sent to `/` | PASS | Guard unchanged. The covering `UsersPage` redirect test passed in all 15 branch runs of this review (it failed 1 of 3 in Review 1). | — |

### Tests and verification

- What the new tests prove:
  - Escape closes the menu after a click on plain text has left focus on the page body.
  - Escape pressed in the session warning leaves both the menu and the warning open.
  - Back and Forward navigation close the menu and return focus to the menu button. The tests use a local helper that exposes the router's `navigate`, with the same providers as `renderApp`.
- What they do not prove: the real browser's Back and Forward buttons, which go through `BrowserRouter` rather than the test router; the close when the window becomes wide.
- The shared setup change (`asyncUtilTimeout: 3000`): no test expects a wait to fail, so passing tests are not slowed. It affects every test file.
- Independently reproduced, in an isolated copy in the scratchpad. The frontend was copied without `node_modules` and linked to the repository's `node_modules`. The backend's OpenAPI document was copied for `check:api`. Build output went into the copy, not the backend's `wwwroot`.
  - `npm run lint`: PASS.
  - `npm run build`: PASS.
  - Build-output scan for external hosts: PASS.
  - Full `vitest run`, 10 consecutive runs: 9 passed, 1 failed (finding 1). 438 tests per run, 47–58 s.
  - 5 more full runs on the branch, alternating with 5 on an export of the base commit, with per-test timings: all passed (438 and 412 tests).
  - Mutations of `AppLayout.tsx`, each run against `AppLayout.test.tsx`, then restored from a saved copy. The restored file was compared byte for byte with the repository's file, and both were identical.
    - Escape only while focus is in the menu: caught by the plain-text Escape test.
    - Escape wherever focus is: caught by the session-warning test.
    - No close on page change: caught by the Back and Forward tests. The entry test still passes, because choosing an entry closes the menu separately.
    - Close on page change without focus return: caught by the Back and Forward tests.
- Implementer-reported and not independently confirmed:
  - the measurements of the icon package and the layout cost;
  - the tests failing before the fix;
  - 20 of 20 full runs;
  - the user's manual run of the Pass 3 script.
- Required checks not run by this review: the manual browser checks.
- Artifacts: the copies and the timing files were deleted after the links to `node_modules` had been removed first. The repository's `node_modules` was intact afterwards. `git status` was the same before and after, apart from this review entry. Vitest may have updated its cache inside the shared `node_modules`. Nothing else outside the scratchpad was written.

### Scope assessment

Pass 3 stayed within Review 1's findings and the user's decision:

- `AppLayout.tsx`: the Escape listener and the close on page change;
- 4 tests;
- the shared wait limit, approved by the user;
- the `docs/DESIGN.md` rule for the page-change close, confirmed by the user.

Icon imports, the 5-second per-test limit, and other behavior are unchanged. The Review 1 scope assessment of Passes 1 and 2 still holds.

### Completion-report assessment

- Accurate:
  - the changed files of Pass 3;
  - the description of the fixes;
  - the 4 new tests and the count of 23 tests in `AppLayout.test.tsx`;
  - the mutations, which this review's own mutations confirm;
  - lint and build;
  - the Git state.
- Accurate: Pass 3 does not claim the wait limit removes the cost, and it names the measurements as a baseline. That is a fair account.
- Incomplete: "20 of 20 PASS" is true for the implementer's runs. This review saw one failure in another test that the slice slowed down (finding 1). The record does not mention that the session tests that run until the session expires are also slower now.

### Handoff

Ready to accept and proceed. Finding 1 does not block. The user decides whether to follow it up later.

#### Commit proposal — Slice 01, Review 2

Include:

```text
TransportManager-fe/package-lock.json
TransportManager-fe/package.json
TransportManager-fe/src/App.test.tsx
TransportManager-fe/src/App.tsx
TransportManager-fe/src/components/SignOutButton.tsx
TransportManager-fe/src/main.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/PrivateHomePage.test.tsx
TransportManager-fe/src/pages/PrivateHomePage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/test/setup.ts
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/layouts/AppLayout.tsx
TransportManager-fe/src/layouts/menuEntries.ts
TransportManager-fe/src/layouts/sideMenuStyles.test.ts
TransportManager-fe/src/styles/_breakpoints.scss
TransportManager-fe/src/styles/_layout.scss
TransportManager-fe/src/styles/_tokens.scss
TransportManager-fe/src/utils/narrowLayout.test.ts
TransportManager-fe/src/utils/narrowLayout.ts
TransportManager-fe/src/utils/roleLabels.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/01-shared-layout-with-side-menu.implementation.md
docs/features/ui-restyle/slices/01-shared-layout-with-side-menu.review.md
```

Do not include: `TransportManager-be/TransportManager.Api/wwwroot/`, the build output that `npm run build` overwrote (ignored by Git). Nothing unexpected was found; `git status --untracked-files=all` lists only the paths above.

Suggested commit message:

```text
feat(ui-restyle): shared layout with side menu

Every normal-session page (/, /lozinka, /vozaci, /korisnici) renders
inside one layout with the side menu, user box, and top bar. The menu
shows only pages the role may open; on narrow screens it opens over
the page and closes on backdrop, Escape, entry choice, or any page
change, returning focus to the menu button.

Inter and Lucide icons are bundled; the mockup's colours, buttons, and
inputs replace the old look. A shared 860 px breakpoint variable and
constant are kept equal by a test. The home page loses its links and
sign-out button. The shared Testing Library wait limit is 3 s.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

#### User decision on finding 1 (2026-11-22)

The user decided to fix the intermittent failure of the session test "still reports the connection at local zero on 502" (`SessionLifetimeMonitor.test.tsx`) later, not in this slice. It is to be planned as a separate small slice and done before the next restyle slice. Slice 01 is accepted without this fix.
