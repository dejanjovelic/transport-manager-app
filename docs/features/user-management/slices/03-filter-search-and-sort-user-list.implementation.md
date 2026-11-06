# Implementation record — Slice 03: Filter, search, and sort the user list

## Pass 1 - 2026-11-06 - initial

### Implemented

Slice 03 — Filter, search, and sort the user list. `GET /api/users` accepts `status`, `role`, `search`, and `sort` query parameters next to `page`. The service filters by status and by exact single role, searches username, first name, and last name with Serbian casing, sorts by the chosen key in the Serbian alphabet with username as the final tie-breaker, and pages the filtered result. The active-account count stays independent of the filters. The `/korisnici` page offers the status (`Aktivni`, `Neaktivni`, `Svi`), role (`Sve uloge`, `Administrator`, `Operater`, `Posmatrač`), sort (`Prezime`, `Ime`, `Korisničko ime`), and search controls, and it marks inactive accounts.

### Decisions

1. Query contract of `GET /api/users`.
   - Alternatives offered: English camelCase names and values (recommended); strictly case-sensitive values; Serbian values in the URL.
   - User's choice: English camelCase, with these conditions:
     - Only value names are accepted, with probe evidence for `status=1`, `status=7`, `status=active,inactive`, `status=`, `role=`, and `sort=lastname`. Numeric and comma-combined values return `400`.
     - The generated TypeScript types use string names.
   - Probe evidence (scratch app, real HTTP, `openapi-typescript` 7.10.1):
     - Framework enum binding accepts `status=1`, `status=active,inactive`, and `sort=2`, and `[EnumDataType]` does not change that.
     - Plain enums are typed as `number`.
     - A name-only model binder rejects all of these.
     - `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` with `[JsonStringEnumMemberName]` yields string-literal unions.
   - Sub-decision on empty values. Alternatives: empty means absent (recommended), or empty returns `400`. User's choice: empty means absent.
   - Repeated parameter returns `400`. I proposed this from the probe finding that the framework silently takes the first value; the user explicitly approved it with the preview.
   - Recorded in `docs/DESIGN.md`, "User list", "Query parameters of `GET /api/users`".
2. Search matching.
   - Probe finding: `sr-Latn-RS` collation substring search treats `dž`, `lj`, and `nj` as indivisible, so `Kol` does not find `Koljević`, and `l`, `n`, `d`, and `Mlad` miss `Ljubić`, `Njegoš`, `Džamić`, and `Mladženović`.
   - Alternatives: uppercase both sides with `sr-Latn-RS` casing and use an ordinal substring match (recommended); keep collation as written.
   - User's choice: `sr-Latn-RS` casing, on condition that tests cover the five differing cases and a mutation back to collation shows that they fail.
   - Recorded in `docs/DESIGN.md`, "User list", search and sorting bullet.
3. The user's approval condition for sorting: for each sort key, include pairs where the Serbian order differs from InvariantCulture and Ordinal, plus InvariantCulture and Ordinal comparer mutations that show those tests fail. This is test evidence only and has no design-record change.

### Changed files

- `TransportManager-be/TransportManager.Api/Services/Models/UserListQuery.cs` (new): the `UserListQuery` record and the `UserStatusFilter`, `UserRoleFilter`, and `UserSort` enums. The enums use string-enum JSON converters and member names, so that the OpenAPI document and the generated types carry `active`, `lastName`, and the other values as names.
- `TransportManager-be/TransportManager.Api/Controllers/ModelBinding/EnumNameModelBinder.cs` (new): binds an enum query value only by a defined name, ignoring case.
  - A number, a comma list, an unknown name, or a repeated parameter becomes a model error, which produces the automatic `400` `ValidationProblemDetails`.
  - An empty value is treated as absent and creates no model-state entry.
