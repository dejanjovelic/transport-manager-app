# Slice 04 — Show the active-accounts card on the user list: review record

## Review 1 - 2026-11-26 - ACCEPT

- Base commit: `f0ef0ed3ee410fc6c8b37c59f369ec1d6851245f` (`master`). HEAD: the same commit. The slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 1, Pass 2, and the "Manual verification result (2026-11-26)" entry (the final state).

### Verdict

`ACCEPT`. The card shows the right count, note, state and bar for every case the slice names, the old count line and the separate warning paragraph are gone, and every rule of the slice has a permanent test that fails when the rule is broken. In an isolated copy of the working tree, the linter, the build and all 504 frontend tests pass, and six deliberate mistakes were each caught by a test.

The real look in a browser (the amber and red cards, the hidden bar at 860 px or less, what a screen reader announces) cannot be checked in jsdom, the simulated browser the tests use. The user reported on 2026-11-26 that every step of the manual script passed. That is user-reported evidence; this review did not repeat it.

### Findings

#### Required

None.

#### Open decisions

**After a failed read, the card comes back with the old count while the next list loads**

- Observed (confirmed with a temporary probe test, since removed): the list shows `4 / 6`. The administrator clicks `Neaktivni`, and the read fails with 500, so the card disappears as required. The administrator then clicks `Svi`. While that read loads, the card is shown again with `4 / 6`; if the read fails again, it disappears again. The same happens after a 403 (`Nemate pravo pristupa ovoj stranici.`).
- Cause: the page remembers the last count the server sent and shows it during any pending read (`TransportManager-fe/src/pages/UsersPage.tsx`, the `cardCount` line). A failure hides the card but does not forget the count.
- Consequence: a short flash of a count that may be out of date, after the page has just said the list is unavailable or access is denied. No data is wrong once a list arrives, and the create action stays disabled while the read is pending.
- Decision needed: the user decided on 2026-11-26 that the card "keeps showing the last known count" while a new filtered list loads, and that a failure removes it. That decision does not say whether a card removed by a failure may come back during the next read. Either accept the current behaviour, or have a failure also forget the last count, so the card returns only when a new list arrives.

#### Optional improvements

- The "keep the card while a new list loads" decision is recorded only in the implementation record and a code comment, as the user asked. Implementation records are history, not requirements, so a later slice that changes this page (for example the narrow-screen user cards) reads `docs/DESIGN.md` and will not see it. Adding one sub-bullet under "Active-accounts card" would keep it visible.
- `TransportManager-fe/src/styles/listStyles.test.ts`: the new contrast test is not followed by a blank line before the next test. Formatting only.

### Acceptance criteria

| Criterion | Status | Evidence | Limitation |
|---|---|---|---|
| With 4: `4 / 6` and `Slobodnih mesta: 2.`; with 6: the reached-limit note in amber; with 7: the over-limit text as an alert in red, and no separate warning paragraph | PASS | `ActiveAccountsCard.tsx` builds the three notes, the `stat-card--full` and `stat-card--over` classes, and `role="alert"` only above the limit; the old paragraph is removed from `UsersPage.tsx`. Tests at 0, 4, 5, 6, 7 and 12 check the exact note, the class, the alert count (exactly one, and it is the note) and that the warning text appears only once. A mistake that treats 6 as over the limit is caught. | The real colours on screen are user-reported (manual script). |
| The count does not change when the status, role or search filter changes | PASS | The card takes the reply's `activeAccountCount`. The test changes all three filters, each reply has different rows, and the card stays `4 / 6`. Replacing the count with a fixed value is caught. | — |
| The card is absent until the list has loaded and absent when the list request fails | PASS | `cardCount` is null before the first list and after a failure. Tests: no card while the first read is held; no card after a first read that fails with 500 or 403; no card after a failed read that follows a filter change. Dropping the "only while pending" condition is caught. | See the open decision: the card returns during the read after a failure. |
| The bar is hidden from screen readers and never exceeds 100 % | PASS | The bar and the icon have `aria-hidden="true"`; the width is `Math.min(100, …)`. Tests check `aria-hidden` at 0, 4, 6 and 7 and the width at 6, 7 and 12. Removing `aria-hidden` is caught (4 tests). | — |
| The amber and red text colours reach 4.5:1 contrast | PASS | Recomputed independently: `#b45309` on `#fffbeb` 4.84:1, `#be123c` on `#fff1f2` 5.72:1, the number `#0f172a` 17.22:1 and 16.25:1, matching the record. The test reads these values from the compiled CSS. Changing the amber note to the faint grey `#94a3b8` is caught. | — |

