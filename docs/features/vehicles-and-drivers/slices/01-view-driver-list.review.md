# Slice 01 — View the driver list: review record

## Review 1 - 2026-11-20 - ACCEPT

- Base commit: `2dab8ecc185b0e32cead4dd0a381985bedf75798`; HEAD: the same commit (nothing committed). The review covers the working tree: 12 modified tracked files and 21 untracked files.
- Reviewed implementation record: Pass 1 (initial), Pass 2 (manual script correction), and the Pass 2 addendum (manual rerun result).

### Verdict

`ACCEPT`. Every acceptance criterion has a matching implementation and an automated test that I watched fail when the rule was broken. The schema, the API shape, and the frontend match `docs/DESIGN.md`. No defect, rule violation, or blocking verification gap was found. One limitation remains: the real-browser checks (Serbian letters on screen, phone-width layout, restricted-session redirect) rest only on the user's own manual run, which the record reports and I could not repeat.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None.

Review-state limitations (not caused by this slice):

- An existing frontend test fails now and then. In 1 of 5 full frontend runs, `SessionLifetimeMonitor.test.tsx` › "session lifetime › server errors › still reports the connection at local zero on a timeout" failed: `Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"`. The slice did not change this test, the session monitor, or the shared test helpers (the last changes to the test are commits `74da278` and `811e7c0`). One more run ended with exit code 1 before I had saved its summary, so its cause is unknown; the four later runs were saved (3 passed, 1 failed as described). This should be looked at separately; it does not block this slice.

### Acceptance criteria

1. `GET /api/drivers` returns `200` to an `Administrator`, an `Operator`, and a `Viewer` with a normal session — **PASS**. `DriversController` has no `[AllowAnonymous]` and no policy, so the fallback normal-session policy applies. Test: `Every_role_with_a_normal_session_gets_the_list` (one case per role, real host and SQLite).
2. Anonymous `401` and restricted-session `403`, both with an empty body — **PASS**. Tests `Anonymous_request_is_rejected_with_an_empty_401` and `Restricted_session_is_rejected_with_an_empty_403` check the status and the empty body.
3. Only active drivers, sorted by last name, first name, identifier in the Serbian alphabet — **PASS**. `DriverService` filters `IsActive` and sorts with a `sr-Latn-RS` comparer, then by `Id`. The test data are chosen so that plain character-code ordering gives a different result (`Lukić` before `Ljubić`, `Novak` before `Njegoš`, `Čolić` before `Ćirić`, `Čedomir` before `Ćamil`). My own mutations: invariant culture instead of `sr-Latn-RS` → test fails; first-name tie-breaker removed → test fails. A case-insensitive comparer is not detected, but the design sets no rule for letter case in names, so this is not a gap. Browser display of the letters: reported by the user's manual rerun (Pass 2 addendum), not repeated by me.
4. Drivers with the same name keep a stable order across pages — **PASS**. API test with 30 identical names over two pages, plus `DriverServiceTests`, where the repository returns rows in reverse order (SQLite always returns rows in identifier order, so only this test can tell). The identifier mutation was reported by the implementer; I did not repeat it.
5. At most 25 rows; a page beyond the last returns `200` with an empty list and the total; pages `0`/`-1` return `400` `ValidationProblemDetails` — **PASS**. `ListPaging` computes the offset with 64-bit arithmetic. Tests cover 25 and 26 rows, page 3 of 2, `int.MaxValue`, an offset too large for 32 bits, and pages `0`/`-1` (only the `page` error, the Serbian message, `application/problem+json`). My own mutations: `Range` attribute removed → both `400` cases fail; 32-bit offset → paging test fails.
6. Item fields `id`, `firstName`, `lastName`, `phoneNumber`, `note`, `isActive`, `deactivation` (`null` when active), `version` — **PASS**. Test `Each_item_has_exactly_the_agreed_driver_fields` checks the exact property names in order, plus the values and nulls; `Item_carries_the_stored_version` checks a stored version of 7. The deactivation shape and the `Z` time format are covered by `DriverMappingProfileTests`, because no inactive driver can reach the API yet.
7. `Cache-Control: no-store` and `Pragma: no-cache` — **PASS**. Checked on every `200`, `400`, `401`, and `403` in `DriverListTests`.
8. `/vozaci` shows the list to every role, and the home page shows the `Vozači` link to every role — **PASS**. The route sits inside `NormalSessionRoute`, outside `AdministratorRoute`; the link is not role-conditional. Tests in `DriversPage.test.tsx` cover each role for both the page and the link. The real-browser run (Pass 1 steps 10–19) was reported by the user; I did not repeat it.

### Tests and verification

What the tests prove: authorization for all five cases on the real host; the filter, the Serbian sort, and both tie-breakers; the paging limits including overflow; the exact JSON shape and headers; the deactivation mapping and time format; the frontend route, link, columns, cell text, page navigation, empty state, and error state.