- `TransportManager-be/TransportManager.Api/Controllers/UsersController.cs`: the new query parameters. The enum parameters use the binder through `[ModelBinder]`.
- `TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs`: `GetUsersAsync(UserListQuery, ...)`.
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs`: status, role, and search filters; selectable sort key; `ContainsSearch` with Serbian casing. The active count is still computed before the filters.
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated with `npm run generate:api`): the query parameters and the `UserStatusFilter`, `UserRoleFilter`, and `UserSort` string unions.
- `TransportManager-fe/src/api/users.ts`: `getUsers(params)` and the filter types derived from the generated schema.
- `TransportManager-fe/src/pages/UsersPage.tsx`: the `UserFilters` bar. The selects apply immediately. The search uses React Hook Form and applies on submit, trimmed. Any change returns to page 1. The query key holds all parameters. Inactive rows get the `users-table__row--inactive` class and a `Neaktivan` badge.
- `TransportManager-fe/src/styles/main.scss`: mobile-first filter bar (one column, three columns from 48rem), select styling, and the inactive row and badge styles.
- `Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs`: new tests (see below), plus an optional `firstName` parameter on the seed helper and a `Usernames` helper.
- `Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs`: the two existing calls adapted to the new signature (`new UserListQuery()`). Behavior and assertions are unchanged.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`: three new tests.
- Design record: `docs/DESIGN.md`, the two confirmed decisions above.
- This record: `docs/features/user-management/slices/03-filter-search-and-sort-user-list.implementation.md`.

### Tests added or changed

`Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs` (integration, real HTTP, isolated SQLite):

- `Status_filter_lists_active_inactive_or_all_accounts_and_defaults_to_active`: covers the default, `active`, `ACTIVE`, empty, `inactive`, and `all`. The active count stays 2.
- `Role_filter_lists_only_accounts_whose_only_role_is_the_selected_role`: uses accounts with no role, Operator+Viewer, and Administrator+Operator.
  - Under each role filter, they are excluded.
  - Without a filter or with `role=`, they are listed.
  - The role filter is also combined with `status=inactive` and `status=all`.
- `Unknown_numeric_combined_or_repeated_values_are_a_validation_problem_without_a_list`: 15 cases for status, role, and sort. Each expects `400` `application/problem+json`, no `items`, and exactly one error key, named after the parameter.
- `Defined_names_in_any_case_and_empty_values_are_accepted`: 7 cases.
- `Search_matches_username_first_or_last_name_with_serbian_case_but_not_ignoring_diacritics`: 16 cases.
  - Covers `š` and `Š` finding `Š`, `s` and `sar` not finding `š`, `ŠARIĆ`, trimming, username, first name, and no match.
  - Includes the five cases where collation and casing differ: `Kol`, `l`, `n`, `d`, and `Mlad`.
- `Search_combines_with_the_status_filter_and_blank_search_lists_everything`.
- `Each_sort_key_follows_the_serbian_alphabet_with_username_as_the_tie_breaker`: one case per key (`lastName`, `firstName`, `username`).
  - Includes pairs whose Serbian order differs from InvariantCulture and Ordinal: Lukić/Ljubić, Novak/Njegoš, Čolić/Ćirić, Dzinić/Džajić, and the corresponding first names. For usernames: lukic/ljubic, novak/njegos, and ana/Bojan.
  - For the name keys, a tied value with usernames `lukic` and `ljubic` checks the Serbian tie-breaker.
- `Totals_and_pages_follow_the_filters_while_the_active_count_does_not`: 30 operators, 5 viewers, and 3 inactive accounts give filtered totals and pages, including an empty result with `totalPages = 0`. The active count stays 36.
- The existing Slice 02 tests are unchanged and still cover the default view.

`TransportManager-fe/src/pages/UsersPage.test.tsx`:

- `offers the status, role, sort and search controls and first requests the default view`: option labels, defaults, and the first request `{ page: 1, status: "active", sort: "lastName" }`.
- `requests the list with each changed control and returns to the first page`:
  - Each select change and the search submit send their parameters and reset to page 1.
  - Typing alone sends nothing.
  - The search is trimmed.
  - Returning to `Sve uloge` or an emptied search omits those parameters.
- `visibly marks inactive accounts`: the row class and the `Neaktivan` badge, absent on active rows.

### Verification performed

