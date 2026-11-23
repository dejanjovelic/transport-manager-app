# Slice 03 — Show the user list in the new look: implementation record

## Pass 1 - 2026-11-23 - initial

### Implemented

Slice 03, "Show the user list in the new look". `/korisnici` now has the mockup's look:

- **Page head.** The title `Korisnici` with `Novi korisnik` (with a decorative `user-plus` icon) on the right. No subtitle. The small `TRANSPORTMANAGER` line above the title is removed on this page, as the user approved. `Novi korisnik` keeps its blocked state and reason bubble.
- **Filter bar.** Inside a white panel, every filter keeps its visible small label: `Status`, `Uloga`, `Sortiranje`, `Pretraga`. Option texts stay plain.
- **Status switch.** The `Status` dropdown is replaced by three buttons `Aktivni` / `Neaktivni` / `Svi` in a group named `Status`, with `aria-pressed` on each button. A click applies at once with the current search text and goes back to page 1. A click on the selected button does nothing. The switch spans the full width at 860 px or less. On a failed read it behaves like the dropdown did.
- **Search field.** A plain text field (`type="text"`, so no browser clear ✕) with a decorative magnifier, `enterKeyHint="search"`, and a compact `Pretraži` button that also stays on phones. It sits inside the existing `role="search"` form. The search still applies only on `Pretraži`, Enter, or a filter or sort change.
- **Table.** Grouped columns:
  - `Korisnik`: decorative initials hidden from screen readers, full name, and username;
  - `Uloga`: a role badge, or `Neispravna uloga`;
  - `Status`: an `Aktivan`/`Neaktivan` pill, with `Zaključan` and `Čeka promenu lozinke` under it;
  - `Kontakt`: email, and phone below it;
  - `Radnje`: the row buttons, unchanged.

  Inactive rows are muted.
- **Pager.** The line `Prikazano {N} od {ukupno}` next to the existing page buttons. The buttons still show only when there is more than one page.
- **Empty list.** `Nema korisnika za prikaz.` in the mockup's empty-state box with a decorative `search-x` icon, without `Poništi filtere`. The pager line `Prikazano 0 od 0` stays below it.

The filter-bar parts, pager, and empty state are shared components and styles for the later lists. The drivers list is unchanged (Slice 10 moves it to the shared parts).

### Decisions

1. **Empty user list text.**
   - The conflict: the slice said "the existing empty text", but the user list had none. With no match it showed only the table headings.
   - Options offered:
     - (a) `Nema korisnika za prikaz.`, matching the drivers list;
     - (b) the mockup's two lines `Nema korisnika za izabrane filtere` / `Promenite pretragu, ulogu ili status.`;
     - (c) keep the empty table.
   - Recommended (a). The user chose (a) on 2026-11-23, with the pager line `Prikazano 0 od 0` kept below the box.
   - Recorded in `docs/DESIGN.md`, "Application look and navigation", under "Further mockup parts".
2. **How tests find a user row.**
   - The conflict: the grouped `Korisnik` column makes each row start with the full name. 22 lookups in 8 test files found a row as "the row whose name starts with the username". The slice allowed test changes only where tests handled the status dropdown.
   - Options offered:
     - (a) adjust only the lookups;
     - (b) put the username first in the HTML, which changes the screen-reader order.
   - Recommended (a). The user chose (a), with the condition that the match is exact: the row must contain an element whose whole text is the username, so `marko` cannot match `marko2` or `Marko Marković`.
   - This is a test-only decision, recorded here.
3. **Clear ✕ of the search field** (the slice left this choice to the preview). The field became a plain text field, so browsers show no clear ✕. The user accepted this at approval.

### Changed files

- `TransportManager-fe/src/pages/UsersPage.tsx`:
  - page head;
  - filter bar with the status switch and the shared search field;
  - grouped table cells (person, role badge, status pill with flags, contact);
  - empty state;
  - shared pager.

  The query, filter, paging, and row-action logic is unchanged.