Also from "What to build": the bar is hidden on a narrow screen (a style test reads the 860 px media rule; removing the rule is caught), and the reasons on the blocked `Novi korisnik` and `Ponovo aktiviraj` stay unchanged (the existing tests with the exact explanation texts still pass; no reason text changed in the diff).

### Tests and verification

- What the tests prove: the visible text, state class, alert role, bar width and `aria-hidden` of the card at every boundary (0, 5, 6, 7, 12); the filter-independent count; the absence before loading and after a failure; that the card element stays in place with the last count while a new list loads (decision 2); and the contrast of the compiled colours.
- What they do not prove: the real rendering (layout, colours as displayed, the bar disappearing at 860 px in a real browser) and real screen-reader announcements. These are covered only by the user's manual run.
- Helper check: the changed dialog and context tests now wait for `findActiveAccountCount(n)`, which also succeeds while a later read is pending. Every such wait is on the first load or right after a write without a list read, so none can pass early.
- Independently reproduced, in a temporary Git worktree at `f0ef0ed` with the slice diff and the two new files applied (the `src` folder was compared and identical to the working tree), with `node_modules` linked from the working tree:
  - `npm run lint`: PASS.
  - `npm run build` (`check:api`, `tsc -b`, `vite build`): PASS.
  - `npx vitest run`, twice: both runs passed; the second reported 26 files and 504 of 504 tests in 55 s (the first took 77 s).
  - Six deliberate mistakes, each applied alone and the targeted file run: no `aria-hidden` on the bar; no narrow-screen rule; card kept after a failure; amber note in the faint grey; a fixed count of 4 — all caught. A seventh, amber note in `$c-muted` (`#64748b`), passed, but that grey reaches about 4.6:1, so it is not a contrast violation and not a test gap.
  - One temporary probe test for the open decision above.
- Implementer-reported, not independently confirmed: the duration comparison with `master` (Pass 2) and the manual browser script.
- Required checks not run: none.
- Artifacts: the build wrote its output into the temporary worktree's own `wwwroot`; the OpenAPI document was copied into it for `check:api`. Every mutation and the probe were restored, and the `src` folder was compared with the working tree afterwards. The link to `node_modules` was removed first (the real `node_modules` is intact), then the worktree was removed and pruned. Nothing in the working tree was created or changed by this review except this record.

### Scope assessment

