# Slice 03 — Show the user list in the new look: review record

## Review 1 - 2026-11-23 - CHANGES REQUIRED

- Base commit: `8438afc9ec150d39f4f4917e2a063f5f6d93e883` (`master`).
- HEAD reviewed: `8438afc9ec150d39f4f4917e2a063f5f6d93e883`. The branch has no commits; the slice is the uncommitted working tree.
- Implementation-record pass reviewed: Pass 1 (2026-11-23, initial).
- Manual browser script: run by the user before this review. The user reported all 14 steps as expected except:
  - steps 4 and 6: the first time each status (`Aktivni`, `Neaktivni`, `Svi`) is selected, and the first time a search is run, the page visibly jumps; later selections of the same status are steady;
  - step 10: verified by creating extra accounts up to 6 active: the button is greyed, the limit bubble shows on hover, and nothing opens. This matches the expected result.
- The user stated a preference for the jump: if it is in scope, correct it in this slice by keeping the list area's height while loading, with no old rows shown, so criterion 2 still holds.

### Verdict

**CHANGES REQUIRED.**

- Every acceptance criterion is met, and build, lint, and the full test suite pass; I reran them independently.
- The one required correction is the page jump while a new filter loads. No document defines the loading layout, so this is an open decision; the user's stated preference decides it: correct it in this slice. Part of the jump is new in this slice (see the finding).
- The look itself (colours, narrow width, 16 px text) is covered by the user's manual run; jsdom cannot check it.

### Findings

#### Required

