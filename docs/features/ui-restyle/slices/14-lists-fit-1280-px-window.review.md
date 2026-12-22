# Slice 14 — Every list fits a 1280 px window: review record

## Review 1 - 2026-12-22 - ACCEPT

- Base commit: `1df7f2a7dcaadf8cd8306faaa4bf9f2e9261b62f` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/ui-restyle-lists-fit-1280-px`.
- Implementation-record pass reviewed: Pass 1 - 2026-12-22 - initial.
- Manual test: the user reported that every step passed, with two errors in the script itself (see "Completion-report assessment").

### Verdict

**ACCEPT.** Every acceptance criterion is implemented and covered by automated tests that I reran, and the user ran the real-browser script that covers what jsdom cannot show (real layout, real widths). No defects, rule violations or open decisions were found. The only problems are two errors in the manual script, not in the code.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

- P3, Optional improvement — the reworded doc comment of `AppLayout` (`TransportManager-fe/src/layouts/AppLayout.tsx`, above `export function AppLayout`) has one line much longer than the lines around it. This is cosmetic only and has no effect on behavior.

### Acceptance criteria

1. **Menu hidden and `☰` shown at 1520 px or less; menu shown and `☰` hidden above it — PASS.** In `_layout.scss` the hidden menu, the open menu, the backdrop and `☰` now sit in `@include side-menu-hidden` (`max-width: 1520px`). `sideMenuStyles.test.ts` checks the hidden menu (`position: fixed`, `translateX(-100%)`, `visibility: hidden`) and `☰` (`inline-flex`) in the 1520 px block, and `☰` as `display: none` outside it. The user's manual steps 13–16 confirmed both sides of the breakpoint (1520 and 1521 px) in a real browser.
2. **Every narrow-menu rule applies at 1520 px or less — PASS.** The menu's behavior in `AppLayout` (focus return, Tab cycle, Escape, backdrop, closing on a page change, session warnings) never depended on the width, only on the menu being open. The existing frame tests run at the shared test setup's 1280 px, which is inside the new range, and pass. Manual step 17 confirmed opening, the dimmed page, the Tab cycle and Escape at 1280 px.
3. **An open menu closes above 1520 px and stays open when the window only crosses 860 px — PASS.** `AppLayout` now listens to `sideMenuHiddenQuery` instead of the 860 px query. Four new tests in `AppLayout.test.tsx` cover 390→861→1520 (stays open), 1280→860→861 (stays open), 1520→1521 (closes, page no longer inert, focus not moved), and 390→1600 (closes). The implementer reported that moving the code back to the 860 px query makes 3 of these 4 tests fail; I did not repeat that mutation. Manual steps 18–20 confirmed this in a real browser.
4. **Table-to-card switch and the other narrow-screen styles stay at 860 px — PASS.** `useNarrowLayout`, `_lists.scss` and every `@include narrow` block in `main.scss` are unchanged. A new style test checks that the 1520 px block holds exactly the four menu selectors, and that the 860 px block keeps the top bar, content, `/lozinka` and panel rules without any menu rule. Manual steps 18–19 confirmed table at 1000 px and cards at 800 px.
5. **1520 px defined once in SCSS and once in TypeScript, with a test — PASS.** `$side-menu-hidden-max: 1520px` in `_breakpoints.scss`, `sideMenuHiddenMaxWidthPx = 1520` in `src/utils/sideMenuLayout.ts`, and `sideMenuLayout.test.ts` reads the SCSS source and compares the two values.
6. **8 px horizontal padding, vertical padding unchanged — PASS.** `_lists.scss`: `padding: 12px 8px` on `.data-table th, td`. The heading's own `padding-block: 10px` is unchanged. `listStyles.test.tsx` checks 8 px left and right, 12 px top and bottom in cells, and `padding-block: 10px` in headings. Manual step 12 confirmed it visually.
7. **`Registarska oznaka` may wrap, plates never wrap, other rules unchanged — PASS.** `VehiclesPage.tsx` adds the existing class `data-table__wrapping-heading` to that heading. `VehiclesPage.test.tsx` checks that exactly `Registarska oznaka` and `Normativ potrošnje` carry it. `listStyles.test.tsx` checks `white-space: normal` on the marked headings, `nowrap` on an unmarked heading and on the plate. Manual step 10 confirmed it.
8. **`Izmeni` keeps its visible text — PASS.** No change to the row actions; existing tests pass. Manual steps 11, 21 and 22 confirmed it on all three lists.
9. **Existing frame, list and style tests pass — PASS.** Reproduced: full run 53 files, 993 tests, all passed.
- **Slice goal (the lists fit at 1280, 1521 and 1536 px with the heavier data) — PASS**, based on the user's manual run: the page check and the table check gave no sideways scrolling at 1280, 1520, 1521 and 1536 px and in the real browser window. The search part of steps 6, 7 and 23 was skipped, so the heavier vehicle was measured together with the other vehicles in the list. This does not weaken the result, because a table is as wide as its widest row.

### Tests and verification

What the tests prove: the compiled CSS puts exactly the menu rules at 1520 px and leaves the other narrow-screen rules at 860 px; the SCSS and TypeScript values are equal; the menu closes only when the width goes above 1520 px; the new cell padding and the wrapping heading are applied.

What they do not prove: jsdom applies no layout, so whether the tables actually fit is not tested automatically. The project's test setup cannot express this; the user's manual run covers it.

Independently reproduced (by me, in the working tree at `C:\Projekti\TransportManager\TransportManager-fe`, with the upper-case drive letter):

| Check | Result |
|---|---|
| Focused run: `sideMenuLayout.test.ts`, `src/layouts`, `src/styles`, `VehiclesPage.test.tsx` | PASS, 9 files, 110 tests |
| `npm run lint` | PASS |
| `npx tsc -p tsconfig.app.json --noEmit` | PASS |
| Full `npx vitest run` | PASS, 53 files, 993 tests, 5 min 25 s |

- The full run took 5 min 25 s instead of the usual about 1 minute; the focused run ran just before it, nothing else ran at the same time. The implementer also reported 5 min 40 s. No test failed, so this is noted only.
- Implementer-reported, not repeated: `npm run build` (I checked that `wwwroot/index.html`, 15:32, is newer than every changed source file, the latest at 15:29, so the user's manual test ran on the final code); the mutation of the 860 px query.
- Required checks not run: none.
- Artifacts: my runs wrote no tracked or untracked files (`git status` unchanged). Vitest and ESLint may have updated ignored caches under `node_modules`; nothing to clean up.

### Scope assessment

The change stayed within the slice. `setScreenWidth` in the shared test helper is necessary supporting work (testing exact widths on both sides of a breakpoint); `setScreen` behaves as before. Nothing out of scope was done (no icon-only `Izmeni` or menu strip, no other breakpoint moved, no card or API change).

### Completion-report assessment

- Accurate: changed files, tests, the verification table, the Git state and the scope check all match the working tree and my runs.
- Script error 1: steps 6, 7 and 23 tell the user to search for `BG 999`, but the vehicle list has no search field yet. The report described a feature that does not exist; the check itself still worked without the search.
- Script error 2: step 24 expects the page check to give `0`. In a real window the page reserves room for the vertical scrollbar (`scrollbar-gutter: stable` on `html` in `main.scss`), so without a visible scrollbar the page check gives `-15`. The expected result should have been "0 or less"; `-15` means the page does not scroll sideways.
- Both errors are in the script, not in the code, and need no change to the implementation.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 14, Review 1

Include (from `git status --untracked-files=all`):

```
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/layouts/AppLayout.tsx
TransportManager-fe/src/layouts/sideMenuStyles.test.ts
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_breakpoints.scss
TransportManager-fe/src/styles/_layout.scss
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.tsx
TransportManager-fe/src/test/screenWidth.ts
TransportManager-fe/src/utils/sideMenuLayout.test.ts
TransportManager-fe/src/utils/sideMenuLayout.ts
docs/features/ui-restyle/slices/14-lists-fit-1280-px-window.implementation.md
docs/features/ui-restyle/slices/14-lists-fit-1280-px-window.review.md
```

Do not include: the ignored, rebuilt `TransportManager-be/TransportManager.Api/wwwroot/` (build output). Nothing unexpected was found.

Suggested commit message:

```
feat(ui-restyle): fit every list into a 1280 px window

Hide the side menu behind the menu button at 1520 px or less, with the
value defined once in SCSS and once in TypeScript; every other narrow-screen
style stays at 860 px. An open menu now closes only above 1520 px.
List table cells get 8 px horizontal padding, and the vehicle table's
"Registarska oznaka" heading may wrap onto two lines.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