All of the following ran in the repository working tree on the final code. After the last code change (moving one comment for `dotnet format`), `dotnet build`, `dotnet test`, and the frontend checks were rerun.

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet test TransportManager.sln`: PASS, 371 of 371.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS, exit 0.
  - The first run FAILED with two `WHITESPACE` errors, caused by a comment placed between chained LINQ calls.
  - The comment was moved to the `role` variable, then the check and the build and tests were rerun.
- `npm run generate:api`: PASS. Rerunning it on the final backend build gives the same 10-line diff to HEAD.
- `npm run build` (`check:api` + `tsc -b` + `vite build`): PASS.
- `npm run lint`: PASS.
- `npm test`: PASS, 8 files and 180 tests.
- Mutation evidence: a scratch script replaced each target string once, ran `dotnet test` with a filter non-interactively, captured output per run, restored the original bytes, and checked the SHA-256. Every run executed tests, and every restore matched (`UserManagementService.cs` `bfd8de94…`, `EnumNameModelBinder.cs` `37c27020…`; the final files have the same hashes).

  | Mutation | Targeted tests | Result |
  |---|---|---|
  | M1: search uses `sr-Latn-RS` collation (`CompareInfo.IndexOf`, IgnoreCase) | 17 search tests | 5 failed: `Kol`, `l`, `n`, `d`, `Mlad`. Caught |
  | M2: role filter keeps accounts with a null role | Role-filter test | 1 of 1 failed. Caught |
  | M3: binder falls back to `Enum.TryParse` | 15 invalid-value cases | 9 failed (every numeric and comma case). Caught. The other 6 (unknown names, repeated parameters) are rejected by the parts the mutation leaves in place |
  | M4: active count computed after filtering | Status and totals tests | 2 failed (`?status=inactive`, totals). Caught |
  | M5: sort-key comparer replaced with `StringComparer.InvariantCulture` | 3 sort-key cases | 3 of 3 failed. Caught |
  | M6: sort-key comparer replaced with `StringComparer.Ordinal` | 3 sort-key cases | 3 of 3 failed. Caught |
  | M7: username tie-breaker replaced with `StringComparer.Ordinal` | 3 sort-key cases | 2 failed (`lastName`, `firstName`; `username` has no ties). Caught |

- Artifacts:
  - The builds overwrote ignored outputs (`bin/`, `obj/`, `openapi/TransportManager.Api.json`, and `TransportManager-be/TransportManager.Api/wwwroot/`).
  - Test databases are created in the system temp folder and deleted on dispose. A search found no `transport-manager-auth-tests-*` files left behind.
  - The probe app and mutation logs are only in the session scratchpad. The repository and `transport-manager.db` were not touched by the probes.
- Repeated-runs rule: NOT APPLICABLE. No test infrastructure, shared fixtures, concurrency, or timing changed.
- Manual browser check: NOT RUN (see the script below).

### Acceptance criteria status

1. Status filter for active, inactive, or all, defaulting to active: PASS. Covered by `Status_filter_…`, `Role_filter_…` (with status), and mutation M4.
2. Role filter includes only accounts whose only role is the selected role: PASS. Covered by `Role_filter_…` and mutation M2.
3. Without a role filter, accounts with `Neispravna uloga` are listed: PASS. Covered by `Role_filter_…` (no filter and `role=`).
4. Unknown status, role, or sort returns `400` `ValidationProblemDetails` with no list: PASS. Covered by `Unknown_numeric_…` (15 cases) and mutation M3.
5. Search matches a substring; `š` finds `Š`, and `s` does not find `š`: PASS. Covered by `Search_…` and mutation M1.
6. Serbian alphabet for each sort key, with username as the tie-breaker: PASS. Covered by `Each_sort_key_…` and mutations M5, M6, and M7.
7. Totals and pages follow the filter, and the active count does not: PASS. Covered by `Totals_and_pages_…`, `Status_filter_…`, and mutation M4.
8. The page offers the controls, and changing them updates the list through the API: PASS in jsdom (Vitest, two tests). Real-browser rendering is NOT VERIFIED until the manual script runs.
9. Inactive accounts are visibly marked: PASS for the markup (class and badge, in Vitest). The visual appearance is NOT VERIFIED until the manual script runs.

Manual test script (real browser):

1. Start the API (`dotnet run --project TransportManager-be/TransportManager.Api`) and the frontend (`npm run dev` in `TransportManager-fe/`).
2. Sign in as an administrator with at least one inactive account, one Operator, and one account whose name contains `lj` or `nj` in the database. Open `/korisnici`.
3. Check that the `Status`, `Uloga`, `Sortiranje`, and `Pretraga` controls show their Serbian labels, and that the defaults are `Aktivni`, `Sve uloge`, and `Prezime`.
4. Choose `Neaktivni`. The Network tab shows `GET /api/users?page=1&status=inactive&sort=lastName`, and the list shows inactive accounts with a grey row and a `Neaktivan` badge.
5. Choose `Svi`. Active and inactive accounts are both listed. Only the inactive ones are greyed and carry the badge. `Aktivnih naloga` does not change.
6. Choose `Operater`. Only Operator accounts are shown, and the request contains `role=Operator`.
7. Type the first letters of a name containing `lj` (for example `Kol` for `Koljević`), then press `Pretraži` or Enter. The account is found.
8. Change `Sortiranje` to `Ime` and then to `Korisničko ime`. The order follows the Serbian alphabet.
9. Narrow the window to about 360 px. The controls stack in one column, and the page does not scroll sideways.

### Scope check

The change stayed inside Slice 03. Intentionally left out:

- ignoring diacritics;
- search by email or phone;
- any write action;
- keeping filters in the URL or across visits;
- a dedicated `Neispravna uloga` filter;
- sort direction;
- the ICU-mode check on the server computer, which remains a deployment note.

The approved deviation from the literal design wording, search by Serbian casing instead of collation, was decided by the user and recorded in `docs/DESIGN.md`.

### Remaining issues

- The manual browser script has not been run, so the real-browser parts of criteria 8 and 9 remain NOT VERIFIED.
- ICU mode on the server computer is still unverified (deployment verification; this machine runs ICU: `UseNls=False`, `Invariant=False`).
- While a new filter's result loads, the table is replaced by `Učitavanje korisnika...`, the same pending state as on the first load. The slice sets no loading-transition requirement.
- An untracked `.agents/skills/Skills.zip` (34,013 bytes, created 13:27) appeared during this session. It was not created by this work and is not part of the slice. It was left untouched.

### Git state

- Working branch: `claude/user-management-filter-search-and-sort-user-list`.
- Base branch: `master`, base commit `cc86b94fe9fb5ca428ae71f4b49dccdeea29e34e`.
- HEAD: `cc86b94fe9fb5ca428ae71f4b49dccdeea29e34e`. No commits on the branch.
- The working tree contains only the reported slice changes, plus the unrelated, preserved, untracked `.agents/skills/Skills.zip`.
- No automatic commit, push, or merge was performed.

### Handoff

Ready for review-slice. The real-browser parts of criteria 8 and 9 are not yet verified; the manual script for them is above.

## Pass 2 - 2026-11-06 - correction

Input: Review 1 (`ACCEPT`, no required findings), its two open decisions, and the user's choices:

1. A repeated `search` or `page` stays as is, with no code change. `docs/DESIGN.md` is narrowed so that only a repeated `status`, `role`, or `sort` returns `400`, and `search` and `page` use the first value.
2. When any dropdown changes, the typed search text, trimmed, is applied too, so the list always matches what the controls show. Typing alone still sends nothing.

Not done, by the user's choice: the optional Unicode normalization.

The user approved two extras with the preview: a pinning test for decision 1 and a rerun of mutations M1–M7 on the final code.

### Correction of the Pass 1 record

Review 1 correctly found that a claim in Pass 1 is wrong. Pass 1 says the mutation restores left `UserManagementService.cs` at `bfd8de94…` and that "the final files have the same hashes". That held only when the mutations ran (13:33–13:36). Afterwards, at 13:40, I moved a comment to satisfy `dotnet format`, so the final file is `0b68b65d…`. I took the hash before that edit and did not take it again. `EnumNameModelBinder.cs` (`37c27020…`) was correct. The Pass 1 entry is left unchanged, as the append-only rule requires. This pass reruns M1–M7 against the final file (see below).

### Implemented

- Decision 1: `docs/DESIGN.md` now says that only a repeated `status`, `role`, or `sort` returns `400`, and that a repeated `search` or `page` uses the first value. A new integration test pins that behavior. Production code is unchanged.
- Decision 2: in `UserFilters` (`TransportManager-fe/src/pages/UsersPage.tsx`), the selects and the search submit all go through one `apply(change)` helper. It merges the change with the current filters and takes the search from the field (React Hook Form `getValues("search")`, trimmed). Typing alone still sends nothing.

### Decisions

- Repeated `search` or `page` (Review 1, open decision 1).
  - Alternatives offered by the review: narrow the DESIGN wording; or extend the `400` to `search` and `page`.
  - User's choice: narrow the wording, with no code change.
  - Recorded in `docs/DESIGN.md`, "User list", the query-parameter bullet ("Narrowed by the user on 2026-11-06 after Slice 03 Review 1").
- Unsubmitted search text (Review 1, open decision 2).
  - Alternatives offered by the review: leave it as is; apply the typed text on any control change; or reset the field to the applied value.
  - User's choice: apply the typed text, trimmed, on any dropdown change. Typing alone still sends nothing.
  - Not recorded in `docs/DESIGN.md`, because the approved preview listed only decision 1 as a design-record change. It is recorded here and in the code comment.

### Changed files (this pass)

- `TransportManager-fe/src/pages/UsersPage.tsx`: the `apply` helper, plus `getValues` from `useForm`. The three selects and the submit use it.
  - While editing, a Python text write turned the file's LF line endings into CRLF. I converted them back to LF, and the diff contains only the intended lines.
  - Final SHA-256: `87384039…`.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`: new test `applies typed but unsubmitted search text, trimmed, when a select changes`.