What they do not prove: actual rendering in a browser (phone-width layout, fonts showing `č ć đ`), and the `503 DATABASE_BUSY` path of the driver read (the same code shape as the user list, not required by this slice).

Reproduced by me, in an isolated copy of the working tree (tracked and untracked, non-ignored files) in the session scratchpad:

- `dotnet build TransportManager.sln` — succeeded, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes` — exit 0.
- `dotnet test TransportManager.sln` — 672 of 672 passed.
- Five mutations against the driver tests (invariant culture, no first-name tie-breaker, case-insensitive comparer, no `Range` attribute, 32-bit offset), each restored and byte-compared afterwards; results as listed under the criteria.
- `npm ci`, then `npm run generate:api` — the generated file is byte-identical to the committed one.
- `npm run build` — succeeded. `npm run lint` — exit 0.
- `npx vitest run` five times: once with an unsaved summary and exit code 1, three times 412 of 412 passing, once 411 of 412 (the unrelated `SessionLifetimeMonitor` failure above).

Reported by the implementer and not confirmed by me: the identifier and active-filter mutations, the `[AllowAnonymous]` mutation, the AutoMapper license-warning probe, and every manual browser step, including the Pass 2 rerun.

Required checks not run: none. Repeated full backend runs were not needed, because the slice changed only expected migration lists in shared fixtures, not setup, cleanup, or timing.

Artifacts: the isolated copy (including its `bin/`, `obj/`, `openapi/`, `node_modules/`, `wwwroot/` and temporary test databases) was deleted after the review. The saved Vitest outputs remain in the session scratchpad as evidence. The NuGet package cache in the user profile was used and may have received packages. Nothing was written to the real repository except this file; `git status` shows the same 33 entries as before the review.

### Scope assessment

The change stays within the slice. Supporting work needed for the approved behavior, all disclosed in the record:

- AutoMapper 17.0.0, the `UserSecretsId`, and the license-key configuration, approved by the user and recorded in `docs/DESIGN.md`;
- the `deactivatedAt` format decision, recorded in `docs/DESIGN.md`;
- the shared `ListPaging` helper (the user list is unchanged);
- the shared `Pagination` component, which replaces identical markup in `UsersPage.tsx`; all user-list tests pass;
- updated expected migration lists in three migration tests.

Nothing from Slices 02–15 was implemented: no `currentVehicle`, no filters or search, no write endpoints, no `Neaktivan` tooltip.

### Completion-report assessment

- Accurate: the changed-file list matches `git status`; the test counts (672 backend, 412 frontend) and the build, format, and lint results match my runs; the decisions and wording are disclosed; the derived contract matches the design.
- Accurate: the manual-script defect in Pass 1 (`?` instead of Serbian letters) was correctly traced to how Windows PowerShell 5.1 pipes text to `python`, not to the application. The corrected script avoids non-ASCII characters entirely.
- Not confirmed by me: the AutoMapper publish date and the manual browser results.
- Missing: nothing material.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 01, Review 1

Paths that belong to the slice:

```
Tests/TransportManager.Api.Tests/Controllers/DriverListTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
Tests/TransportManager.Api.Tests/Services/DriverMappingProfileTests.cs
Tests/TransportManager.Api.Tests/Services/DriverServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/DriversController.cs
TransportManager-be/TransportManager.Api/Domain/Driver.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IDriverRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261120115904_AddDrivers.Designer.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261120115904_AddDrivers.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/DriverRepository.cs
TransportManager-be/TransportManager.Api/Services/DriverService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/DeactivationDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Drivers/DriverListDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs
TransportManager-be/TransportManager.Api/Services/ListPaging.cs
TransportManager-be/TransportManager.Api/Services/Mappings/DriverMappingProfile.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-be/TransportManager.Api/TransportManager.Api.csproj
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/drivers.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/Pagination.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/PrivateHomePage.tsx
TransportManager-fe/src/pages/UsersPage.tsx
docs/DESIGN.md
docs/features/vehicles-and-drivers/slices/01-view-driver-list.implementation.md
docs/features/vehicles-and-drivers/slices/01-view-driver-list.review.md
```

Do not include (all ignored by Git): `bin/`, `obj/`, `openapi/`, `wwwroot/`, `node_modules/`, `.vs/`, `transport-manager.db`, `pre-migration-backups/` (it now also holds backups from the manual test runs, which may be deleted by hand), `TransportManager.Api.csproj.user`, `.claude/settings.local.json`, `TransportManager-be/.claude/`, `docs/conversations/`.

Unexpected items: none. The AutoMapper license key belongs in user secrets (outside the repository) and must never be added to `appsettings*.json`.

Suggested commit message:

```
feat(drivers): view the driver list

Add the Drivers table and GET /api/drivers: active drivers sorted by
last name, first name and identifier in the Serbian alphabet, 25 per
page. Add the /vozaci page and the Vozači home link for every role.
Introduce AutoMapper (license key from configuration) for the driver
mapping and share list paging and page navigation with the user list.
```