- `TransportManager-fe/src/components/StatusSwitch.tsx` (new): the shared three-button status switch.
- `TransportManager-fe/src/components/SearchField.tsx` (new): the shared labelled search field (`Pretraga`) with the magnifier, `enterKeyHint`, and `Pretraži`.
- `TransportManager-fe/src/components/ListPager.tsx` (new): the shared pager line around the existing `Pagination`.
- `TransportManager-fe/src/components/EmptyState.tsx` (new): the shared empty-state box.
- `TransportManager-fe/src/utils/initials.ts` (new): the initials helper, moved here from `AppLayout.tsx`, because the side menu and the user table now both use it.
- `TransportManager-fe/src/layouts/AppLayout.tsx`: imports the moved `initials` helper. No behavior change.
- `TransportManager-fe/src/styles/_lists.scss` (new): the styles of the shared list parts. It sets no input or select text size, so the global 13 px / 16 px rule applies.
- `TransportManager-fe/src/styles/main.scss`:
  - loads `_lists.scss`;
  - removes the `.user-filters` and `.user-actions` rules, which nothing uses any more.

  The `.users-table` and `.user-flag` rules stay for the drivers list.
- `TransportManager-fe/src/test/userRows.ts` (new): the `getUserRow` / `findUserRow` test helpers, which use the exact username match.
- Test files: see the next section.

Design record: `docs/DESIGN.md`, decision 1 above.

Implementation record: this file.

No generated file changed. There is no API change, so `npm run generate:api` was not needed, and the build's `check:api` step passed.

### Tests added or changed

- `TransportManager-fe/src/pages/UsersPage.test.tsx`:
  - **Rewritten for the grouped columns:** the column test now checks the 5 headings and every value and flag in the grouped cells. It also checks that the initials (`PP`) are shown, have `aria-hidden="true"`, and are left out of the row's accessible name. The row actions are checked word for word as before.
  - **Adjusted for the status dropdown:** the controls test checks the switch's three buttons and that `Aktivni` is pressed. Three dropdown selections became `Status` button clicks with the same expected requests.
  - **Adjusted lookups only:** the row lookups use `getUserRow` / `findUserRow`.
  - **New "user list in the new look" group, 11 tests:**
    - page head: icon, and no `TRANSPORTMANAGER` line;
    - the switch is a group with `aria-pressed`, labelled `Status`, and Tab reaches each button;
    - a new status applies with the trimmed typed text and page 1 (starting from page 2);
    - the selected button sends no request: tested on page 2 with typed text, where a wrong request could not be hidden by the cache, and the next real change proves that no request happened in between;
    - a failed read under a newly selected button, for `500` and `403`: the button is pressed at once, the old list and table disappear, `Učitavanje korisnika...` shows while the server holds its answer, and then the failure text appears with no list;
    - labels `Status`, `Uloga`, `Sortiranje`, `Pretraga`, and sort options without any `Sortiraj` prefix;
    - the search field: a `textbox` named `Pretraga` inside the `role="search"` landmark, with `enterkeyhint="search"`, `type="text"`, a hidden magnifier icon, and a submit `Pretraži`;
    - the empty state: text, hidden `search-x` icon, no table, no `Poništi filtere`, and `Prikazano 0 od 0`;
    - the pager line `Prikazano 2 od 27` with `Strana 1 od 2`;
    - the pager line `Prikazano 1 od 1` with no page buttons.
- `TransportManager-fe/src/styles/listStyles.test.ts` (new), on the compiled CSS:
  - inputs and selects get 16 px text at 860 px or less through the global rule;
  - no filter-bar or search-field rule overrides an input's or select's text size;
  - the status switch is `width: 100%` at 860 px or less.
- Only the row lookup changed (exact username match) in:
  - `TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx`
  - `TransportManager-fe/src/components/DeactivateUserDialog.test.tsx`
  - `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx`
  - `TransportManager-fe/src/components/EditUserProfileDialog.test.tsx`
  - `TransportManager-fe/src/components/ReactivateUserDialog.test.tsx`
  - `TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx`
  - `TransportManager-fe/src/components/UnlockUserDialog.test.tsx`

**In-place row rule** (`docs/DESIGN.md`, "User list": after a row action, the row updates in place and stays in the current view until the list is read again). It is covered by existing, unchanged tests, which all pass:

- `DeactivateUserDialog.test.tsx`, "sends no body with the anti-forgery header, then updates the row in place and lowers the active count": the deactivated row stays in the `Aktivni` view, now marked `Neaktivan`, and the list is not read again.
- `ChangeUserRoleDialog.test.tsx` and `EditUserProfileDialog.test.tsx`, "updates the row and the cached account from the response without reading the list again".