- `Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs`: new test `Repeated_search_and_page_use_the_first_value`.
- `docs/DESIGN.md`: the narrowed repeated-parameter wording (design record).
- `docs/features/user-management/slices/03-filter-search-and-sort-user-list.implementation.md`: this entry.

All other slice files are unchanged since Pass 1. A working-tree comparison before this pass found no unrecorded changes: every slice file's last modification time falls inside Pass 1. The new files are the review record (written by the review) and the unrelated, preserved `.agents/skills/Skills.zip`.

### Tests added or changed

- `applies typed but unsubmitted search text, trimmed, when a select changes` (Vitest):
  - Typed `  šar ` sends nothing until `Status` changes. The request then carries `search: "šar"`.
  - A cleared field plus a `Sortiranje` change omits `search`.
  - Typed `lj` plus a `Uloga` change carries `search: "lj"`, and the field keeps its text.
  - This test failed on the unfixed code: 1 failed, 16 skipped. The assertion showed the request without `search`.
- `Repeated_search_and_page_use_the_first_value` (integration):
  - `?search=šar&search=xyz` gives `u2`.
  - `?search=xyz&search=šar` gives no rows.
  - `?page=2&page=1` gives page 2.

### Verification performed

Backend checks ran in an isolated copy of the working tree in the session scratchpad: all tracked and untracked non-ignored files, without `.agents/skills/Skills.zip`. They did not run in the repository, because the user's own `TransportManager.Api` process (PID 4416, from the manual test) locks `bin/Debug/net10.0/TransportManager.Api.exe`. I did not stop that process. A byte comparison confirmed that the copy's changed files are identical to the repository's. Frontend checks ran in the repository. Everything ran after the last code change.

