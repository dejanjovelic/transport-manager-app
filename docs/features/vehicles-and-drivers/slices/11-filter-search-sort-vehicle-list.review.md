# Slice 11 — Filter, search, and sort the vehicle list: review record

## Review 1 - 2026-12-23 - ACCEPT

- Base commit: `06fa542872dc55c24bce76de53b6b82956cd8270` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Implementation-record pass reviewed: Pass 1 - 2026-12-22 - initial.
- Manual check: the user reported on 2026-12-23 that all 20 steps of the manual test script in the implementation record matched the expected result.

### Verdict

`ACCEPT`. Every acceptance criterion is implemented. The backend and frontend builds, formatting, lint, and both full test suites pass on the final code when rerun independently. Seven mutations chosen by the reviewer were all caught by the slice's tests. The real-browser look of the filter bar (criteria 7 and 8) cannot be tested in jsdom; it is covered by the manual script, which the user reports as passed. That report was not independently reproduced.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

1. **P3 — misleading comment on the operational-status filter enum.** `TransportManager-be/TransportManager.Api/Services/Models/VehicleListQuery.cs`, the summary above `VehicleOperationalStatusFilter`, says "The member names are the codes in `VehicleStatusCodes`". The member names are `Available`, `InService`, `OnTrip`; it is the declared API names (`AVAILABLE`, `IN_SERVICE`, `ON_TRIP`) that equal the codes. Behavior is unaffected. Smallest fix: say "the API names" instead of "the member names".

### Acceptance criteria

1. **`status=inactive` returns only inactive vehicles, `all` both, default active — PASS.** `VehicleService.GetVehiclesAsync` status switch; `Status_filter_lists_active_inactive_or_all_vehicles_and_defaults_to_active` (integration). Reviewer reran it.
2. **`operationalStatus=IN_SERVICE` returns only `Na servisu` vehicles — PASS.** Filter on `vehicle.Status.Code`; `Operational_status_filter_…` covers all three codes, letter case, and combinations with status. Reviewer mutation (filter ignored) was caught.
3. **`warningsOnly=true` keeps exactly vehicles with an `expiringSoon` or `expired` date on the server's date — PASS.** `HasWarning` uses the shared `ExpiryWarnings.For` with one `Today()` per request. Integration test plus service tests with `MutableTimeProvider` at the exact boundary (19.11 not kept, 20.11 kept for a 20.12 date) and across a time-zone edge.
4. **Search examples — PASS.** `MatchesSearch`/`ContainsSearch`: `sr-Latn-RS` uppercasing with ordinal substring match over plate, make, model, and current driver first/last name (repository includes `CurrentDriver`). Theory covers `253`, `petrović`, `PETROVIĆ`, `petrovic` (none), `š`, `ša`, `sa` (none), `l`/`ljubić`, trimmed and blank search. Reviewer mutation (driver last name dropped) was caught.
5. **Each sort ascending with plate tie-breaker; nearest expiration puts expired first, no dates last — PASS.** `Sort` and `NearestExpiration`. Three ordered integration tests with ties and unrelated seeding order. Reviewer mutation (later date instead of earlier) was caught.
6. **Unknown, numeric, combined, or repeated values return `400`; empty counts as absent — PASS.** `SingleQueryValue`, `EnumNameModelBinder` (contract names only), `BooleanNameModelBinder`. Theory with 19 rejected queries asserts `400`, `application/problem+json`, no list, and exactly one error key; an accepted-values theory covers letter case and empty values. Reviewer mutations (repeated values allowed; `warningsOnly=1` accepted) were caught. The user list is unaffected: its enums' API names differ from member names only in case, and `UserListTests` pass.
7. **`/vozila`: `Aktivna` default, visible labels, `Neaktivno` tooltip through `Neaktivna`, apply rules and page 1 — PASS.** `VehicleFilters` in `VehiclesPage.tsx`, mirroring `UserFilters`. Frontend tests cover labels, option texts, default request, every control's request with return to page 1, typed text applied with each choice, no request on the selected button, failure under a new status, and the tooltip. Reviewer mutations (checkbox ignores typed text; filter change keeps the page) were caught. Real-browser look: user-reported manual script, not independently reproduced.
8. **Filters work identically with the table and narrow cards — PASS.** The control test runs on wide and narrow screens and asserts which layout is rendered. Real narrow layout: manual script steps 17–19, user-reported.

