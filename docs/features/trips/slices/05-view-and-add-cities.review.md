# Slice 05 — View the city list and add a city: review record

## Review 1 - 2026-12-30 - ACCEPT

- Base commit: `bd78b29914663620e9552c4cd4e60b876354943b` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/trips-view-and-add-cities`.
- Implementation-record pass reviewed: Pass 1 (initial). The user reported with the review request that all 22 steps of the manual test script passed.

### Verdict

**ACCEPT.** Every acceptance criterion is met, all tests pass in an isolated copy, and the tests fail when the protected behavior is broken. The automated frontend tests run without a real browser, so the look, the two widths, and pasting in Edge rest on the user's manual test, not on this review. No manual step remains before the commit.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Optional improvements:** None.

### Acceptance criteria

1. **Two starts leave exactly the 47 countries; an existing row is not changed — PASS.** `ProductionSeed` adds only codes that are missing. The list in `Country.cs` was compared with `docs/DESIGN.md`. Tests cover the seed run twice, two server starts on one database, and a kept row with another name and identifier. A seed that skips missing countries when one exists failed them.
2. **Every normal session reads cities and countries; anonymous gets `401`, a restricted session `403` — PASS.** The read endpoints use the default policy. Tests cover all three roles and both refusals on the list, the single city, and the countries. Opening the city list and the countries to anonymous callers failed them.
3. **Active cities in Serbian order, stable across pages, at most 25 — PASS.** `CityService.GetCitiesAsync` sorts by name and then by identifier. Tests use names that sort differently in other alphabets, 25 and 26 cities, and equal names returned in reverse order. Ordinal order and listing inactive cities failed them.
4. **An operator and an administrator create; a viewer gets an empty `403` and does not see `Novi grad` — PASS.** API and page tests by role. Removing the policy, and showing the button to every role, failed them.
5. **Limits, required fields, unknown country — PASS.** Tests use exact limits (100 and 101, 12 and 13), blank and missing fields, other alphabets, and unknown countries. Limits raised by one failed on the server; the postal code limit also failed on the frontend.
6. **`bor` with `19 210` or `19-210` is refused — PASS.** The comparison value ignores letter case, spaces, and hyphens. Tests compare the whole message. Keeping the hyphen failed them.
7. **A city that differs in one value is accepted — PASS.** Tests cover each of the three values. Ignoring the country failed them.
8. **`110 00` is stored and shown as typed — PASS.** Removing the space on the server, and on the card, each failed a test.
9. **Of two simultaneous creates one succeeds and the other gets `CITY_TAKEN` — PASS.** The test holds both requests until both have passed the first check, so only the unique index can stop the second. Not translating the index error failed it.
10. **The panel opens with Serbia selected and the user can change it — PASS.** Frontend tests, and steps 5, 9, 10, and 11 of the user's manual test. Another default country failed the tests.

### Tests and verification

**What the tests prove.** The backend tests run through the real HTTP pipeline and SQLite, and check stored rows and audit entries. They also cover the missing anti-forgery header, a failed audit write that rolls the city back, a locked database followed by a successful save, a name with a separate accent, and the refused delete of a used country. The frontend tests run the whole application against a simulated server and cover loading and failure of the countries, a save in flight, server refusals, and an unknown outcome.

**What they do not prove.** Real layout, rendering, and clipboard behavior.

**Independently reproduced**, in a temporary copy outside the repository:

- `dotnet build TransportManager.sln`: PASS, 0 warnings. `dotnet format --verify-no-changes`: PASS.
- `npm run lint`: PASS. `npm run build`, including `check:api`: PASS. `npm run generate:api` itself was not run; `check:api` covers its result against this review's own API document.
- Frontend tests: PASS, 1,283 of 1,283, as two halves at the same time (about 4 minutes).
- Backend tests: PASS, 1,417 of 1,417, in each of 10 full runs (202–442 s). Each run was split into five complementary parts at the same time.

Three failures came from the setup of the copy, not from the code. Lint and the frontend build first failed because the copy lacked folders of `node_modules`; both passed after that was corrected. In a preliminary backend run, not counted above, `LocalCommandLineRulesTests.Every_launch_profile_passes_the_argument_check` failed with `Repository root not found.`, because the test output was outside the copied repository; it passed in all 10 runs.

**Mutations run by this review.** Rules were broken in two combined backend copies and two combined frontend copies. Besides those named under the criteria, these were caught:

| Broken rule | Failing test |
|---|---|
| Commit before the audit write | failed audit write |
| No anti-forgery check on the server; wrong header on the frontend | anti-forgery; panel save |
| List not read again after a create | panel save (run separately) |
| No hint for `CITY_TAKEN` after an unknown outcome | panel and helper tests |
| Countries read again on window focus | window focus test |
| Country not required in the form | unavailable countries test |
| Panel can be closed during a save | save in flight test |
| No menu entry | menu and page tests |

**Reported, not independently confirmed:** the user's manual test (22 of 22 steps) and the implementer's own mutations and 10 runs. The script and style files built in this review have the same content-hashed names as those in the working tree, and the API document is identical, so the build there matches the final code.

**Required checks not run:** none.

**Artifacts.** Builds, tests, and mutations ran only in temporary copies, which were deleted. Test logs and small scripts remain in the session's temporary folder. All tracked and untracked project files, except ignored ones, were compared by hash before and after and had not changed. This review record is the only file written in the repository.

### Scope assessment

The change stays inside the slice. The city texts and `CITY_TAKEN` in the shared failure helper are necessary supporting work, and the changed older tests only expect the new menu entry and migration. Editing, filters, and deactivation are not included. The message that an existing city is inactive belongs to Slice 08, and until then no user can make a city inactive. The `docs/DESIGN.md` entry records the user's postal code decision.

### Completion-report assessment

Accurate. The changed-file list matches the working tree, and the test counts match this review's runs. The report says that the manual script was not run; the user has since run it.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 05, Review 1

Files that belong to the slice:

```text
Tests/TransportManager.Api.Tests/Controllers/CityCreateTests.cs
Tests/TransportManager.Api.Tests/Controllers/CityListTests.cs
Tests/TransportManager.Api.Tests/Controllers/CityTestSupport.cs
Tests/TransportManager.Api.Tests/Controllers/CountryListTests.cs
Tests/TransportManager.Api.Tests/Domain/CityTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/ProductionSeedTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupProductionSeedTests.cs
Tests/TransportManager.Api.Tests/Services/CityServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/CitiesController.cs
TransportManager-be/TransportManager.Api/Controllers/CountriesController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/City.cs
TransportManager-be/TransportManager.Api/Domain/ComparisonKey.cs
TransportManager-be/TransportManager.Api/Domain/Country.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/ICityRepository.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/ICountryRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261229205618_AddCities.Designer.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261229205618_AddCities.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs
TransportManager-be/TransportManager.Api/Infrastructure/ProductionSeed.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/CityRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/CountryRepository.cs
TransportManager-be/TransportManager.Api/Services/CityService.cs
TransportManager-be/TransportManager.Api/Services/CountryService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Cities/CityDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Cities/CityListDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Cities/CreateCityRequestDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Countries/CountryDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/ICityService.cs
TransportManager-be/TransportManager.Api/Services/IServices/ICountryService.cs
TransportManager-be/TransportManager.Api/Services/Mappings/CityMappingProfile.cs
TransportManager-be/TransportManager.Api/Services/Validation/CityFieldRules.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/cities.ts
TransportManager-fe/src/api/countries.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/CityFormFields.tsx
TransportManager-fe/src/components/CreateCityDialog.test.tsx
TransportManager-fe/src/components/CreateCityDialog.tsx
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/layouts/menuEntries.ts
TransportManager-fe/src/pages/CitiesPage.test.tsx
TransportManager-fe/src/pages/CitiesPage.tsx
TransportManager-fe/src/pages/ClientsPage.test.tsx
TransportManager-fe/src/utils/cityForm.test.ts
TransportManager-fe/src/utils/cityForm.ts
TransportManager-fe/src/utils/useVehicleDriverWriteOutcome.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts
docs/DESIGN.md
docs/features/trips/slices/05-view-and-add-cities.implementation.md
docs/features/trips/slices/05-view-and-add-cities.review.md
```

Not to include: ignored files (`bin/`, `obj/`, `openapi/`, `wwwroot/`, `.vs/`, `node_modules/`, local settings, `docs/conversations/`, the local database, and `pre-migration-backups/`). Git already ignores them.

Unexpected items: none. A new database backup of 2026-12-30 in the ignored `pre-migration-backups/` comes from starting the application with the new migration, as the manual script describes.

Suggested commit message:

```text
feat(trips): view the city list and add a city

Every signed-in user can open the new page Gradovi and see the active
cities. Operators and administrators can add a city in one of 47
countries, which the production seed adds when they are missing. Serbia
is selected in advance. A city that repeats the country, postal code,
and name of an existing one is refused, whatever the letter case,
spaces, or hyphens, also when two users save it at the same moment.
Each new city gets an audit entry.
```