- `dotnet build TransportManager.sln` (copy): PASS, 0 warnings, 0 errors.
- New pinning test (copy): PASS, 1 of 1.
- `dotnet test TransportManager.sln` (copy): PASS, 372 of 372.
- `dotnet format TransportManager.sln --verify-no-changes` (copy): PASS, exit 0.
- The OpenAPI document built in the copy is byte-identical to the repository's `openapi/TransportManager.Api.json`, which is the input of `generate:api`.
- `npm run generate:api` (repository): PASS. The output is byte-identical to the existing `api-schema.d.ts`.
- `npm run build` (repository): PASS.
- `npm run lint` (repository): PASS.
- `npm test` (repository): PASS, 8 files and 181 tests.
- Backend mutations M1–M7 (copy, the same script as in Pass 1), against the final `UserManagementService.cs` (`0b68b65d…`) and `EnumNameModelBinder.cs` (`37c27020…`):
  - Results:
    - M1 (search through collation): 17 tests, 5 failed.
    - M2 (role filter admits a null role): 1 test, 1 failed.
    - M3 (binder falls back to `Enum.TryParse`): 15 tests, 9 failed.
    - M4 (active count after filtering): 7 tests, 2 failed.
    - M5 (InvariantCulture sort key): 3 tests, 3 failed.
    - M6 (Ordinal sort key): 3 tests, 3 failed.
    - M7 (Ordinal tie-breaker): 3 tests, 2 failed.
    - Every mutation was caught.
  - The summary file records `restored=True` for all seven. The hashes after the run are the same as before it, and the same as the repository's files.
  - The script itself exited 1 after writing its summary. Its stderr was discarded, so the cause was not captured. The likely cause is the console-encoding failure seen in Pass 1.