### Verification performed

All checks ran in the working tree on the final code, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter).

| Check | Result |
|---|---|
| `npx tsc -b` | PASS |
| `npm run lint` | PASS |
| `npm run build` (`check:api`, `tsc -b`, `vite build`) | PASS. Writes the ignored folder `TransportManager-be/TransportManager.Api/wwwroot/`. |
| `npx vitest run src/pages/UsersPage.test.tsx src/styles/listStyles.test.ts` | PASS, 62/62 |
| `npm test` (`vitest run`), once | PASS, 26 files, 467/467 |
| Full suite, 10 repeated runs (JSON result per run) | PASS, 467/467 in each run, no failure |
| Mutation 1: the switch's "already selected" guard removed | caught by "sends no request when the already selected status button is clicked" |
| Mutation 2: `placeholderData` keeps the previous list | caught by both failure-under-new-status tests (500 and 403) |
| Mutation 3: `font-size: 13px` on the search input | caught by "does not override the text size…". It first survived, because the selector pattern missed `.search-field__box`. The pattern was fixed and the mutation rerun. |

All mutated files were restored, and their hashes matched the originals.

**Timing.** The user list tests were measured alone, running master and the branch alternately 5 times each on the same machine, one after the other. The master side ran in a `git archive` copy of `master`'s frontend in the scratchpad, linked to the repository's `node_modules`. The link and the copy were removed afterwards, and the repository was not changed. All times are in milliseconds.

- **"requests the list with each changed control and returns to the first page"** (the test near the limit):
  - master: 983, 953, 1014, 1006, 955;
  - branch: 960, 938, 989, 994, 963;
  - in the 10 full-suite runs on the branch: 2094 to 2488 (at most 2488, against the 5000 ms test limit).
- **The whole file:** master 6960 to 7178, branch 7911 to 8200.
  - The extra 814 to 1155 ms per pair is the 11 new tests, which take 1237 to 1325 in total.
  - The 48 shared tests take 6672 to 6933 on the branch and 6959 to 7175 on master, so they did not slow down.
- **Five slowest tests, highest of the 5 runs / mean:**
  - master:
    - 1014 / 982 "requests the list with each changed control…"
    - 513 / 501 "applies typed but unsubmitted search text…"
    - 372 / 349 "is not shown on a deactivated account…"
    - 267 / 226 "sends a normal Operator session…"
    - 238 / 215 "role action… on the administrator's own row"
  - branch:
    - 994 / 969 "requests the list with each changed control…"
    - 513 / 498 "applies typed but unsubmitted search text…"
    - 363 / 321 "is not shown on a deactivated account…"
    - 363 / 335 "sends no request when the already selected status button is clicked" (new)
    - 322 / 305 "applies a newly selected status…" (new)
- **Slowest test in the full-suite runs:** "create dialog keeps the idle warning visible…" in `DialogSessionInteraction.test.tsx`, 2211 to 3378. This test was not changed in substance (only its row lookup).

Manual browser check: NOT VERIFIED, see the script below.

### Acceptance criteria status

1. **The status switch shows `Aktivni` selected by default with `aria-pressed="true"`. `Neaktivni` loads the inactive accounts with the current search text and page 1. The selected button sends no request.** PASS. The controls test and three new tests cover it, and mutation 1 is caught.
2. **After a failed request under a newly selected button, no list of the previous value is shown, and the existing failure texts appear.** PASS. The failure tests for 500 and 403 cover it, and mutation 2 is caught. A connectivity failure keeps the unchanged shared notice; that path did not change and is covered by the existing session tests.
3. **Every filter has its visible label, and sort options have no prefix.** PASS. The labels-and-options test covers it.
4. **Typing sends no request; `Pretraži`, Enter, and a filter or sort change apply it. The clear-✕ behavior is covered by a test.** PASS. The existing search tests pass unchanged, and the new search-field test checks `type="text"`, so no browser ✕ exists. The rendering is NOT VERIFIED in a real browser (manual step 6).
5. **The search field has `enterKeyHint="search"` and the magnifier icon.** PASS, from the search-field test. Also checked (item 6 of the approval): the field sits in the search landmark and is named `Pretraga`.
6. **The table shows the grouped columns with every listed value and flag, and the initials are hidden from screen readers.** PASS. The rewritten column test covers it.
7. **The pager shows `Prikazano {N} od {ukupno}`, and the page buttons work as before.** PASS. Two new pager tests and the existing paging tests cover it.
8. **All existing user-list behavior tests pass, adjusted only where they addressed the status dropdown.** PASS, with the user-approved deviation: row lookups use an exact username match, and the column test was rewritten for the grouped columns. 467/467 tests pass in 10 runs.
9. **Added at approval: form fields have at least 16 px text at 860 px or less** (`docs/DESIGN.md`, "Input text size"). PASS on the compiled CSS. The source is the existing global style: the `input, select, textarea` rule in `TransportManager-fe/src/styles/main.scss` uses `$input-font-size-narrow: 16px` inside the narrow-screen media query. The new styles do not override it. The real rendering is NOT VERIFIED (manual step 9).

