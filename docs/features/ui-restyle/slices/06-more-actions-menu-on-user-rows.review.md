# Slice 06 — Move the less frequent user actions into the `Još` menu: review record

## Review 1 - 2026-12-09 - ACCEPT

- Base commit: `b2c3946c2142ef29ea26a90e8f57bed038c32ff7` (`master`). HEAD: the same commit. Nothing has been committed on branch `claude/ui-restyle-more-actions-menu`.
- Reviewed: the working tree after implementation passes 1–4 (pass 4 was a record correction only; the last code change was pass 3's added test).
- User's manual report with the review request (Firefox): the pass 2 script matched except step 6. Pass 4 records the cause: the user's tab was still running the old build. After a reload, pass 3 steps 3, 4, and 6 matched, with DevTools both closed and open. This closes the gap pass 4 left open (steps 3 and 4 not reported). It does not contradict the records or the code.

### Verdict

**ACCEPT.** Every acceptance criterion has implementation evidence. I reproduced the build, lint, and full test suite. Twelve of my own mutations of the key rules were each caught by at least one test. The real-browser parts (greyed look, focus ring, upward opening, no clipping) are covered by the user's manual checks in Firefox. Those checks are reported by the user; I did not reproduce them. They were run only in Firefox, not in Chrome or Edge.

### Findings

**Required findings:** None.

**Open decisions**

1. **Focus falls to the page when the menu closes while focus is inside it, other than by Escape, Tab, or an item choice** (P3).
   - What happens: the menu closes on a scroll that moves `Još`, on a window resize, and when a reason bubble opens (for example on hover). The removed menu took focus with it, so focus lands on the page body.
   - Confirmed with a temporary probe in an isolated copy: open the menu with Enter, fire a window resize; afterwards `document.activeElement` is the page body.
   - Realistic keyboard path (inferred, not run in a browser): with the menu open by keyboard, PageDown is not intercepted (`MoreActionsMenu.tsx`, `onMenuKeyDown`), so the page scrolls, the menu closes, and a screen-reader or keyboard user loses their place.
   - `docs/DESIGN.md` ("Row actions in lists", "Menu details") defines that a scroll or resize closes the menu, but not where focus goes.
   - Decision needed: keep it as it is, or return focus to `Još` when the menu closes while it holds focus. A later slice could do this, for example together with the vehicle list's use of the menu.

**Optional improvements:** None.

### Acceptance criteria

1. **Every user row shows exactly `Izmeni podatke`, the status action, and `Još ▾`: PASS.**
   - Implementation: `UsersPage.tsx`, `UserRow`. The three row buttons for role, reset, and unlock were removed and `MoreActionsMenu` was added after the status action.
   - Tests: the `UsersPage.test.tsx` columns test, and "leaves exactly Izmeni podatke, the status action, and Još on every row" (active, own, and deactivated rows). My mutation that reordered the menu items was caught.
2. **The menu lists the three items, each opening its existing dialog: PASS.**
   - Tests: the columns test lists the menu items per row. "opens the change role dialog / reset / unlock … for the row's account" covers each dialog, and all four dialog test files open through the menu.
3. **Blocked items present, greyed out, `aria-disabled="true"`, reasons visible; `Otključaj` on an account that is not locked shows `Nalog nije zaključan.`: PASS.**
   - `expectBlockedMenuItem` checks four things: `aria-disabled`, no `disabled` attribute, the description, and visible reason text inside the item. It covers the own row and deactivated accounts for all three items, and `marko` (not locked) for `Otključaj`.
   - Mutations caught: replacing `aria-disabled` with `disabled` (12 tests failed), hiding the reason text (9 failed), and dropping the unlock reason (4 failed).
   - Greyed look: CSS only (`.more-actions__item[aria-disabled="true"]`, which also gets the base `not-allowed` cursor). The user's manual check in Firefox confirmed it.
4. **Activating a blocked item does nothing: PASS.**
   - Click, Enter, Space, and tap are covered in `MoreActionsMenu.test.tsx` and in `expectBlockedMenuItem`, which also checks that no dialog opens and no server call is made.
   - My mutation that let a blocked item run was caught (10 tests failed).
5. **Keyboard rules; Escape returns focus to `Još`: PASS.**
   - Tests: Enter or Space opens the menu, Down and Up open it, the arrow keys move and wrap, Home and End work, and Escape returns focus with the ring marker. Tab moves on, and Shift+Tab returns to `Još`.
   - Mutations caught: Escape not refocusing `Još` (4 failed), Escape without the ring marker (2 failed), and Enter opening without the keyboard ring (3 failed).
   - Real Firefox: the user reports pass 3 steps 3, 4, and 6 matched with DevTools closed and open. The implementer also reports an automated real-Firefox check in pass 3; its artifacts are outside the repository and I did not see them.
6. **An outside click closes the menu; on the last row of a full page it opens upward and is fully visible: PASS.**
   - Tests: outside press, tap, and a press that keeps focus. Upward placement is tested at exact coordinates in the menu test, in the 25-row `UsersPage` test, and in the placement boundary test.
   - Mutations caught: no outside listener (1 failed), and always opening below (4 failed).
   - Real rendering: the user reports that pass 1 step 11 (upward on `proba25`, fully visible) and pass 2 steps 9–13 (downward past the table's and card's edge, not clipped) matched in Firefox.
7. **All existing dialog tests pass, adjusted only for opening the action through the menu: PASS.**
   - The diff of the four dialog test files changes only the opening step, plus one check in `UnlockUserDialog.test.tsx` that now reads the blocked menu item instead of the row button.
   - Removed `UsersPage` tests were moved or rewritten for the menu, not dropped. The two reason-bubble tests now use the own row's `Deaktiviraj` and keep the same assertions.

### Tests and verification

- **What the tests prove:** the menu's ARIA structure, opening and focus rules, keyboard navigation, the blocked-item behaviour, outside press, closing on scroll and resize, one popup at a time, placement arithmetic at exact boundaries, placement before focus with `preventScroll`, the row layout, the per-row reasons, and the dialogs opening from the menu with focus returning to `Još`.
- **What they do not prove:** real layout and rendering. jsdom does not lay out the page, so the tests fake the sizes. The look, the absence of clipping, the page not jumping, and the visible ring depend on the manual checks.
- **Independently reproduced** (in an isolated copy at `C:\Users\Dejan\AppData\Local\Temp\claude\s\391671417136\scratchpad\rv06`, with `node_modules` linked to the project's):
  - `npm run build`: PASS. The bundle `index-DUkJcsX8.js` has the same name as the one pass 3 found served.
  - `npm run lint`: PASS.
  - `vitest run`: PASS, 30 files, 560 tests, 94.6 s, run alone.
  - 12 mutations, each run against `MoreActionsMenu.test.tsx`, `menuPlacement.test.ts`, and `UsersPage.test.tsx` (108 tests). All were caught. After each run the file was restored, and a full `diff -r` of `src` against the working tree confirmed it was identical.
  - One temporary focus probe, deleted afterwards.
- **Implementer- or user-reported, not independently confirmed:** the manual Firefox checks of passes 1–3, the implementer's automated real-Firefox run and headless Edge menu measurement (pass 2–3), and the pass 1 data-setup script run on a database copy.
- **Required checks not run:** none. Chrome and Edge were not checked manually: pass 1's script named them, but the user ran it in Firefox. This is not blocking; the slice names no browser.
- **Artifacts created or overwritten:**
  - The isolated copy and its build output (`rv06/TransportManager-be/.../wwwroot`). I removed them, unlinking the `node_modules` junction first; the real `node_modules` is intact.
  - Through the junction, `tsc -b` overwrote the ignored `TransportManager-fe/node_modules/.tmp/tsconfig.app.tsbuildinfo` and `tsconfig.node.tsbuildinfo` from identical sources.
  - The repository's working tree and the `wwwroot` folder were not touched.

### Scope assessment

The implementation stayed within the slice.

- **Necessary supporting work:**
  - moving the open-popup record from `useReasonBubble.ts` to `openPopup.ts`, unchanged, so menus and bubbles share "one popup at a time";
  - the `userRows.ts` test helpers;
  - the `docs/DESIGN.md` "Menu details" sub-bullets, which record the behaviour choices the user approved on 2026-11-27 and 2026-12-09.
- **Not attributed to the slice:** `add_test_users_slice06.py` in the repository root is the user's own copy of the data script.
- **Left out as planned:** the narrow-screen cards (Slice 09), hiding `Otključaj`, and the vehicle-list use. The pager-cursor note in pass 2 is only a recorded follow-up, not a change.

### Completion-report assessment

- **Accurate:**
  - the changed-file list matches `git status`;
  - the test descriptions match the test code;
  - the 560-test count and the build bundle match my reproduction;
  - the mutation claims are consistent with mine;
  - the Git state is correct.
- **Pass 3's DevTools hypothesis:** it was wrong, and pass 4 corrected it openly.
- **Pass 4's open item:** "steps 3 and 4 not reported" is now closed by the user's report with this request.
- **Minor overstatement:** pass 1 says the manual script was for Edge or Chrome, but the later acceptance claims rest on Firefox runs only. The records do say Firefox from pass 2 on.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 06, Review 1

Include:

```
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/MoreActionsMenu.test.tsx
TransportManager-fe/src/components/MoreActionsMenu.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/test/userRows.ts
TransportManager-fe/src/utils/menuPlacement.test.ts
TransportManager-fe/src/utils/menuPlacement.ts
TransportManager-fe/src/utils/openPopup.ts
TransportManager-fe/src/utils/useReasonBubble.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/06-more-actions-menu-on-user-rows.implementation.md
docs/features/ui-restyle/slices/06-more-actions-menu-on-user-rows.review.md
```

Do not include:

- `add_test_users_slice06.py`: the user's own data script, not part of the slice.
- Ignored artifacts: `TransportManager-be/TransportManager.Api/wwwroot/` (build output) and `TransportManager-fe/node_modules/.tmp/*.tsbuildinfo`.
- Data, not files: the 28 deactivated test accounts `proba01`–`proba28` remain in the local database on purpose for Slice 09.

Nothing unexpected was found.

Suggested commit message:

```
feat(ui-restyle): move the less frequent user actions into the Još menu

Each user row now shows Izmeni podatke, its status action, and a Još
menu with Promeni ulogu, Resetuj lozinku, and Otključaj. Blocked items
stay in the menu, greyed out, with their reason as visible text and
aria-disabled. The shared MoreActionsMenu follows the WAI-ARIA menu
button pattern, is placed against the window so no scroll area clips
it, opens upward when there is no room below, and shares the one-popup
record with the reason bubbles.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