1. **P2 — Open decision, resolved by the user as a required correction in this slice: the page jumps while the first read of a new filter loads.**
   - What happens: a status click, a search, a role or sort change, or a page change creates a new list query. When that query has no cached answer yet, TanStack Query has no data for it (`users.data` is `undefined`, because the query has no `placeholderData`). Then two things disappear at once:
     - the line `Aktivnih naloga: N` (and, at the limit, the warning under it) above the white panel, because it is inside `{list && …}` (`TransportManager-fe/src/pages/UsersPage.tsx`, the block right after the page head). The whole panel, including the filter bar the user just clicked, moves up by that line and back down when the answer arrives;
     - the table and the pager inside the panel, replaced by the one line `Učitavanje korisnika...`. The panel shrinks and then grows again.

     A later click on the same status reuses the cached answer, so nothing disappears. This matches the user's observation exactly.
   - Evidence: a temporary probe test in an isolated copy held the server answer after a click on `Neaktivni`. Before the click, the page section contained `page-head`, `Aktivnih naloga: 1`, `list-panel`; during the load, only `page-head`, `list-panel`, and the panel contained only `filter-bar` and `list-panel__status`. After going back to the cached `Aktivni`, the table showed at once with no loading line. The probe was deleted.
   - Was it present before this slice: partly.
     - On `master` the table, count line, and page buttons already collapsed to `Učitavanje korisnika...` on every uncached filter. But the filters sat above the count line, so the control the user clicked never moved; only the content below it shrank.
     - This slice moved the count line above the filter panel, so the filter bar itself now moves under the pointer. That part is new. The bordered panel also makes the collapse more visible.
   - Why it is in scope: the slice builds this filter bar, panel, and table layout, and the mockup (visual reference) shows it steady. No document defines the loading layout (`docs/DESIGN.md`, "Status filter", only requires that `Učitavanje korisnika...` shows while loading and that the previous list is never shown under a newly selected button), so the user's preference decides it.
   - Smallest correction boundary (the required outcome; the technique is the implementer's choice):
     - while an uncached read loads, the list area inside the panel (below the filter bar) keeps the height it had before the change and shows only `Učitavanje korisnika...`: no old rows, no table, no pager. Criterion 2 and the failure tests stay as they are;
     - the filter bar does not move: the space of the `Aktivnih naloga` line above the panel stays reserved while loading. Do not fill it with the previous count: today the count is unknown until the server answers, and `Novi korisnik` waits for it (`disabled={!list}`); showing an old value would change that rule. The limit warning, which appears only at the limit, may also keep its space; if the implementer leaves it out, the preview says so;
     - the first page load (no earlier height) may still grow once;
     - a permanent test proves the structural part that jsdom can see (for example that the reserved count line and the held list area are present while the read waits, with no table and no old rows); the visual steadiness goes into the manual script (status click, search, page change, each on first use).
     - Out of this correction: `Novi korisnik` turning greyed for the moment of a load is old behavior from `master` and is not part of it.

#### Open decisions

None besides the one above, which the user has decided.

#### Optional improvements

None.

### Acceptance criteria

1. **Status switch default, apply with search text and page 1, no request on the selected button.** PASS.
   - Implementation: `StatusSwitch.tsx` renders a `role="group"` named by the visible `Status` label, `aria-pressed` on each button, and skips `onChange` for the selected value; `UsersPage.tsx` `apply({ status })` takes the current form text and `changeFilters` resets page 1.
   - Tests: the controls test, "applies a newly selected status at once…" (from page 2 with typed text), "sends no request when the already selected status button is clicked", and the Tab test. The implementer's mutation of the guard was caught (reported, not rerun).
2. **No list of the previous value after a failed request under a new button; existing failure texts appear.** PASS.
   - Implementation: the query still has no `placeholderData`; `ListFailure` is unchanged.
   - Tests: the 500 and 403 tests hold the answer and check the pressed button, the loading line, no old row, and no table, then the failure text.
   - Own mutation: adding `placeholderData: (previous) => previous` made both tests fail (2 failed, 57 passed). File restored and compared byte for byte.
3. **Every filter has its visible label; sort options have no prefix.** PASS. The labels test checks the four labels in order, the plain sort options, and `Sve uloge`.
4. **Search applies only on `Pretraži`, Enter, or a filter or sort change; the clear-✕ behavior is tested.** PASS. The existing search tests pass unchanged; the field is `type="text"`, so no browser ✕ exists, and the search-field test asserts that type. The user's manual step 6 confirmed no ✕ in the real browser.
5. **`enterKeyHint="search"` and the magnifier icon.** PASS. The search-field test checks `enterkeyhint`, the hidden `lucide-search` icon, the landmark, and the `Pretraga` name.
6. **Grouped columns with every value and flag; initials hidden from screen readers.** PASS. The rewritten column test checks the 5 headings, every grouped value and flag, and that the initials are `aria-hidden` and not in the row name. Manual step 9 confirmed the look.
7. **Pager line `Prikazano {N} od {ukupno}`; page buttons work as before.** PASS. `ListPager.tsx` wraps the unchanged `Pagination`; two new pager tests plus the existing paging test.
8. **Existing user-list tests pass, adjusted only where they addressed the status dropdown.** PASS, with the user-approved deviation: the row lookups now use `getUserRow` (a row containing an element whose whole text is the username), and the column test was rewritten for the grouped columns. I compared every changed lookup in the 7 dialog test files with the base: only the lookup line changed, with no weakened assertion.
9. **Added at approval: 16 px input text at 860 px or less.** PASS on the compiled CSS (`listStyles.test.ts`) and in the user's manual step 12.

The page jump (finding 1) is not covered by any criterion; it is a required correction because the user decided it.

### Tests and verification

- What the tests prove: the switch's ARIA state, keyboard reach, the exact requests for every control, the no-request rule, no previous list under a failed new value, the labels, the search field's attributes, the grouped cells, the empty state, and the pager line.
- What they do not prove: layout and steadiness while loading (finding 1), colours, and narrow-screen rendering; jsdom applies no CSS. The user's manual run covers the look except the jump.
- Independently reproduced, in an isolated copy of `TransportManager-fe` in the scratchpad (`node_modules` linked to the repository's folder):
  - `npx tsc -b`: PASS;
  - `npx eslint .`: PASS;
  - `npx vite build` with the output sent to a folder inside the copy: PASS. `check:api` was not run in the copy, because it needs the backend OpenAPI file; no controller, DTO, or generated file changed (`git status` shows no change under `src/api/generated/`);
  - `npx vitest run`: PASS, 26 files, 467/467;
  - the probe test and the `placeholderData` mutation described above.
- Implementer-reported, not independently confirmed: `npm run build` with `check:api` in the working tree, the 10 repeated full-suite runs, mutations 1 and 3, and the timing comparison with `master`.
- Not repeated: 10 repeated runs. The slice adds a shared test helper (`src/test/userRows.ts`) but changes no timing, fixture, or concurrency setup, and my single full run passed.
- Artifacts: the copy, its build output, and the probe lived only in the scratchpad. A backup of `UsersPage.tsx` for the mutation was briefly written to the shell's `/tmp` and deleted. The copy is removed after this review. Nothing in the repository was written except this record.

### Scope assessment

- Within the slice: the user list page, the shared filter bar, switch, search field, pager, empty state, their styles and tests.
- Necessary supporting work: moving `initials` to `src/utils/initials.ts` (now used by the side menu and the table); the `getUserRow` test helper; removing the now unused `.user-filters` and `.user-actions` rules.
- Approved deviations: the exact-username row lookups; the removal of the `TRANSPORTMANAGER` line on this page.
- No scope creep found. The drivers list is untouched (Slice 10).

### Design-record placement

The empty-list decision is correctly placed. In `docs/DESIGN.md`, "Further mockup parts" is a bullet inside the section "Application look and navigation", so the plan's wording and the record's wording name the same place. It belongs there because that bullet already lists the mockup's empty-list `Poništi filtere` button as not adopted; the new sub-bullet "Empty user list" sits right under it.

### Completion-report assessment

- Accurate: the changed-file list matches `git status --untracked-files=all`; the criteria evidence matches the code and tests; the Git state is correct; the manual check was marked NOT VERIFIED, as it was then.
- Incomplete: the manual script's expected results for steps 5 and 6 did not mention that the list area collapses on the first use of a filter, and the report did not note that the count line now sits above the filter bar, which is what makes the filter bar move.
- No unsupported or contradicted claim found.

### Handoff

Return to implementation (correction pass) with one required correction:

- while the first read of a new filter, search, sort, role, or page loads, the filter bar does not move and the list area keeps its previous height, showing only `Učitavanje korisnika...` with no old rows;
- add a permanent structural test and a manual step for each kind of change;
- keep the 500 and 403 tests unchanged.

## Review 2 - 2026-11-23 - ACCEPT

- Base commit: `8438afc9ec150d39f4f4917e2a063f5f6d93e883` (`master`).
- HEAD reviewed: `8438afc9ec150d39f4f4917e2a063f5f6d93e883`. Nothing is committed; the slice is the uncommitted working tree.
- Implementation-record pass reviewed: Pass 2 (2026-11-23, correction).
- Manual browser script (Pass 2): run by the user before this review. All steps were as expected, except step 10 on the first try. `Svi` had been used earlier in that browser tab, so after the API was stopped the cached `Svi` list stayed on screen under the connection notice while its reload failed with `502`. The user then reloaded the page with the API running, stopped the API before the first `Svi` click, and step 10 matched.
- The user asked two questions: (1) do the script's earlier steps already put `Svi` in the cache before step 10, and (2) is a cached list under the connection notice old behavior or new in this slice.

### Verdict

**ACCEPT.**

- The one required correction from Review 1 (the page jumped while the first read of a new filter loaded) is done. The user's manual run confirms it for a status, a page, a search, and a connection failure. A permanent test covers the structure jsdom can see.
- Answer to question 1: no. Steps 1 to 9 never select `Svi`, and step 3 loads the page fresh, which empties the cache. Step 10's precondition ("first use of this status") is correct when the script is followed from step 3. On the first try, `Svi` must have been clicked in the same tab, outside the script, within the last 5 minutes (an unused cached list is dropped after 5 minutes).
- Answer to question 2: old behavior. `master` shows the same thing, and an automated test run against both versions confirms it. It also respects the slice's rule: the list shown belongs to `Svi` itself, not to the previously selected status.
- Not checked by automation: the visual steadiness in a real browser (jsdom computes no layout). The user's manual run covers it.

### Findings

#### Required

None.

#### Open decisions

None.

#### Optional improvements

1. **Step 10 of the manual script could state its own precondition.**
   - What happens: step 10 shows the loading-then-failure path only if `Svi` was not used in this tab since the page was last loaded. If it was, the cached `Svi` rows show under the connection notice instead, as on the user's first try. A tester who strays from the script cannot tell which result is right.
   - Suggestion, if the script is reused (for example for the drivers list in Slice 10): before stopping the API, add "If you clicked `Svi` since the page was loaded, press F5 now and wait for the list." Also add the alternative result: "If `Svi` was already in the cache, its rows stay under the notice; this is expected."
   - Possible but not confirmed: switching to the API terminal can make the browser treat the tab as hidden, if the terminal covers the whole browser window. Coming back would then reload the shown `Aktivni` list. If that reload fails with `502`, the connection notice appears before the `Svi` click. This is old behavior (TanStack Query reloads a shown list when the tab becomes visible again) and does not change step 10's result.
2. **The wording in `docs/DESIGN.md` could be more precise.** In "Status filter", the sentence "On failure no list is shown" is true only for a filter whose list is not yet cached. When a cached list is reloaded and the reload fails, today's code keeps that cached list on screen (see "Tests and verification"). The binding rule there, that the switch behaves exactly like the old dropdown and never shows a previous filter's list, holds. A clarifying half-sentence would stop the next reader from taking the cached case for a defect. This needs the user's approval, because it is a design-record edit.

### Acceptance criteria

1. **Status switch default, apply with search text and page 1, no request on the selected button.** PASS. The code is unchanged since Review 1, and the tests pass in my full run.
2. **No list of the previous value after a failed request under a new button; existing failure texts appear.** PASS.
   - The unchanged 500 and 403 tests pass, and so does the new held-height test (it runs for a list, a 500, and a 403).
   - My probe (below): under a 502 on an uncached `Svi`, neither the old `Aktivni` list nor a table is shown. Under a 502 on a cached `Svi`, only the `Svi` rows show, never the `Aktivni` rows. The user's step 10 confirmed the uncached case in the browser.
3. **Every filter has its visible label; sort options have no prefix.** PASS. Unchanged; the test passes.
4. **Search applies only on `Pretraži`, Enter, or a filter or sort change; the clear-✕ behavior is tested.** PASS. Unchanged; the tests pass.
5. **`enterKeyHint="search"` and the magnifier icon.** PASS. Unchanged; the test passes.
6. **Grouped columns with every value and flag; initials hidden from screen readers.** PASS. Unchanged; the test passes.
7. **Pager line `Prikazano {N} od {ukupno}`; page buttons work as before.** PASS. The pager moved into the list-area wrapper, and its tests pass. Manual step 6 confirmed paging.
8. **Existing user-list tests pass, adjusted only where they addressed the status dropdown.** PASS. The tests that find `Aktivnih naloga: N` by its text pass unchanged against the new always-present line.
9. **16 px input text at 860 px or less.** PASS. No field style changed in Pass 2; the style test passes.

Review 1 correction (the page jump):
- PASS for the structure. `useHeldHeight` (`src/utils/useHeldHeight.ts`) keeps the last measured height only while `users.isPending`, which is true only for a read with no cached answer, and it releases the height on any answer. The count line (`<p className="active-count">`) is always rendered, with `min-height: 1lh`, and stays empty until the count arrives. So `Novi korisnik` still waits for the server.
- The new test holds the server's answer and checks the same count-line and list-area elements, the 320 px minimum height, the loading text alone, no old row, and the release afterwards. The implementer's mutations A (height kept on failure) and B (no height kept) were reported as caught; I did not rerun them.
- The user's manual steps 5, 6, 8, and 10 confirmed the visual steadiness.

### Tests and verification

- What the tests prove: the held height and the reserved count line while an uncached read waits, their release after a list, a 500, or a 403, and all Pass 1 behavior.
- What they do not prove: the actual visual steadiness (jsdom computes no layout and the test fakes the measured height), and the 502 connection path for the held height. The user's manual run covers both.
- Independently reproduced, in isolated copies of `TransportManager-fe` in the scratchpad (`node_modules` linked to the repository's folder by a directory junction):
  - The branch copy matched the working tree file for file (`diff -r`, without `node_modules`).
  - `npx tsc -b`: PASS. `npx eslint .`: PASS. `npx vitest run`: PASS, 26 files, 471/471, one run.
  - **Cache probe.** The same temporary test was appended to `UsersPage.test.tsx` in a branch copy and in a `master` copy (`git archive master`). It runs in two variants:
    - "`Svi` used before": `Svi` is shown and cached, then `Aktivni` is selected, then every list read answers `502`, then `Svi` is selected. Result on both versions: the connection notice appears, the cached `Svi` rows and the table stay, the `Aktivni` rows are absent, and there is no loading line.
    - "`Svi` not used before": the same failure on the first `Svi` selection. Result on both versions: the notice appears with no table.
    - Both variants passed on both versions. Negative control: flipping the "cached rows stay" assertion made that variant fail on the branch, so the probe checks something real.
  - Code evidence for the same answer: on both `master` and the branch, `UsersPage.tsx` renders the failure (`users.isError`) and the list (`users.data`) independently. A failed reload of a cached query keeps its data, and `ListFailure` renders nothing for a connectivity failure, because the shared notice handles it. This slice did not change `ConnectionNotice.tsx`, `SessionLifetimeMonitor.tsx`, `queryClient.ts`, or `requestFailure.ts`. The query client uses TanStack Query defaults for keeping data: an unused list is dropped after 5 minutes, and a shown list reloads when the tab becomes visible again.
  - Cache contents during the script: only `UsersPage.tsx` reads the user list, and its cache key contains status, search, role, sort, and page. Steps 4 to 9 read `Aktivni` page 1, `Neaktivni` pages 1 and 2, and `Aktivni` with the search `neaktivan`. The cache is in memory only, so step 3's typed URL starts with an empty cache, and signing out clears it as well.
- Implementer-reported, not independently confirmed: `npm run build` with `check:api` in the working tree, mutations A and B, and the five full-suite runs.
- The implementer reported that 2 of their 5 full runs failed. Every failure was a timeout, during runs about 4 times slower than normal, and mostly in session tests this slice does not touch. 4 of them were older tests in `UsersPage.test.tsx`, a file this slice changed only in its row lookups. I did not reproduce a failure: my one full run passed. I did not run 10 repeated runs, because Pass 2 changes no shared fixture, timing, or concurrency setup. Its height fake is a per-test spy that is restored after each test. This stays a limitation of the evidence, not a finding.
- Artifacts: both copies, their `tsc` build-info files, and the probe lived only in the scratchpad. I removed the junctions first, then deleted the copies, and the repository's `node_modules` was still intact afterwards. `git status --untracked-files=all` lists the same 23 entries as at the start. Nothing in the repository was written except this record.

### Scope assessment

- Pass 2 stayed inside the required correction: the count line, the list-area wrapper, `useHeldHeight`, two style rules, and tests.
- Putting `useHeldHeight.ts` in `src/utils/` follows the existing `useUserWriteOutcome.ts`. It is a supporting change, not scope creep.
- The cached list under the connection notice is old behavior and was correctly left unchanged.

### Completion-report assessment

- Accurate: the changed-file list, the description of when the height is held and released, the left-out items (the limit warning's space and the first page load), and the Git state.
- Slightly incomplete: step 10's "This is the first use of this status" is correct for the script as written, but it does not say what the tester sees if `Svi` was already used (optional improvement 1).
- The report states openly that its conclusion about the failed full runs (machine load) was not proven by a run of the pre-pass code at the same time.
- No unsupported or contradicted claim found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 03, Review 2

Include (from `git status --untracked-files=all`):

```
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/ReactivateUserDialog.test.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/components/EmptyState.tsx
TransportManager-fe/src/components/ListPager.tsx
TransportManager-fe/src/components/SearchField.tsx
TransportManager-fe/src/components/StatusSwitch.tsx
TransportManager-fe/src/layouts/AppLayout.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.ts
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/test/userRows.ts
TransportManager-fe/src/utils/initials.ts
TransportManager-fe/src/utils/useHeldHeight.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/03-user-list-in-new-look.implementation.md
docs/features/ui-restyle/slices/03-user-list-in-new-look.review.md
```

Do not include:
- `TransportManager-be/TransportManager.Api/wwwroot/`: the ignored build output written by `npm run build`.
- The manual script's files outside the repository (`C:\Temp\tm-backup`, `C:\Temp\add_inactive_users.py`). Confirm that the database was restored, as script step 12 describes.

Unexpected items: none found.

Suggested commit message:

```
feat(ui-restyle): show the user list in the new look

- page head, shared filter bar with labels, Aktivni/Neaktivni/Svi status
  switch, search field with magnifier and enterKeyHint, grouped table
  columns, pager line, and empty state
- keep the filter bar and list area steady while an uncached read loads
- shared list parts for the driver and vehicle lists
```