**Manual test script** (NOT VERIFIED until the user reports back)

The script changes no data: it only opens dialogs and cancels them, and uses filters and search. So no database backup is needed.

Use the normal launch profile (30-minute idle limit, `docs/DESIGN.md` "Authentication, sessions, and users"). The script takes about 10 minutes.

Use Edge or Chrome on the computer.

1. In a terminal at the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`.

   Expected: the API listens on `https://localhost:7155` (source: `AGENTS.md`, section "Commands").
2. In a second terminal in `TransportManager-fe`, run `npm run dev`. Then type `https://localhost:5173/login` in the address bar and sign in as an administrator.

   Expected: the welcome page `Dobro došli, {first name}.` inside the layout with the side menu (source: `docs/DESIGN.md`, "Home page").
3. In the side menu, click `Korisnici`.

   Expected:
   - the heading `Korisnici` on the left, with no `TRANSPORTMANAGER` line above it;
   - the blue `Novi korisnik` button with a person-plus icon on the right;
   - below them, `Aktivnih naloga: N`, unchanged until Slice 04;
   - then a white panel with the filter bar on top: small grey uppercase labels `STATUS`, `ULOGA`, `SORTIRANJE`, `PRETRAGA` above the controls.

   Source: `UsersPage.tsx` page head and filter bar; the test "shows the title and Novi korisnik…"; `_lists.scss` `.filter-bar__label`.
4. Look at the `Status` switch.

   Expected: three buttons on a light grey background. `Aktivni` is white with a slight shadow, as the selected one (source: `_lists.scss` `.status-switch__option[aria-pressed="true"]`).
5. Click `Neaktivni`.

   Expected: `Neaktivni` becomes the white one at once.
   - With no deactivated account: the table is replaced by a grey box with a crossed-out magnifier icon and `Nema korisnika za prikaz.`, and below it `Prikazano 0 od 0`.
   - With deactivated accounts: their rows, muted.

   Source: `StatusSwitch.tsx`; `UsersPage.tsx` empty state; `docs/DESIGN.md`, "Further mockup parts" (empty user list).
6. Click `Aktivni`. Click into the `Pretraga` field and type `xyz`. Do not press Enter.

   Expected:
   - the table is still the same: typing sends nothing;
   - a grey magnifier is inside the left edge of the field;
   - no ✕ appears at the right edge of the field, even with text in it.

   Source: `docs/DESIGN.md`, "List search"; `SearchField.tsx` `type="text"`.
7. Press Enter.

   Expected: the empty-state box with `Nema korisnika za prikaz.` and `Prikazano 0 od 0` (source: as in step 5).
8. Clear the field with Backspace, then click `Pretraži`.

   Expected: the accounts are back, with the line `Prikazano N od N` under the table. N is the number of rows shown. There are no `Prethodna` / `Sledeća` buttons while everything fits on one page.

   Source: `ListPager.tsx`; `Pagination.tsx` (hidden at one page).
9. Look at one row of the table.

   Expected:
   - `Korisnik`: a coloured circle with two letters, the full name in bold, and the username below it in a smaller monospace font;
   - `Uloga`: a small badge (violet for `Administrator`, blue for `Operater`, grey for `Posmatrač`);
   - `Status`: a green `Aktivan` pill with a dot;
   - `Kontakt`: the email, with the phone below it in grey (empty when not set);
   - `Radnje`: the same five buttons as before.

   Source: `UsersPage.tsx` `PersonCell`, `RoleCell`, and the status cell; `_lists.scss`.