The change stays inside the slice. The new token `$c-warn-strong` (the mockup's amber bar), the test helper `activeAccounts.ts`, and the updates to nine dialog and context tests that waited for the old `Aktivnih naloga: N` text are necessary supporting work. Decision 2 changes slice 03's "the count line stays empty while a new list loads", with the user's approval. The `docs/DESIGN.md` addition records decision 1 (amber card at 6, red card above 6), which the user made. No scope creep.

### Completion-report assessment

- Accurate: the changed-file list matches `git status`; the contrast ratios; the described tests; the Git state; the list of left-out items.
- Corrected later by the implementer: Pass 1 gave an idle full run as about 60 s; Pass 2 corrected it to about 55 s and explained the 134 s run as machine load. This review's runs (77 s and 55 s) agree with that explanation.
- Pass 1 notes that the focused file was not rerun after a test title changed; the full run afterwards, and this review's runs, cover it.
- No unsupported or contradicted claims found.

### Handoff

Ready to accept and proceed. Before committing, decide whether to keep the open decision's current behaviour (the card returns with the last count during the read after a failure) or to change it in a later pass.

#### Commit proposal — Slice 04, Review 1

Include:

```
TransportManager-fe/src/components/ActiveAccountsCard.tsx
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/CreateUserDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/ReactivateUserDialog.test.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/_tokens.scss
TransportManager-fe/src/styles/listStyles.test.ts
TransportManager-fe/src/test/activeAccounts.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/04-active-accounts-card.implementation.md
docs/features/ui-restyle/slices/04-active-accounts-card.review.md
```

Do not include: the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`, which the implementer's `npm run build` overwrote. Nothing unexpected was found; `git status --untracked-files=all` shows only the files above.

Suggested commit message:

```
feat(ui-restyle): show the active-accounts card on the user list

- Aktivni nalozi card with N / 6, a note, and a decorative bar capped
  at 100 %; amber at six, red above six with the over-limit alert
- the card keeps the last count while a new filtered list loads
- amber and red text reaches 4.5:1, checked on the compiled styles
```

## Review 2 - 2026-11-26 - ACCEPT

- Base commit: `f0ef0ed3ee410fc6c8b37c59f369ec1d6851245f` (`master`). HEAD: the same commit. The slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 3 ("correction (after Review 1)"), on top of the state accepted in Review 1.
- Request note: the user stated that Pass 3 was made by mistake in the Review 1 session, not in a separate implementation session. The implementation record does not say so (see the completion-report assessment).

### Verdict

`ACCEPT`. The change does what the user decided: after a failed list read, the card stays hidden during the next read and returns only when a list arrives; a filter change without a failure still keeps the last count. A permanent test covers the rule for a 500 and a 403 and fails when the new code is removed. The rule is recorded in `docs/DESIGN.md` and in the implementation record. In an isolated copy, the linter, the build and all 506 frontend tests pass.

The change only affects what is shown while a read is pending, which jsdom (the simulated browser of the tests) reproduces faithfully. The manual browser script of Pass 1 was not rerun and does not need to be for this change.

### Findings

#### Required

None.

#### Open decisions

None.

#### Optional improvements

- The implementation record does not say that Pass 3 was made in the Review 1 session instead of an implementation session with a preview and approval. The code and the rule are recorded correctly, so nothing is wrong in the product, but the history is incomplete. Because the record is append-only, the fix is a short note appended after Pass 3 (not an edit of Pass 3), stating where the change was made and that the user had decided the rule beforehand.

### Acceptance criteria

The change touches only the criterion "The card is absent until the list has loaded and absent when the list request fails". The other criteria are unchanged since Review 1; their code and tests are unchanged except the blank line in `listStyles.test.ts`, and they still pass.

| Criterion | Status | Evidence | Limitation |
|---|---|---|---|
| The card is absent until the list has loaded and absent when the list request fails | PASS | `TransportManager-fe/src/pages/UsersPage.tsx`: when there is no list and the read failed, the remembered count is set to null; the card is shown only with a list, or during a pending read when a count is remembered. New test "stays absent after a 500 / a 403 while the next list loads, and returns only with the new list's count": first list `4 / 6`, `Neaktivni` fails, `Svi` is held and no card is shown, then the new list shows `5 / 6`. Removing the new branch makes exactly these 2 tests fail. | — |
| All other criteria | PASS (unchanged since Review 1) | Focused and full runs below. | As in Review 1. |

### Tests and verification

- What the new test proves: after a failure, the next pending read shows no card, for both a 500 and a 403, and the card comes back with the new list's count, not the old one. The existing loading test still proves that a filter change without a failure keeps the card with the last count.
- Checked by reading the code, not by a permanent test (no gap; each follows from the same branch):
  - a connection failure (the page shows the separate connection notice) also sets `isError`, so it forgets the count the same way;
  - reads are never retried automatically (`retry: false`), so there is no pending retry phase in which the old count could reappear;
  - the state update during rendering is guarded by its conditions, so it cannot loop.
- Behaviour checked with a temporary probe (removed afterwards): after a failure on `Neaktivni`, clicking `Aktivni` (the first list, still in the query cache) shows that cached list and the card `4 / 6` at once, while a fresh read runs. This matches the rule: the card returns together with a list, and its count is that list's count. Before this slice the old count line behaved the same way.
- Independently reproduced, in a temporary Git worktree at `f0ef0ed` with the slice diff and the two new files applied (`src` and `docs/DESIGN.md` compared and identical to the working tree), `node_modules` linked from the working tree, run from an upper-case `C:\` path:
  - `npm run lint`: PASS.
  - `npm run build` (`check:api`, `tsc -b`, `vite build`): PASS.
  - `npx vitest run src/pages/UsersPage.test.tsx src/styles/listStyles.test.ts`: PASS, 82 of 82.
  - The forget-on-failure branch replaced by `else if (false)`: the 2 new tests failed, 74 passed; the file was restored and compared.
  - `npx vitest run` (full): PASS, 26 files and 506 tests, 143 s (148 s wall time). That is slower than an idle run (about 55 s); nothing else of this repository was running, and no test failed.
- Implementer-reported, not independently confirmed: Pass 3's own mutation run and its full run of 109 s (both consistent with this review's results).
- Required checks not run: none.
- Artifacts: the build wrote into the temporary worktree's own `wwwroot`, and the OpenAPI document was copied into it for `check:api`. The `node_modules` link was removed first (the real `node_modules` is intact), then the worktree was removed and pruned, and the scratch files were deleted. Nothing in the working tree was created or changed by this review except this record.

### Scope assessment

Pass 3 stays inside the slice: the user's decision on the open question of Review 1, its test, its design-record line, and the blank-line fix that Review 1 listed as optional. The second `docs/DESIGN.md` sub-bullet also takes up Review 1's suggestion to record the "keep the card while a new list loads" rule there. No scope creep.

### Completion-report assessment

- Accurate: the changed files (code, test, style test, `docs/DESIGN.md`, the record); the test description; the decision as recorded in `docs/DESIGN.md` ("Application look and navigation", "Active-accounts card": while a new list loads, the card keeps the last known count; a failed read removes the card and forgets the count, so the card returns only with a new list); the verification results, which this review reproduced.
- Incomplete: it does not say that the pass was made in the review session (see the optional improvement).
- Not updated: no new commit message is proposed; the Pass 1 message does not mention the failure rule. A revised message is given below.

### Handoff

Ready to accept and proceed. Optionally, first append the note about where Pass 3 was made to the implementation record.

#### Commit proposal — Slice 04, Review 2

Include:

```
TransportManager-fe/src/components/ActiveAccountsCard.tsx
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/CreateUserDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/ReactivateUserDialog.test.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/_tokens.scss
TransportManager-fe/src/styles/listStyles.test.ts
TransportManager-fe/src/test/activeAccounts.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/04-active-accounts-card.implementation.md
docs/features/ui-restyle/slices/04-active-accounts-card.review.md
```

Do not include: the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`, which the Pass 3 `npm run build` overwrote. Nothing unexpected: `git status --untracked-files=all` shows only the files above.

Suggested commit message:

```
feat(ui-restyle): show the active-accounts card on the user list

- Aktivni nalozi card with N / 6, a note, and a decorative bar capped
  at 100 %; amber at six, red above six with the over-limit alert
- the card keeps the last count while a new filtered list loads; a
  failed read removes it until a new list arrives
- amber and red text reaches 4.5:1, checked on the compiled styles
```
