# Slice 14 — Filter, search, and sort the driver list: review record

## Review 1 - 2026-12-24 - ACCEPT

- Base commit: `ec9f5c8dc8519da011bda657083ef0b8f96d8645` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Implementation-record pass reviewed: Pass 1 - 2026-12-23 - initial.
- Manual check: the user reported that all 16 steps of the manual test script passed. In step 8 (search `253`), the driver of the existing vehicle `BG 253-KL` was also listed. That is correct: the search must find every driver whose vehicle plate contains `253`.

### Verdict

`ACCEPT`. Every acceptance criterion is implemented and tested. Builds, formatting, lint, and both full test suites pass on the final code when rerun independently, and all nine reviewer mutations were caught. The real-browser look of the filter bar (criteria 6 and 7) cannot be tested in jsdom, a simulated browser without layout. The user's manual run covers it; the reviewer did not repeat that run.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

1. **P3 — outdated comment in a test helper (from before this slice).** `Tests/TransportManager.Api.Tests/Controllers/DriverListTests.cs`, line 497, above `SeedDriverAsync`, says "this slice has no endpoint that creates or deactivates a driver". Both endpoints exist since Slices 02 and 13. Test behavior is unaffected. The implementation record already mentions it.

### Acceptance criteria

1. **`status` and `assignment` return exactly the matching drivers and combine: PASS.** Filters in `DriverService.GetDriversAsync`; the repository loads each driver's current vehicle. `Status_filter_…` covers every value and the default; `Assignment_filter_…` covers every value and combinations with `all` and `inactive`. Reviewer mutation (inactive shows everyone) was caught.
2. **Phone search ignores separators, the number is shown as entered, `-` or `/` alone does not match phones: PASS.** `WithoutPhoneSeparators` is applied to both sides, and an empty remainder skips the phone. Tests cover `0641234`, `064-1234`, other forms, a number that must not match, three separator-only searches, and the returned stored text. Reviewer mutation (separators kept in the search text) was caught. Manual steps 6 and 7 cover the page.
3. **`253` finds the driver of `BG 253-KL`; `š` finds `Š`; `s` does not find `š`: PASS.** `ListSearch` uses Serbian upper case with an exact character comparison. Reviewer mutations (first name not searched; language-aware comparison instead of exact) were caught. Manual step 8 showed the `BG 253-KL` case on real data.
4. **`vehiclePlate` puts drivers without a vehicle last; same names keep a stable order: PASS.** `Sort` orders by "has no vehicle", then plate, then last name, first name, and identifier. `Vehicle_plate_sort_…` checks the order with unrelated seeding. The service test checks the identifier for all three sorts with rows returned in reverse. Reviewer mutations (last-name and first-name tie-breakers removed) were caught.
5. **Invalid parameters return `400`; empty counts as absent: PASS.** The vehicle list's binder is reused. Thirteen cases cover unknown, numeric, combined, and repeated values for each parameter, with the parameter named in the error. A separate test covers letter case and empty values.
6. **Controls on `/vozaci`: PASS.** `DriverFilters` in `DriversPage.tsx` uses the shared switch and search field. Tests cover the default, labels, option texts, the `Neaktivan` tooltip, the apply rules, and the return to page 1. Reviewer mutations (typed text not taken along; previous list kept; assignment not sent) were caught. Real look: user-reported manual steps 5–13.
7. **Same behavior with table and cards: PASS.** One control sequence runs on wide and narrow screens and asserts which layout is shown. Real narrow layout: user-reported manual steps 14 and 15.

### Tests and verification

What the tests prove: each filter and their combinations, every search rule, each sort with its tie-breakers, every `400` case at HTTP level, and on the page the exact request each control sends in both layouts.

What they do not prove: real browser layout and appearance. The user's manual run covers these.

Independently reproduced, in an isolated copy of every tracked and untracked project file under `C:\Users\Dejan\AppData\Local\Temp\claude\s\168918812219\scratchpad`, confirmed identical to the working tree for all 15 slice files:

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- Backend tests: PASS, 1179. Run as two complementary parts at the same time (583 + 596).
- `npm run lint`: PASS.
- `npm run build` (includes `check:api`, so the generated types match the backend): PASS, with a chunk-size warning.
- Full frontend tests, run alone from an upper-case path: PASS, 55 files, 1047 tests, 156 s. This is slower than the usual idle minute, with no failures or timeouts.
- Backend mutations, each applied alone and restored:

| Mutation | Failed tests |
|---|---|
| Separators kept in the phone search text | 3 |
| First name not searched | 3 |
| `inactive` shows everyone | 1 |
| Last-name tie-breaker removed | 2 |
| First-name tie-breaker removed | 1 |
| Language-aware comparison in search | 1 |

- Frontend mutations, each applied alone and restored:

| Mutation | Failed tests |
|---|---|
| Typed text not taken along with a choice | 4 |
| Previous list kept while loading | 1 |
| Assignment not sent | 3 |

The first attempt at two backend mutations gave no usable result, because the reviewer's script crashed while printing Serbian letters. They were rerun; the table shows the completed runs.

Implementer-reported, not independently repeated: the implementer's own seven mutations, and the `npm run generate:api` run (its output is confirmed current by `check:api`).

User-reported, not independently repeated: the 16-step manual script.

Required checks not run: None.

Artifacts: build outputs, the `openapi/` document, the `wwwroot/` frontend build, a copy of `node_modules`, and temporary test databases were created outside the repository. The copies were deleted after the review. In the repository, this review wrote only this file.

### Scope assessment

Within the slice. The shared `ListSearch` class replaces two identical helpers in the user and vehicle services. The user requested it in the preview approval, and the code moved without a behavior change; the user and vehicle list tests are unchanged and pass. The `docs/DESIGN.md` line records the approved option texts. There is no schema change, new endpoint, assignment action, export, or print.

### Completion-report assessment

Accurate. The changed-file list matches the working tree, the test descriptions match the test code, and the build, format, lint, and test results reproduce with the same counts. The real-browser look was honestly marked not verified; the user has since reported the manual script as passed.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 14, Review 1

Include:

```
Tests/TransportManager.Api.Tests/Controllers/DriverListTests.cs
Tests/TransportManager.Api.Tests/Services/DriverServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/DriversController.cs
TransportManager-be/TransportManager.Api/Services/DriverService.cs
TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs
TransportManager-be/TransportManager.Api/Services/ListSearch.cs
TransportManager-be/TransportManager.Api/Services/Models/DriverListQuery.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-be/TransportManager.Api/Services/VehicleService.cs
TransportManager-fe/src/api/drivers.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/14-filter-search-sort-driver-list.implementation.md
docs/features/vehicles-and-drivers/slices/14-filter-search-sort-driver-list.review.md
```

Do not include: nothing else is in the working tree. Ignored build outputs (`bin/`, `obj/`, `openapi/`, the backend `wwwroot/`) and the local database stay out through `.gitignore`.

Unexpected items: none.

Suggested commit message:

```
feat(vehicles-and-drivers): filter, search, and sort the driver list

GET /api/drivers accepts status, assignment, search, and sort, with the
vehicle list's value rules: 400 for unknown, numeric, combined, or
repeated values, and empty values treated as absent. Search covers
names, phone, and the assigned vehicle's plate; phone matching ignores
spaces, slashes, and hyphens. The plate sort puts drivers without a
vehicle last.

/vozaci gets the shared filter bar with the status switch, the vehicle
and sort dropdowns, and the search field. The search helper of the
user, vehicle, and driver lists is now the shared ListSearch class.

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
```