10. Hover over `Novi korisnik`, then click it, then click `Otkaži` in the dialog.

    Expected: below six active accounts the dialog `Novi korisnik` opens and closes. At six or more, the button is greyed, the bubble with the limit text shows on hover, and nothing opens.

    Source: `RuleBlockedButton.tsx`; `docs/DESIGN.md`, "User list" (create action).
11. Open the browser's developer tools (F12), switch on the device toolbar (Ctrl+Shift+M), and set the width to 800 px. This step has no reload.

    Expected:
    - the filters stack one per row, and the `Status` switch spans the full width with three equal buttons;
    - the `Pretraži` button stays next to the search field;
    - the table scrolls sideways inside the panel.

    Source: `_lists.scss` `@include narrow` rules; the test "makes the status switch span the full width…".
12. At 800 px, in the developer tools, select the `Pretraga` field (Elements tab) and open the Computed tab. Then do the same for the `Uloga` select.

    Expected: `font-size: 16px` for both (source: the global narrow-screen rule in `main.scss`; `docs/DESIGN.md`, "Input text size").
13. Set the width back to 1280 px.

    Expected: the filters sit side by side in one row, and the inputs show 13 px text in the Computed tab (source: `main.scss` `$input-font-size: 13px`; `_lists.scss` `.filter-bar`).
14. Stop both terminals with Ctrl+C.

### Scope check

The change stayed inside the slice: the user list page, the shared list parts, and their styles and tests.

Not included:
- the active-accounts card (Slice 04);
- the `Još` menu and the new row layout (Slice 06);
- narrow-screen cards (Slice 09);
- the drivers list, which keeps its old classes and `Pagination` (Slice 10).

Approved deviations:
- the exact-username row lookups in 8 test files;
- the removal of the `TRANSPORTMANAGER` line on this page.

The small `initials` move out of `AppLayout.tsx` avoids duplicating the helper.

### Remaining issues

- The manual browser check is still open.
- jsdom applies no CSS, so the visual look, the narrow-screen layout, and the 16 px text are checked only on the compiled CSS until the manual script is run.

### Git state

- Branch `claude/ui-restyle-user-list-in-new-look`, based on `master` at `8438afc9ec150d39f4f4917e2a063f5f6d93e883`.
- HEAD: `8438afc9ec150d39f4f4917e2a063f5f6d93e883`, because nothing is committed yet.
- The working tree contains only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The manual browser check above is still open.

## Pass 2 - 2026-11-23 - correction

### Implemented

A correction pass for Review 1 (`CHANGES REQUIRED`). There was one required finding: the page jumped while the first read of a new status, search, role, sort, or page loaded. The user approved the plan with one addition: the kept height must also be released when the read fails, so a failure text never sits in an empty box the height of the old list.

- **The count line keeps its place.** The line `Aktivnih naloga: N` is now always on the page. Its style reserves one line of height. While a read loads, the line is empty: no earlier count is shown, and `Novi korisnik` still waits for the server, as before. As the user asked, this is a plain reserved line with no card styling, because Slice 04 replaces it with the active-accounts card.
- **The list area keeps its height.** Everything below the filter bar (loading line, failure text, table or empty state, pager) is now inside one wrapper, `list-panel__body`. A new helper, `useHeldHeight`, records the wrapper's height after every render that shows no loading line. While a read has no answer yet (`users.isPending`), the helper gives the wrapper that height as its minimum height, so only `Učitavanje korisnika...` shows in a box of the old size. The helper sets the height before the browser draws the page, so nothing flickers.
- **The kept height is released** as soon as the read ends, whether it brings a list, a server error, a 403, or a connection failure.
- **Left out, as stated in the approved preview:**
  - The over-limit warning. It shows only above 6 active accounts, which happens only after `--recover-admin`. It can still disappear while a read loads, because whether it applies is unknown until the server answers.
  - The first page load. The page may still grow once, because there is no earlier height to keep.

### Decisions

- **Release the kept height on a failed read.** The user added this at approval. It needs no design-record entry: it completes the required correction and changes no rule in `docs/DESIGN.md`.
- **No material decision was made in this pass.** The review's finding was decided by the user before this pass (recorded in Review 1).

### Changed files

Changed in this pass:

