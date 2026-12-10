# Review record — Slice 09: Show the user list as cards on a narrow screen

## Review 1 - 2026-12-10 - ACCEPT

- Base commit: `e041999d1565a6144e701ec9b4dae4015b92397e` (`master`). HEAD: `e041999d1565a6144e701ec9b4dae4015b92397e`. The slice is uncommitted in the working tree.
- Reviewed: implementation record passes 1 and 2, including the user's manual verification results reported after pass 2.

### Verdict

**ACCEPT.** Every acceptance criterion is met with adequate evidence, and there are no defects, rule violations, or material verification gaps. Lint, build, and the full frontend suite (10 runs) passed in an isolated copy, and my own deliberate breaks of the code were each caught by the tests.

Limitation: the tests simulate the screen width and printing (jsdom, the browser simulation used by the tests, applies no media queries and does not print). Printing from a narrow window and the 44 px touch heights were checked by the user in real browsers. Crossing the breakpoint in a real browser (resizing the window or rotating a tablet while a `Još` menu or a dialog is open) was not checked by hand; the slice does not require a manual check for it, and the automated crossing tests are thorough. Optional manual steps: open `/korisnici` in Edge at 100 % zoom, click `Još` on a row, press Ctrl and + until the cards appear (about 250 %), and confirm that the menu is closed and only the cards are shown; then open `Deaktiviraj` on a card, press Ctrl+0, and confirm that the dialog is still open over the table.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

1. **Two comments still say that `screen` alone makes printing show the table.** `TransportManager-fe/src/utils/narrowLayout.ts` (comment on `narrowLayoutQuery`) and `docs/DESIGN.md`, "Narrow-screen list layout", "Printing", say that because the query includes `screen`, printing reports a wide layout. The user's manual test of pass 1 showed this is false in Edge and Firefox; the real guarantee now comes from the `beforeprint`/`afterprint` handling in `useNarrowLayout.ts`. A reader of Slice 10 (driver cards) may trust the `screen` comment. Smallest change: one sentence in each place naming the print-event handling. The DESIGN.md change is a design-record edit, so it is the user's call.
2. **The hook's printing flag is module-wide and only cleared by `afterprint`.** In `useNarrowLayout.ts`, `printing` is a module variable. If a test fails between dispatching `beforeprint` and `afterprint`, every later test in the same file sees the wide layout and fails too, hiding the real cause. The current tests always fire `afterprint`, and each test file gets its own module copy, so nothing fails today. Smallest change: fire `afterprint` in an `afterEach` of the print tests, or have the shared setup clear the flag.

### Acceptance criteria

1. **Narrow screen shows cards and no table; wide shows the table and no cards — PASS.** `UsersPage.tsx` renders either `CardList` or the table, chosen by `useNarrowLayout()`. Test "shows one card per user, with no table, and the table with no cards on a wide screen" checks both, plus the active-accounts card, filter bar, and pager. The paging and filter tests also assert exactly one layout on each screen.
2. **Each card's heading is the full name and comes before its actions — PASS.** `CardList.tsx` puts an `<h2>` in the top area before the middle and action areas. The `CardList` heading test and the page test check the text `Marko Marković` exactly and the document order. My mutations (actions moved above the heading; heading with the first name only) were caught.
3. **From a card, `Deaktiviraj`, `Izmeni podatke`, and `Još` work, with the same blocked items and reasons as on the row — PASS.** Row and card share one `UserActions` component and one `actionHandlers` function; only the ID prefix differs. Three page tests open the confirmation, the panel (and check the user is read), and a menu dialog from a card; "blocks the same card actions with the same reasons as on the row" covers the own-account and inactive-account blocks. The 6-account reactivation block is tested only on the row, but it reaches the card through the same handler; my mutation of that handler was caught by the row tests.
4. **Filters, search, sorting, and paging behave the same in both layouts — PASS.** The paging test and the "each changed control" test run on both screens and assert the requests sent and the layout shown.
5. **Crossing the breakpoint leaves one layout; an open `Još` menu or bubble closes; an open panel or dialog stays — PASS** (in jsdom). Four crossing tests cover both directions. The menu test also records any menu drawn open for even one render, which is what the `card-` ID prefix prevents (menus share one open-popup store keyed by ID). Real-browser crossing is not manually verified (see the verdict).
6. **The table is never shown on first render on a narrow screen — PASS.** The hook uses `useSyncExternalStore` with a synchronous snapshot. A page test watches the DOM for any added table during the first render; a hook test checks that the first value is already correct.
7. **The shared card component has its own tests for the three areas and the heading — PASS.** `CardList.test.tsx`, 4 tests.
8. **Print preview from a narrow window prints the table — PASS.** Pass 1 printed cards in Edge and Firefox; pass 2 added `beforeprint` (with `flushSync`) and `afterprint` handling. Tests reproduce the Edge/Firefox case (screen query still matching at `beforeprint`). The user's manual check after pass 2 passed in Edge, Chrome, and Firefox (user-reported, not reproduced by me). My mutation (flag not cleared after printing) was caught by 3 tests.