- Frontend mutation (repository): `apply` used the last applied search instead of the field.
  - Result: 17 tests ran, 2 failed (the new test and `requests the list with each changed control…`). Caught.
  - The file was restored byte-for-byte and verified by SHA-256 (`87384039…`).
  - The first attempt's output filter matched nothing, so I reran with output captured to a log before drawing a conclusion.
- Artifacts:
  - The copy has its own `bin/`, `obj/`, and `openapi/`.
  - In the repository, `npm run build` overwrote `TransportManager-be/TransportManager.Api/wwwroot/` (ignored), so the running API process now serves this build.
  - No `transport-manager-auth-tests-*` databases remain in the temp folder.
  - A schema backup was mistakenly written to `/tmp/schema-before` instead of the scratchpad; it was deleted.
- Not repeated: the Pass 1 contract probes (scratch app), because the binding and OpenAPI code did not change.

### Acceptance criteria status

1. Status filter: PASS. Covered by `Status_filter_…` (copy run), M4.
2. Role filter, single role only: PASS. Covered by `Role_filter_…`, M2.
3. `Neispravna uloga` listed without a role filter: PASS. Covered by `Role_filter_…`.
4. Unknown status, role, or sort returns `400`: PASS. Covered by `Unknown_numeric_…`, M3. The repeated-`search`/`page` behavior is now documented and pinned by `Repeated_search_and_page_use_the_first_value`.
5. Search: PASS. Covered by `Search_…`, M1.
6. Serbian sorting with the tie-breaker: PASS. Covered by `Each_sort_key_…`, M5, M6, M7.
7. Totals and pages filtered, active count independent: PASS. Covered by `Totals_and_pages_…`, M4.
8. Controls update the list through the API: PASS in jsdom (Vitest, including the new test and the frontend mutation). The user's Review 1 browser run covered the Pass 1 behavior. The change to dropdowns applying the typed search is NOT VERIFIED in a real browser. Manual check:
   1. Restart or refresh the app so it serves the new build. Open `/korisnici`.
   2. Type `šar` without pressing `Pretraži`. Nothing changes.
   3. Choose `Svi`. The list shows only matches for `šar`, and the Network tab shows `search=%C5%A1ar`.
   4. Clear the field and choose another `Sortiranje`. The request has no `search`, and the full list returns.
9. Inactive accounts marked: PASS. Covered by the Vitest test and the user's Review 1 browser run. Unchanged in this pass.

Review 1 findings in this pass:
- Open decision 1: addressed, by documentation and a pinning test.
- Open decision 2: addressed, by code and a test.
- The optional Unicode normalization: not done, by the user's choice.
- The incorrect hash claim: corrected in this entry.

### Scope check

The pass stayed inside the user's correction contract. No Unicode normalization, and no change to the binding of `search` or `page`.

### Remaining issues

- The real-browser check of decision 2 (above) has not been run.
- ICU mode on the server computer is still a deployment check.
- `.agents/skills/Skills.zip` is still untracked, of unknown origin, and preserved.
- The 12 `um03-dev-*` test accounts may still be in the dev database. Run the cleanup block when you no longer need them.

### Git state

- Branch: `claude/user-management-filter-search-and-sort-user-list`.
- Base: `master` at `cc86b94fe9fb5ca428ae71f4b49dccdeea29e34e`.
- HEAD: `cc86b94fe9fb5ca428ae71f4b49dccdeea29e34e`. No commits on the branch.
- The working tree contains only the slice changes and the slice's review record, plus the preserved, unrelated `.agents/skills/Skills.zip`.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice (a new review of this pass), apart from the manual browser check of decision 2.

## Pass 3 - 2026-11-06 - correction (documentation only)

The user asked for decision 2 of Pass 2 (unsubmitted search text) to be recorded in `docs/DESIGN.md`, with documentation changes only. This supersedes the Pass 2 note that the decision was "Not recorded in `docs/DESIGN.md`".

- Changed: `docs/DESIGN.md`, "User list". A new bullet after the query-parameter bullet records the confirmed page behavior:
  - the selects apply immediately;
  - the search applies on `Pretraži` or Enter, and also, trimmed, with any status, role, or sort change;
  - typing alone sends no request;
  - any change returns to page 1.
  - The bullet describes the behavior implemented and tested in Pass 2. It adds no new rule.
- Code and tests: unchanged. Verification was not rerun, because no code changed. The Pass 2 results still apply.
- Git: same branch, base, and HEAD as in Pass 2. Nothing was committed or pushed.