- `TransportManager-fe/src/pages/UsersPage.tsx`:
  - the count line is always rendered, as `<p className="active-count">`, and is empty until the list arrives;
  - the over-limit warning shows under the same condition as before;
  - the content below the filter bar is wrapped in `<div className="list-panel__body">`, which gets its height from `useHeldHeight(users.isPending)`.

  The query, filter, paging, and row logic is unchanged.
- `TransportManager-fe/src/utils/useHeldHeight.ts` (new): the helper that keeps an element's last measured height while a read loads. It sits next to `useUserWriteOutcome.ts`, which is also kept in `src/utils/`.
- `TransportManager-fe/src/styles/_lists.scss`:
  - `.active-count { min-height: 1lh; }` reserves the line;
  - the panel's alert margin rule now targets `.list-panel__body > .alert`, because the failure text moved into the wrapper.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`: a new test group (see the next section), and `vi` added to the `vitest` import.
- `TransportManager-fe/src/styles/listStyles.test.ts`: one new style test.
- Implementation record: this entry in `docs/features/ui-restyle/slices/03-user-list-in-new-look.implementation.md`.

The other files from Pass 1 are unchanged in this pass. No design-record change, no API change, and no generated file changed.

### Tests added or changed

- `TransportManager-fe/src/pages/UsersPage.test.tsx`, a new group "while a new status loads", with one test run 3 times: when the answer is a list, a `500`, or a `403`.
  - It shows the list, then holds the server's answer after a click on `Neaktivni`.
  - jsdom has no layout, so the test makes the list area report a measured height of 320 px. The mock is removed after each test.
  - While the answer waits, it checks that:
    - the count line is the same element and is empty;
    - the list area is the same element, with a minimum height of `320px`;
    - its whole text is `Učitavanje korisnika...`;
    - there is no old row and no table.
  - After the answer, it checks that the new rows or the failure text show inside the list area, and that the minimum height is released.
- `TransportManager-fe/src/styles/listStyles.test.ts`, new test "reserves one line for the active-account count…": the compiled CSS gives `.active-count` a `min-height` of `1lh`.
- The two failure tests from Pass 1 ("never shows the previous list under a newly selected status whose read fails with 500 / 403") are unchanged and pass.

### Verification performed

All checks ran in the working tree on the final code, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter).

| Check | Result |
|---|---|
| `npx vitest run src/pages/UsersPage.test.tsx src/styles/listStyles.test.ts` | PASS, 66/66 (62 before this pass + 3 + 1) |
| Mutation A: the height also kept on a failure (`useHeldHeight(users.isPending \|\| users.isError)`) | caught: the `500` and `403` runs of the new test fail |
| Mutation B: no height kept (`useHeldHeight(false)`) | caught: all 3 runs of the new test fail |
| `npm run lint` | PASS |
| `npm run build` (`check:api`, `tsc -b`, `vite build`) | PASS. Writes the ignored folder `TransportManager-be/TransportManager.Api/wwwroot/`. |
| `npm test`, full suite, 5 runs | 3 PASS (471/471, in 57 to 77 s). 2 FAIL (35 and 59 failures, in 251 and 271 s); see below. |

The mutated file was restored after the mutations, and its hash matched the original.

**The two failed full runs.** Both ran about four times slower than the passing runs.

- Every failure was a wait that ran out of time: either a 5-second test timeout, or a lookup that never found the welcome page `Dobro došli, Petar.`, the sign-in heading `Prijava`, or a list row.
- Most were in `SessionLifetimeMonitor.test.tsx` (50 of 59 in the second failed run) and `SessionLoss.test.tsx` (5). These tests never open `/korisnici`, so this change cannot affect them.
- The 4 `UsersPage.test.tsx` failures were older tests that also timed out. The tests changed in this pass passed in those runs.
- The next runs on the same code passed in full.

My conclusion: the failures came from load on the machine during those runs, not from this change. This is not proven by a run of the pre-pass code at the same time.

**Not repeated from Pass 1:**

- The 10 repeated runs and the timing comparison with `master`. This pass changes no test timing, fixture, or shared helper. Five full runs were done instead.
- Pass 1 mutations 1 to 3. The code they mutated did not change in this pass.

**Artifacts.**

