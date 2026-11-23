# Slice 02 — Restyle the screens without the side menu, the session warnings, and the centred dialogs: review record

## Review 1 - 2026-11-23 - ACCEPT

- Base commit: `b5aa09bce2be54b6d0ad8745ece46a70d061567d` (`master`).
- HEAD reviewed: `b5aa09bce2be54b6d0ad8745ece46a70d061567d`. The branch has no commits; the slice is the uncommitted working tree.
- Implementation-record pass reviewed: Pass 1 (2026-11-22, initial).
- Manual browser script: run by the user before this review. The user reported all 42 steps as expected except step 19. Step 19 is assessed below.

### Verdict

**ACCEPT.**

- Every acceptance criterion is met.
- Build, lint, and the full test suite pass; I reran them independently.
- The new tests catch the regressions they are meant to catch.
- The look parts that tests cannot check (layout, colours, narrow width, the warnings above an open dialog) were checked by the user in the manual browser script.

The step 19 difference is an error in the script's expected result, not in the code. After a deactivation, the row staying in the `Aktivni` list, greyed and marked `Neaktivan`, until the list is read again is the behavior on `master` and the behavior the design requires.

### Step 19 of the manual script

- **Observed (user):** after the red `Deaktiviraj`, the dialog closes and the `test.restyle` row stays in the `Aktivni` list, greyed, with status `Neaktivan`. After a page reload it is gone from `Aktivni` and appears under `Neaktivni`.
- **Expected in the script:** "the dialog closes, and the row disappears from the `Aktivni` list". That is wrong.
- **What the design requires:** after a successful row action, the row is updated in place from the server's reply. It stays in the current filtered view until the list is read again, which happens on a filter or page change, a reload, or a refetch when the browser window regains focus. The user confirmed this rule on 2026-11-15 (user-management Slice 06) and added the focus refetch on 2026-11-16 (user-management Slice 07). Source: `docs/DESIGN.md`, the user-list rules under "Authentication, sessions, and users".
- **Slice 07 of user management (deactivation):**
  - Its implementation record says: "On success the row is replaced in place and stays in the current filtered view, as DESIGN requires."
  - Its frontend check describes the row as "updated in place and shows `Neaktivan`".
  - Its review records the window-focus question, which the user then decided.
- **Same behavior on `master`:**
  - `master:TransportManager-fe/src/components/DeactivateUserDialog.tsx` calls `applyDeactivation` and closes the dialog.
  - `master:TransportManager-fe/src/utils/userCache.ts` documents `applyDeactivation` as: "the row is replaced in place, so it stays in the current filtered view until the list is read again". The branch does not change this file or `UsersPage.tsx`.
  - The grey look of the row (`users-table__row--inactive`: muted text, light grey background) is already on `master`.
  - The existing test "sends no body with the anti-forgery header, then updates the row in place and lowers the active count" in `DeactivateUserDialog.test.tsx` asserts the same thing: "The row stays in the active view until the list is read again, now marked inactive". The slice did not change that test; it passes on the branch.
- **This slice's change to the dialog:** only the decorative `user-minus` icon circle and the `danger` class on the confirm button.

Conclusion: the observed result is correct. The script's expected result for step 19 should have read: "the dialog closes, and the `test.restyle` row stays in the `Aktivni` list, greyed, with status `Neaktivan`, until the list is read again." The user's observation after the reload matches the design too. Step 20 works because it switches the filter to `Neaktivni`.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Optional improvements:**

1. **No permanent test that the session-warning and connection-notice icons are hidden from screen readers.**
   - The slice also added decorative icons to:
     - the idle warning (`clock`);
     - the absolute warning (`hourglass`);
     - the `Provera sesije` screen (`shield-check`);
     - the in-app connection notice (`wifi-off`).
   - The markup marks each one `aria-hidden="true"` (`SessionLifetimeMonitor.tsx`, `ConnectionNotice.tsx`), but no test asserts it. Only the start-up connection failure's icon is tested (`ScreensWithoutMenu.test.tsx`).
   - The acceptance criterion on hidden icons names the centred dialogs, which are all tested, so this does not block.
   - Smallest correction: one assertion per icon in the existing session-warning and connection-notice tests.
2. **Padding of the sign-in card between 768 px and 860 px wide.**
   - The older `@media (min-width: 48rem) { .auth-card { padding: 2.75rem } }` rule comes later in `main.scss` and overrides the new narrow padding in that range.
   - The card still spans the width; only its inner padding is larger. The implementer reported this; it is cosmetic.

### Acceptance criteria

