# Slice 03 — Filter, search, and sort the client list: review record

## Review 1 - 2026-12-29 - ACCEPT

- Base commit: `88d2443806bb43f0eda595dd911d1d3afcbdb53a` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/trips-filter-search-sort-client-list`.
- Implementation-record pass reviewed: Pass 1 (initial).
- Manual test: the user reported that all manual tests pass.

### Verdict

**ACCEPT.** Every acceptance criterion is met, and the tests fail when the protected behavior is broken. No blocking finding remains. The automated frontend tests run without a real browser, so the look and behavior there rest on the user's manual test.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Optional improvements:** None.

### Acceptance criteria

1. **Each filter returns exactly the matching clients, and filters combine with the search — PASS.** `ClientService.GetClientsAsync` applies the status and then the search. `ClientListTests` checks each status alone and with a search, against stored inactive clients. Making `inactive` return every client failed the status test.
2. **`š` finds `Š`, `s` does not find `š`, and a part of the stored tax number finds the client — PASS.** The shared `ListSearch` is used, after the search text is converted to one-character accented letters, as `docs/DESIGN.md` requires for clients. Leaving out the city, the tax number, or the conversion each failed the search test. `100123` does not find `100-123.456`, which matches "as stored".
3. **Equal sort values keep a stable order across pages — PASS.** The identifier is the last sort key for both sorts. `ClientServiceTests` feeds the rows in reverse order, so it fails without that key; it did, for both sorts.
4. **Unknown, numeric, combined, or repeated values return `400`; an empty value counts as absent — PASS.** `status` and `sort` use the same binder as the driver list. Replacing it with the framework's own reading failed the test for each parameter. By reading the code, a repeated `search` or `page` is not refused, as on the driver list; the confirmed rule covers only filter and sort parameters.
5. **Choices apply at once with the typed text, typing alone sends nothing, every change returns to page 1 — PASS.** Tested on both layouts. Not resetting the page, ignoring the typed text, and not trimming it each failed the tests. The parts visible with three clients were also in the user's manual test; the return to page 1 is covered only by the automated tests.
6. **Narrow-screen box — PASS.** `ClientsPage.test.tsx` checks the closed box, `Filteri` with `Aktivni`, and `Filteri (1)` with `Aktivni · „petr“`. Not counting a changed status failed the test. The manual script covers the 860 and 861 px widths in Edge.

### Tests and verification

**What the tests prove.** The backend API tests send HTTP requests to the real application with a real SQLite file. The frontend tests check the exact request parameters, the page reset, and the text of the filter box. The one changed frontend expectation, for the first request, now includes `status` and `sort`; no assertion was weakened.

**What they do not prove.** Layout, colours, and real browser behavior; these rest on the manual test.

**Independently reproduced**, all in isolated copies in the session's temporary folder:

- `dotnet build`: PASS, 0 warnings. `dotnet format --verify-no-changes`: PASS. The generated API document is identical to the one in the project.
- Full backend suite, one run in two parallel parts: PASS, 1016 + 314 = 1330.
- Backend mutations, 9 of 9 caught by the intended tests: no identifier key, no name order within a city, no accent conversion, no tax number search, no city search, `inactive` returning everything, invariant instead of Serbian order, and the framework's reading of `status` and of `sort`.
- `npm run lint` and `npm run build` (with the check of the generated types): PASS. The build output is identical to the project's `wwwroot/`, so the project's build matches the final code.
- Full frontend suite, one run in two parallel parts with no backend test running: PASS, 650 + 539 = 1189 in 61 files; the longer part took 147 s.
- Frontend mutations, 6 of 6 caught: page not reset, typed text ignored, search not trimmed, changed status not counted, row not muted, card not muted.
- Repeated full runs: not needed; the slice changes no shared test infrastructure, concurrency, or timing.

**Manual test.** Reported by the user as passed. Supporting evidence: the backup folder was created on 2026-12-29 at 14:23, and the development database now holds the same three clients, all active, and the same number of audit entries as the backup. This agrees with a completed restore.

**Reported but not repeated:** the implementer's mutations of the `active` and `all` status values, of accent-insensitive search, of the tax number without separators, and of typed text shown as applied. The tests for these rules were read and assert the right behavior.

**Files.** The checks wrote only to temporary copies, which were removed after the review. The development database and its backup were read only through copies. The only change in the project is this record.

### Scope assessment

The change stayed within the slice. The muted inactive row and card and the texts added to `docs/DESIGN.md` are supporting work that the implementation record lists as approved in the preview. The shared filter box is unchanged. An inactive client can still be edited until Slice 04, which plans that refusal.

### Completion-report assessment

The report is accurate: the changed files match the working tree, the test counts match, and the mutations repeated here had the reported results. `ClientsPage.tsx` has a later file time than the last build, which fits the reported restore after the mutations; the identical build output confirms that the content did not change. Its one remaining issue, the manual script, is now done.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 03, Review 1

```text
Tests/TransportManager.Api.Tests/Controllers/ClientListTests.cs
Tests/TransportManager.Api.Tests/Services/ClientServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/ClientsController.cs
TransportManager-be/TransportManager.Api/Services/ClientService.cs
TransportManager-be/TransportManager.Api/Services/IServices/IClientService.cs
TransportManager-be/TransportManager.Api/Services/Models/ClientListQuery.cs
TransportManager-fe/src/api/clients.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/pages/ClientsPage.test.tsx
TransportManager-fe/src/pages/ClientsPage.tsx
TransportManager-fe/src/styles/_lists.scss
docs/DESIGN.md
docs/features/trips/slices/03-filter-search-sort-client-list.implementation.md
docs/features/trips/slices/03-filter-search-sort-client-list.review.md
```

Not to be included: nothing else is modified or untracked. The database, `pre-migration-backups/`, `openapi/`, `wwwroot/`, and build output are ignored by Git. No unexpected ignored file was found.

Suggested message:

```text
feat(trips): filter, search, and sort the client list

Users can show active, inactive, or all clients, search by name, city, or
tax number, and sort by name or city. The search follows Serbian letters
and also finds text pasted with separate accents. On a narrow screen the
filters are in the shared filter box. Inactive clients are muted.
```