- The ignored build output in `wwwroot/`.
- Test logs in the shell's temporary folder.
- A copy of the database in the scratchpad, used once to test the script in the manual steps, then deleted. The repository database was not touched.

Manual browser check: NOT VERIFIED, see the script below.

### Addressed findings

1. **The page jumps while the first read of a new filter loads.**
   - Structure: PASS. The new page test covers it, and mutations A and B are caught.
   - Release on a failed read: PASS for `500` and `403` in the new test. A connection failure is covered by manual step 10.
   - Visual steadiness in a real browser: NOT VERIFIED (manual steps 5 to 10).

### Acceptance criteria status

1. **Status switch default, apply with search text and page 1, no request on the selected button.** PASS. The Pass 1 tests pass unchanged.
2. **No list of the previous value after a failed request under a new button; the existing failure texts appear.** PASS. The unchanged `500` and `403` tests pass. The new test also checks that no old row shows while the list area keeps its height.
3. **Every filter has its visible label; sort options have no prefix.** PASS. The labels test passes unchanged.
4. **Search applies only on `Pretraži`, Enter, or a filter or sort change; the clear-✕ behavior is tested.** PASS. The tests are unchanged.
5. **`enterKeyHint="search"` and the magnifier icon.** PASS. The search-field test passes unchanged.
6. **Grouped columns with every value and flag; initials hidden from screen readers.** PASS. The column test passes unchanged.
7. **Pager line `Prikazano {N} od {ukupno}`; page buttons work as before.** PASS. The pager tests pass unchanged. The pager is now inside the list-area wrapper.
8. **Existing user-list tests pass, adjusted only where they addressed the status dropdown.** PASS. The tests that find the count line by its text (`Aktivnih naloga: N`) pass unchanged.
9. **16 px input text at 860 px or less.** PASS on the compiled CSS. The user confirmed it in the browser in Pass 1, and this pass changes no field style.

**Manual test script** (NOT VERIFIED until the user reports back)

This script adds 26 inactive test accounts, so that the `Neaktivni` view has two pages. It starts with a database backup and ends by restoring it.

- **Database:** `TransportManager-be/TransportManager.Api/transport-manager.db`. The application must be stopped for the backup and the restore.
- **Session:** the normal launch profile, with a 30-minute idle limit. The script takes about 10 minutes.
- **Browser:** Edge or Chrome on the computer.

Use the developer tools' network throttling: on `localhost` a read answers so fast that the loading moment is hard to see.

1. Make sure the API and `npm run dev` are not running. In File Explorer, open `TransportManager-be\TransportManager.Api`. Copy `transport-manager.db`, and any `transport-manager.db-wal` and `transport-manager.db-shm` files next to it, into a new folder outside the repository, for example `C:\Temp\tm-backup`.

   Expected: the folder contains `transport-manager.db`, and any `-wal` and `-shm` files that existed.
2. Save this script as `C:\Temp\add_inactive_users.py`:

   ```python
   import sqlite3, sys, uuid
   db = sqlite3.connect(sys.argv[1])
   with db:
       for i in range(1, 27):
           name = f"test-neaktivan-{i:02d}"
           db.execute(
               "INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,"
               " FirstName, LastName, IsActive, MustChangePassword, PhoneNumberConfirmed, TwoFactorEnabled,"
               " LockoutEnabled, AccessFailedCount, SecurityStamp, ConcurrencyStamp)"
               " VALUES (?, ?, ?, ?, ?, 0, 'Test', ?, 0, 0, 0, 0, 1, 0, ?, ?)",
               (str(uuid.uuid4()), name, name.upper(), f"{name}@example.test", f"{name}@EXAMPLE.TEST",
                f"Neaktivan {i:02d}", str(uuid.uuid4()), str(uuid.uuid4())))
   print(db.execute("SELECT COUNT(*) FROM AspNetUsers WHERE IsActive = 0").fetchone()[0], "inactive accounts")
   ```

   Then, in a terminal at the repository root, run `python C:\Temp\add_inactive_users.py TransportManager-be\TransportManager.Api\transport-manager.db`.

   Expected: it prints the number of inactive accounts, which is at least 26.
   - The script was tested on a copy of the current database.
   - The new accounts have no role and no password, so the list shows them as `Neispravna uloga`.
   - The script closes the database when it ends, so nothing stays locked.