Touch heights (user decisions recorded in DESIGN.md): the cascade test in `listStyles.test.tsx` computes the winning `min-height` for card buttons and card menu items, with and without touch. The user measured 44 px on touch in a browser (user-reported).

### Tests and verification

- What the tests prove: the layout choice and its exclusivity, the card structure and content, actions and blocks from a card, identical filter/paging requests in both layouts, popup closing and dialog/panel survival across the breakpoint, the print swap happening synchronously inside `beforeprint`, listener cleanup, and the CSS cascade outcome for touch heights.
- What they do not prove: real-browser rendering, real print snapshots, and real `matchMedia` change timing; these rest on the user's manual checks (printing, touch heights) or are unchecked (real breakpoint crossing, see the verdict).
- Pre-existing tests: the five old `listStyles.test.ts` tests are carried over unchanged into `listStyles.test.tsx`; the two changed `UsersPage` tests keep their original assertions and only add a screen parameter and a layout check.
- Independently reproduced, in an isolated copy of `TransportManager-fe` (with its `node_modules`) and the backend OpenAPI document, under the session scratchpad on `C:`:
  - `npm run lint`: PASS.
  - `npm run build`: PASS (wrote `wwwroot` inside the copy only).
  - `npx vitest run`: 11 full runs (1 + 10 repeated, because the slice changes the shared test setup), each 36 files and 632/632 tests, 79–128 s. No failures.
  - My mutations, each restored and confirmed with `cmp`: flag not cleared at `afterprint` (3 tests failed); card actions moved above the heading (3 failed); heading with first name only (1 failed); reactivation limit ignored in the shared handler (2 failed).
- Implementer-reported, not reproduced: pass-1 and pass-2 mutations, and the manual browser checks.
- Required checks not run: none.
- Artifacts: the copy (including its build output and test runs) was deleted afterwards. Nothing in the repository was created or changed by the review except this record; `git status` is the same as before the review.

### Scope assessment

The change stays within the slice. Extracting `StatusPill`, `UserFlags`, `UserContact`, `UserActions`, and `UserInitials` from the row is necessary supporting work so row and card share the same rules. The touch-height rules are user decisions made during the slice and recorded in DESIGN.md. `AppLayout` now sees the test stub's `matchMedia`, but its code is unchanged and its tests pass. Not included, as required: driver and vehicle cards, a print view.

### Completion-report assessment

- Accurate: the changed-file list (matches `git status`), the test descriptions, the decisions, the rename of the style test shown as a deletion plus an untracked file, and the Git state.
- Reproduced: lint, build, and full-suite results.
- Not independently confirmed: the manual browser results (reported by the user) and the implementer's own mutation runs.
- The record openly reports that it cannot explain why the pass-1 browser measurement showed 44 px for menu items; this does not affect the result because the pass-2 rule makes 44 px certain.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 09, Review 1

Include:

```
TransportManager-fe/src/components/CardList.test.tsx
TransportManager-fe/src/components/CardList.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.ts
TransportManager-fe/src/styles/listStyles.test.tsx
TransportManager-fe/src/test/screenWidth.ts
TransportManager-fe/src/test/setup.ts
TransportManager-fe/src/test/userRows.ts
TransportManager-fe/src/utils/narrowLayout.ts
TransportManager-fe/src/utils/useNarrowLayout.test.tsx
TransportManager-fe/src/utils/useNarrowLayout.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/09-narrow-screen-user-cards.implementation.md
docs/features/ui-restyle/slices/09-narrow-screen-user-cards.review.md
```

(`listStyles.test.ts` is the deletion half of the rename; stage it with `git add` or `git rm` so Git records the rename.)

Exclude: the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`, rewritten by the implementer's `npm run build`. Nothing unexpected was found.

Suggested commit message:

```
feat(ui-restyle): show the user list as cards on a narrow screen

At 860 px or less the user list shows one card per user instead of the
table, with the same data, filters, sorting, paging, and actions. Adds the
shared useNarrowLayout hook, the CardList component, and a matchMedia test
stub that defaults to a wide screen. While printing, the hook reports the
wide layout, so a narrow window prints the table. Card action buttons and
their Još menu items are at least 44 px tall on touch screens.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