1. **`/login`, `/promena-lozinke`, and both start-up session screens show the centred card with the brand; none shows the side menu: PASS.**
   - Implementation: `LoginPage.tsx`, `PasswordChangeRequiredPage.tsx`, and `AuthRoutes.tsx` render `main.auth-page > section.auth-card`, with the shared `Brand` first in the card.
   - Tests: the four tests in `ScreensWithoutMenu.test.tsx` check the brand as the card's first element, the hidden truck logo, and the absence of the `Meni` navigation and the shared layout.
   - Look: the user's manual run, steps 5–9 and 28–30.
2. **Every text, field, and button of these screens is unchanged; existing tests pass without changes to what they assert: PASS.**
   - The diff of every changed test file contains no removed or changed line, only additions.
   - The full suite passes, 453 of 453: 438 existing and 15 new.
   - The only visible text change on sign-in is that the separate `TransportManager` line became the brand, which shows the same name. The old `TM` square was decorative (`aria-hidden`).
   - The start-up screens keep their roles: the check has no `role`, and the failure keeps `role="alert"`. Both are asserted, matching `master`.
3. **The session warnings and the hiding `Provera sesije` screen use the centred-dialog look; their focus, Tab order, and Escape behavior are unchanged, also above an open dialog: PASS.**
   - Implementation: `SessionLifetimeMonitor.tsx` adds only `aria-hidden` icon spans and a wrapping `div.session-check__card`. Roles, names, texts, and handlers are unchanged. The styles use the shared `%confirmation-card`.
   - Tests: the unchanged `SessionLifetimeMonitor`, `DialogSessionInteraction` (32 tests), and `SessionLoss` tests pass.
   - Look and behavior above an open dialog in a real browser: the user's manual run, part B (steps 31–40).
4. **The connection notice uses the notice-strip look and keeps its text and `Pokušaj ponovo`: PASS.**
   - Implementation: `ConnectionNotice.tsx` adds the `notice-strip` class and a hidden `WifiOff` icon. The text and button are unchanged.
   - Tests: the existing connection-notice tests and the start-up failure test pass.
   - Look: the user's manual run, steps 8 and 22–24.
5. **Each listed centred dialog shows its icon circle, title, and right-aligned buttons; `Deaktiviraj`'s confirm button is red; the icons are hidden from screen readers: PASS.**
   - Implementation:
     - `Dialog.tsx` renders the optional icon in an `aria-hidden` circle before the `h2`;
     - each dialog passes the icon the design names;
     - `DeactivateUserDialog.tsx` uses the existing `button.danger` style, a red border and background;
     - `.dialog-actions` keeps `justify-content: flex-end`.
   - Tests: the eight per-dialog icon tests, the `Dialog` icon tests (accessible name and description unchanged, first focus unchanged), and the red-button assertion.
   - My mutations, both caught:
     - removing `aria-hidden` from the circle failed all eight icon tests;
     - removing `danger` from the confirm button failed exactly the targeted test.
   - Look: the user's manual run, steps 11–21 and 27.
6. **On a narrow screen the sign-in card spans the width: PASS.**
   - Implementation: in `main.scss`, the `narrow` rule (860 px or less) gives `.auth-card` `width: 100%`.
   - Tests: `authCardStyles.test.ts` reads the compiled stylesheet, because jsdom, the browser simulation the tests run in, applies no CSS.
   - Real rendering: the user's manual run, steps 6 and 29.

### Tests and verification

**What the tests prove:**

- The brand is on all four screens and the side menu is on none.
- Each dialog has its icon, hidden from screen readers and placed directly above the title.
- Adding the icon does not change the dialog's accessible name, its description, or its first focus.
- The deactivation confirm button carries the red style class.
- Every existing behavior test still passes unchanged.

**What the tests do not prove:**

- Actual rendering: colours, shadow, centring, narrow layout, and the stacking of the warnings above a dialog. jsdom renders no layout. These were covered by the user's manual run, which the user reported.
- That the session-warning and connection-notice icons are hidden (see optional improvement 1).

**Checks I reproduced independently**, in a copy of the working tree's frontend and the backend's OpenAPI file in the session scratchpad. `node_modules` was linked from the repository.

| Check | Result |
|---|---|
| `npm run build` (includes `check:api` and `tsc -b`) | PASS |
| `npm run lint` | PASS |
| `npx vitest run`, full suite, run 1 | PASS, 453/453 |
| `npx vitest run`, full suite, run 2 | PASS, 453/453 |
| Mutation: `aria-hidden` removed from the dialog icon circle | 8 icon tests failed, as expected |
| Mutation: `danger` removed from the `Deaktiviraj` confirm button | 1 targeted test failed, as expected |
| Diff of the changed test files for removed or changed lines | none |