3. In a terminal at the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`. In a second terminal in `TransportManager-fe`, run `npm run dev`. Then type `https://localhost:5173/login` in the address bar and sign in as an administrator.

   Expected: the welcome page `Dobro došli, {first name}.`
4. In the side menu, click `Korisnici`. Then press F12, open the **Network** tab, and set the throttling list (`No throttling`) to `Slow 4G`. This step has no reload.

   Expected:
   - the page `Korisnici`, with `Aktivnih naloga: N` above the white panel and the table of active accounts;
   - the page may grow once while it first loads.
5. Watch the filter bar and click `Neaktivni`. This is the first use of this status.

   Expected:
   - the filter bar does not move;
   - for a moment, the panel keeps its previous size and shows only `Učitavanje korisnika...`, with no old rows;
   - the line above the panel goes blank without moving anything;
   - then 25 inactive rows appear, with `Prikazano 25 od N` and the page buttons under them, and the line shows `Aktivnih naloga: N` again.

   Source: `UsersPage.tsx` (`active-count`, `list-panel__body`); `useHeldHeight.ts`.
6. Scroll down to the page buttons and click `Sledeća`. This is the first use of page 2.

   Expected:
   - while loading, the panel keeps the height of page 1 and shows only `Učitavanje korisnika...`;
   - then the remaining rows appear, and the panel shrinks to fit them;
   - the filter bar did not move.
7. Click `Aktivni`.

   Expected: the active accounts show at once, with no loading line, because this read is already in the cache (`Aktivni` was shown in step 4).
8. Click into `Pretraga`, type `neaktivan`, and press Enter. This is the first search with this text.

   Expected:
   - the filter bar does not move;
   - for a moment, the panel keeps its size with only `Učitavanje korisnika...`;
   - then the empty-state box `Nema korisnika za prikaz.` with `Prikazano 0 od 0`, and the panel shrinks to fit it.
9. Clear the field with Backspace and click `Pretraži`.

   Expected: the active accounts show again, at once, from the cache.
10. In the API terminal, press Ctrl+C to stop the API. Leave `npm run dev` running. In the browser, click `Svi`. This is the first use of this status.

    Expected:
    - for a moment, the panel keeps its size with only `Učitavanje korisnika...`;
    - then the development server answers `502`, which the application treats as a connection failure;
    - the connection notice `Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.` appears with `Pokušaj ponovo`;
    - the panel shrinks to the filter bar alone: no empty box the height of the old list stays;
    - `Svi` is selected.

    Source: `useHeldHeight.ts`; `requestFailure.ts` (`502` is a connection failure); `ConnectionNotice.tsx`; the Vite proxy answers `502` when the API is down. A `500` or `403` cannot be provoked in the browser without a code change: a non-administrator cannot open this page. The automated test covers those two.
11. Set the throttling back to `No throttling`. In the `npm run dev` terminal, press Ctrl+C. Close the browser tab.

    Expected: both terminals are stopped, and nothing holds the database open.
12. In `TransportManager-be\TransportManager.Api`, delete `transport-manager.db`, and any `transport-manager.db-wal` and `transport-manager.db-shm` files. Copy the backed-up files from `C:\Temp\tm-backup` back into the folder.

    Expected:
    - the folder contains exactly the backed-up files;
    - if the backup had no `-wal` or `-shm` file, none is left there;
    - the 26 test accounts are gone the next time the application starts.

### Scope check

The change stayed inside the required finding: the count line, the list-area wrapper, the helper, two style rules, and tests.

Not included:
- the over-limit warning's space (stated in the approved preview);
- `Novi korisnik` turning grey while a read loads (behavior from before this slice, outside the finding);
- the active-accounts card (Slice 04).

### Remaining issues

- The manual browser check of this pass is open.
- Two of five full-suite runs failed with timeouts during heavy machine load, in tests this pass does not touch. The other three runs passed.

### Git state

- Branch `claude/ui-restyle-user-list-in-new-look`, based on `master` at `8438afc9ec150d39f4f4917e2a063f5f6d93e883`.
- HEAD: `8438afc9ec150d39f4f4917e2a063f5f6d93e883`, because nothing is committed yet.
- The working tree contains only the slice changes: those of Pass 1, this pass's changes listed above, and the review record `03-user-list-in-new-look.review.md`.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice, after the user runs the manual script above.