### Tests and verification

- **What the tests prove:** each filter, their combinations, the Serbian search rules, each sort with ties and missing dates, exact warning boundaries on a fixed server date, every `400` case and accepted letter case at the HTTP level; on the frontend, the request each control sends, page reset, the search apply rules, the switch behavior, and both layouts.
- **What they do not prove:** real browser layout and alignment (jsdom has no layout); covered only by the manual script.
- **Independently reproduced** (isolated copy of the working tree in the session scratchpad, `node_modules` linked from the repository):
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
  - `npm run build` (includes `check:api`, so the committed generated types match the backend contract): PASS. The chunk-size warning is pre-existing.
  - `npm run lint`: PASS.
  - `dotnet test TransportManager.sln`: 1074 passed, 0 failed (2 min 46 s).
  - `npx vitest run` from an upper-case `C:\` path, after the backend run had ended: 53 files, 1004 tests passed (221 s; slower than the usual idle minute, no failures or timeouts).
  - Reviewer mutations, each applied alone, targeted tests run, file restored and compared byte-for-byte with the working tree: backend repeated values allowed (4 failures), driver last name not searched (4), nearest expiration uses the later date (1), `warningsOnly=1` accepted (1), operational filter ignored (1); frontend checkbox ignores typed search (1), filter change keeps the page (4).
- **Implementer-reported, not independently confirmed:** the implementer's own 18 mutations; `npm run generate:api` (its output is confirmed current by `check:api`).
- **User-reported, not independently confirmed:** the 20-step manual browser script, run 2026-12-23, all steps matched.
- **Required checks not run:** none.
- **Artifacts:** the isolated copy (build outputs, `openapi/`, `wwwroot/`, temporary test databases) was deleted after the review; the `node_modules` link was removed first and the real folder is intact. The repository working tree is unchanged apart from this review record.

### Scope assessment

Within scope. Supporting changes are necessary: `SingleQueryValue` extracted so the boolean binder shares the absent/empty/repeated rules; `EnumNameModelBinder` reads declared API names (approved decision 3); `StatusSwitch` gains optional labels with unchanged defaults; the checkbox style in `_lists.scss`; `docs/DESIGN.md` records the user's 2026-12-22 decisions (option texts, checkbox label exception, case-insensitive make/model sort). No schema change, no new endpoint, no adjacent-slice work.

### Completion-report assessment

Accurate. The changed-file list matches `git status`; test descriptions match the test code; reported build, format, lint, and test results reproduce. The Git state statement (no commits on the branch, only slice changes in the working tree) matches. The manual check, marked pending in the record, has since been reported as passed by the user.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 11, Review 1

Paths to include:

```
Tests/TransportManager.Api.Tests/Controllers/VehicleListTests.cs
Tests/TransportManager.Api.Tests/Services/VehicleServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/ModelBinding/BooleanNameModelBinder.cs
TransportManager-be/TransportManager.Api/Controllers/ModelBinding/EnumNameModelBinder.cs
TransportManager-be/TransportManager.Api/Controllers/ModelBinding/SingleQueryValue.cs
TransportManager-be/TransportManager.Api/Controllers/VehiclesController.cs
TransportManager-be/TransportManager.Api/Services/IServices/IVehicleService.cs
TransportManager-be/TransportManager.Api/Services/Models/VehicleListQuery.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/vehicles.ts
TransportManager-fe/src/components/StatusSwitch.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_lists.scss
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/11-filter-search-sort-vehicle-list.implementation.md
docs/features/vehicles-and-drivers/slices/11-filter-search-sort-vehicle-list.review.md
```

Not to include: nothing else is in the working tree. Ignored build outputs (`bin/`, `obj/`, `openapi/`, `wwwroot/`) from the implementer's runs may exist and stay out.

Unexpected items: none.

Suggested commit message:

```
feat(vehicles-and-drivers): filter, search, and sort the vehicle list

GET /api/vehicles accepts status, operationalStatus, warningsOnly,
search, and sort, with contract names only, 400 for unknown, numeric,
combined, or repeated values, and empty values treated as absent.
Search uses sr-Latn-RS casing without ignoring diacritics; sorts are
ascending with the plate as tie-breaker. /vozila gets the filter bar
with the Aktivna/Neaktivna/Sva switch, operational status, the
warnings checkbox, sort, and search.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