- A first attempt at the second mutation used PowerShell 5.1 file reads, which read the UTF-8 files as ANSI and garbled the Serbian letters in the scratch copy. Its result was discarded. I restored both files in the copy from the repository and repeated the mutation with `sed`; that run is the one in the table.
- The slice changes no test infrastructure, timing, or concurrency, so two full-suite runs are enough.

**Checks reported by the implementer and not reproduced:**

- the `master` baseline runs (438/438);
- the timing comparison between `master` and the branch.

**Manual check:** run by the user. All steps were as expected except step 19, which is an error in the script (see above).

**Artifacts:**

- The build in the copy wrote its output to the copy's own `TransportManager-be/TransportManager.Api/wwwroot/`, not to the repository.
- Vitest may have updated its cache inside the linked `node_modules` (ignored by Git).
- I removed the copy and its link afterwards and checked that the repository's `node_modules` was intact.
- The repository's working tree was not changed: before and after the review, `git status` showed the same 26 modified and 5 untracked entries.
- The only file this review wrote is this record.

### Scope assessment

The change stays inside the slice:

- frontend only;
- the screens, warnings, notice, and dialogs the slice names, and their styles.

Necessary supporting work:

- The shared `Brand` component, now used by the side menu with the same markup as before. This avoids a second copy of the brand markup.
- The shared test helper `dialogIcon.ts`.
- Removal of the `.brand-mark` and `.route-status` rules, which became unused.
- The `docs/DESIGN.md` additions, which record the three look choices the user approved on 2026-11-22: the notice strip, the warnings kept at the top, and the icons of the dialogs the design had not named.

No real scope expansion. The side panel (Slice 07) and the session rules are untouched.

### Completion-report assessment

**Accurate:**

- the changed-file set, which matches `git status --untracked-files=all`;
- no existing assertion was changed;
- the build, lint, and test results, which I reproduced;
- the start-up screen attributes match `master`;
- the scope and Git-state statements;
- the disclosure of the narrow-padding issue.

**Contradicted:**

- The expected result of manual step 19 ("the row disappears from the `Aktivni` list") contradicts the confirmed design rule and the existing tested behavior. Correct expected result: the row stays in the current view, greyed and marked `Neaktivan`, until the list is read again.
- This is an error in the manual script only; no code or test is affected.
- Earlier entries of the implementation record are not edited; this record is the correction.

**Not reproduced:**

- the `master` baseline runs;
- the timing comparison.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 02, Review 1

Paths that belong to the slice:

```text
TransportManager-fe/src/components/Brand.tsx
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/ChangeUserRoleDialog.tsx
TransportManager-fe/src/components/ConnectionNotice.tsx
TransportManager-fe/src/components/CreateUserDialog.test.tsx
TransportManager-fe/src/components/CreateUserDialog.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.tsx
TransportManager-fe/src/components/Dialog.test.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.tsx
TransportManager-fe/src/components/ReactivateUserDialog.test.tsx
TransportManager-fe/src/components/ReactivateUserDialog.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.tsx
TransportManager-fe/src/components/SessionLifetimeMonitor.tsx
TransportManager-fe/src/components/TemporaryPasswordDialog.tsx
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx
TransportManager-fe/src/layouts/AppLayout.tsx
TransportManager-fe/src/pages/LoginPage.tsx
TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx
TransportManager-fe/src/routes/AuthRoutes.tsx
TransportManager-fe/src/routes/ScreensWithoutMenu.test.tsx
TransportManager-fe/src/styles/authCardStyles.test.ts
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/test/dialogIcon.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/02-restyle-screens-without-menu-and-dialogs.implementation.md
docs/features/ui-restyle/slices/02-restyle-screens-without-menu-and-dialogs.review.md
```

Must not be included:

- The backend's `TransportManager-be/TransportManager.Api/wwwroot/` output from the implementer's `npm run build`. It is ignored by Git.
- The OpenAPI file, the Vitest cache, and `*.tsbuildinfo`. All are ignored.
- The SQLite database and its backup from the manual run, which stay outside the commit.

Nothing unexpected: the working tree contains only the files above.

Suggested commit message:

```text
feat(ui-restyle): restyle screens without menu, session warnings, and dialogs

Sign-in, the mandatory password change, and the start-up session screens
use one centred card with the brand. The session warnings and the session
check take the confirmation-dialog look, the connection notice becomes a
notice strip, and every centred dialog gets a decorative icon circle, with
a red confirm button for deactivation. Texts and behavior are unchanged.
```
