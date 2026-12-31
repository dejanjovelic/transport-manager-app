# Slice 05 — View the city list and add a city: implementation record

## Pass 1 - 2026-12-29 - initial

### Implemented

Slice 05 — View the city list and add a city.

Every role with a normal session can open `/gradovi` and see the active cities. An operator or an administrator can add a city in one of the 47 seeded countries. A city that repeats the country, the postal code, and the name of an existing one is refused.

### Decisions

- Letters in a postal code. `docs/DESIGN.md` said only "letters". Options: only the Latin letters `A`–`Z`, as for the tax number, or any letter. Recommended and chosen: only `A`–`Z`. Recorded in `docs/DESIGN.md`, "Client and city pages".
- Digit in a postal code. The rule did not say whether a code without a digit is valid. Options: at least one digit, or none required. Recommended and chosen: at least one digit. Recorded in the same place.
- "Letters in one form" (the user's addition when approving the preview): the city name is saved with each accented letter as one character, the comparison value is calculated from that form, and a test covers a name pasted with a separate accent. The rule was already in `docs/DESIGN.md`, "Clients", so nothing was added there.
- The user approved the behavior choices and texts of the preview. Two of them were made concrete here:
  - `Učitavanje država...` and `Lista država trenutno nije dostupna.` appear below the disabled dropdown, as for the driver in `Novo vozilo`.
  - The dropdown has a hidden empty option, so that it shows no country while none is chosen. The user cannot choose it.

### Changed files

Backend (under `TransportManager-be/TransportManager.Api/`):

- `TransportManager-be/TransportManager.Api/Domain/Country.cs` (new): the country and the approved list of 47.
- `TransportManager-be/TransportManager.Api/Domain/City.cs` (new): the city; setting the name or the postal code also sets its comparison value.
- `TransportManager-be/TransportManager.Api/Domain/ComparisonKey.cs`: the comparison value of a postal code.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: `CityCreated` and `City`.
- `TransportManager-be/TransportManager.Api/Domain/IRepositories/ICountryRepository.cs`, `TransportManager-be/TransportManager.Api/Domain/IRepositories/ICityRepository.cs`, `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/CountryRepository.cs`, `TransportManager-be/TransportManager.Api/Infrastructure/Repositories/CityRepository.cs` (new): database access.
- `TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs`: both tables, the unique indexes, and the refused delete of a used country.
- `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261229205618_AddCities.cs`, `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261229205618_AddCities.Designer.cs` (new, generated), `TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs` (generated): the migration. Only the line endings were changed by hand, for `dotnet format`.
- `TransportManager-be/TransportManager.Api/Infrastructure/ProductionSeed.cs`: adds each missing country by code.
- `TransportManager-be/TransportManager.Api/Services/CityService.cs`, `TransportManager-be/TransportManager.Api/Services/CountryService.cs`, `TransportManager-be/TransportManager.Api/Services/IServices/ICityService.cs`, `TransportManager-be/TransportManager.Api/Services/IServices/ICountryService.cs` (new): the rules and reads.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Cities/CityDto.cs`, `TransportManager-be/TransportManager.Api/Services/Dtos/Cities/CityListDto.cs`, `TransportManager-be/TransportManager.Api/Services/Dtos/Cities/CreateCityRequestDto.cs`, `TransportManager-be/TransportManager.Api/Services/Dtos/Countries/CountryDto.cs` (new): the API shapes.
- `TransportManager-be/TransportManager.Api/Services/Mappings/CityMappingProfile.cs`, `TransportManager-be/TransportManager.Api/Services/Validation/CityFieldRules.cs` (new): mapping, limits, and messages.
- `TransportManager-be/TransportManager.Api/Controllers/CitiesController.cs`, `TransportManager-be/TransportManager.Api/Controllers/CountriesController.cs` (new): the endpoints.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`: registrations.

Frontend:

- `TransportManager-fe/src/api/cities.ts`, `TransportManager-fe/src/api/countries.ts` (new): the API calls.
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated): the new endpoints and types.
- `TransportManager-fe/src/pages/CitiesPage.tsx` (new): the list, the cards, and `Novi grad`.
- `TransportManager-fe/src/components/CreateCityDialog.tsx`, `TransportManager-fe/src/components/CityFormFields.tsx`, `TransportManager-fe/src/utils/cityForm.ts` (new): the panel, its fields, and its checks.
- `TransportManager-fe/src/App.tsx`, `TransportManager-fe/src/layouts/menuEntries.ts`: the route and the menu entry.
- `TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts`, `TransportManager-fe/src/utils/useVehicleDriverWriteOutcome.ts`: the lost-connection texts for a city, and `CITY_TAKEN` as a refusal that an earlier attempt may have caused.

Tests: listed below.

Design record: `docs/DESIGN.md`, the postal code rule and its message.

Implementation record: `docs/features/trips/slices/05-view-and-add-cities.implementation.md` (this file).

### Tests added or changed

New:

- `Tests/TransportManager.Api.Tests/Controllers/CityCreateTests.cs`: roles, anti-forgery, required fields, limits, unknown country, the repeated city in other spellings (including a separate accent), cities that differ in one value, two simultaneous creates, the audit entry, rollback after the city insert, a locked database, and the refused delete of a used country.
- `Tests/TransportManager.Api.Tests/Controllers/CityListTests.cs`: roles, contents, Serbian order, paging, and errors.
- `Tests/TransportManager.Api.Tests/Controllers/CountryListTests.cs`: roles, and all 47 countries in Serbian order.
- `Tests/TransportManager.Api.Tests/Controllers/CityTestSupport.cs`: shared setup.
- `Tests/TransportManager.Api.Tests/Domain/CityTests.cs`: comparison values.
- `Tests/TransportManager.Api.Tests/Services/CityServiceTests.cs`: equal names are ordered by identifier whatever order the database returns.
- `TransportManager-fe/src/pages/CitiesPage.test.tsx`: menu entry, table, cards, `Novi grad` by role, paging, and empty and failed lists.
- `TransportManager-fe/src/components/CreateCityDialog.test.tsx`: Serbia selected and changeable, loading and failure of the countries, checks, server refusals, and the unknown outcome.
- `TransportManager-fe/src/utils/cityForm.test.ts`: the postal code rule.

Changed:

- `Tests/TransportManager.Api.Tests/Infrastructure/ProductionSeedTests.cs`, `Tests/TransportManager.Api.Tests/Infrastructure/StartupProductionSeedTests.cs`: the country seed, two starts, and a kept row.
- `Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs`: helpers for countries and the name of the new migration.
- `Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs`, `Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs`: the expected migration lists include the new migration.
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`, `TransportManager-fe/src/pages/ClientsPage.test.tsx`: `Šifarnici` now has two entries.
- `TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts`: the city texts and `CITY_TAKEN`.

### Verification performed

All on the final code, in the working tree, except the backend mutations, which ran in temporary copies.

- Baseline before the change: `dotnet build` PASS; backend tests PASS, 1,348 of 1,348.
- `dotnet build TransportManager.sln --no-incremental`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS. An earlier run failed on the line endings of the generated migration; they were corrected.
- `npm run generate:api`: PASS. `npm run build` (including `check:api`): PASS. `npm run lint`: PASS.
- `npx vitest run`: PASS, 1,283 of 1,283, 146 s.
- Backend tests, 10 full runs on one build (because of the simultaneous creates): PASS, 1,417 of 1,417 in every run, 185–200 s each. The source files had the same hash before and after.
- Mutations, each restored from its original bytes. All were caught:

  | Broken rule | Caught by |
  |---|---|
  | A viewer may create a city | the refused-callers test |
  | The name is saved without the one-form conversion | the separate-accent save test |
  | The comparison value skips the conversion | the comparison value test |
  | Both conversions are missing | the test that a pasted separate accent is a repeated city, and three others |
  | The postal code comparison keeps hyphens, spaces, or letter case (three mutations) | the repeated-city and comparison value tests |
  | The repeated-city check ignores the country, the postal code, or the name (three mutations) | the test of cities that differ in one value |
  | The index is not unique | the simultaneous-create test |
  | The index error is not translated | the simultaneous-create test |
  | No transaction | the rollback and simultaneous-create tests |
  | Name limit 99 or 101 | the name limit test |
  | Postal code limit 11 or 13 | the postal code tests |
  | No digit needed; any letter allowed (two mutations) | the refused postal codes test |
  | An unknown country is not checked | the unknown country test |
  | Inactive cities are listed | the list test |
  | Another alphabet for cities or for countries (two mutations) | the order tests |
  | Equal names without, or with a reversed, identifier order (two mutations) | `CityServiceTests` |
  | The seed ignores existing countries | five seed tests |
  | The seed rewrites an existing name | the two kept-row tests |
  | A viewer sees `Novi grad` | the page test by role |
  | Another country is selected in advance | the panel tests |
  | The selected country is reset when the list is read again | the kept-choice test |
  | Frontend: no digit needed, limit 13, limit 101, country not required (four mutations) | the form and panel tests |
  | `CITY_TAKEN` gets no lost-connection hint | the panel and helper tests |

  The missing identifier order survived the first round, because SQLite returns rows in that order anyway. `CityServiceTests` was added for it, and all backend mutations were run again.
- Check in a visible browser against the real application: NOT RUN; it is the manual script below.

Artifacts: the builds replaced the ignored `wwwroot/`, `openapi/`, and build output, and the tests wrote ignored logs under the test output. The local database was not opened by the application; its hash was the same after the migration was generated. A copy of it, the temporary copies for mutations, and the test results are in the session's temporary folder.

### Acceptance criteria status

1. Two starts leave exactly the 47 countries and an existing row unchanged: PASS. Seed and start-up tests.
2. Every role reads cities and countries; anonymous `401`, restricted `403`: PASS. API tests on all three reads.
3. Active cities in Serbian order, stable, at most 25 per page: PASS. API and service tests.
4. An operator and an administrator create; a viewer gets an empty `403` and does not see `Novi grad`: PASS. API and page tests.
5. Limits, required fields, and unknown country: PASS. API tests at the exact limits, and form tests.
6. `bor` with `19 210` or `19-210` is refused: PASS. API tests.
7. A city that differs in one of the three values is accepted: PASS. API tests.
8. `110 00` is stored and shown as typed: PASS. API and page tests.
9. Of two simultaneous creates one succeeds and the other gets `CITY_TAKEN`: PASS. API test with both requests held until both pass the first check.
10. The panel opens with Serbia selected and changeable: PASS in frontend tests; NOT VERIFIED in a visible browser (manual script, part B).

#### Manual test script

You need Edge, your administrator account, and your viewer account. It uses the normal session; do not pause for 30 minutes. Reload the page only where a step says so.

**A. Backup and start**

1. Stop the application if it is running. In PowerShell at `C:\Projekti\TransportManager`, run:
   `New-Item -ItemType Directory C:\Projekti\tm-backup-cities; Copy-Item TransportManager-be\TransportManager.Api\transport-manager.db* C:\Projekti\tm-backup-cities`
   Expected: the new folder contains `transport-manager.db`, and also the `-wal` and `-shm` files if they exist.
2. Run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`. The start also adds the new tables and countries, after its own automatic backup in `pre-migration-backups`.
3. Open `https://localhost:7155` in Edge and sign in as the administrator.
   Expected: the home page.
4. Click `Gradovi` in the side menu (open `☰` first if the menu is hidden).
   Expected: `Gradovi` is below `Klijenti` and has a map pin. The page `Gradovi` shows `Nema gradova za prikaz.` and the button `Novi grad`.

**B. Add cities**

5. Click `Novi grad`.
   Expected: the side panel `Novi grad` with `Naziv`, `Poštanski broj`, and `Država`. The cursor is in `Naziv`, and `Srbija` is selected.
6. Click `Sačuvaj` without entering anything.
   Expected: a message under `Naziv` and one under `Poštanski broj`. The panel stays open.
7. Enter `Naziv` `Bor` and `Poštanski broj` `19210`, then click `Sačuvaj`.
   Expected: the panel closes, the message `Grad Bor (19210, Srbija) je dodat.` appears, and the row shows `Bor`, `19210`, `Srbija`, `Aktivan`.
8. Click `Novi grad`. Enter `Naziv` `bor` and `Poštanski broj` `19-210`, then click `Sačuvaj`.
   Expected: above the buttons, `Grad Bor (19210, Srbija) već postoji.` The input stays.
9. In the same panel, open the `Država` dropdown.
   Expected: the countries in alphabetical order, from `Albanija` to `Vatikan`, with `Češka` right after `Crna Gora`.
10. Choose `Češka`, change `Naziv` to `Prag` and `Poštanski broj` to `110 00`, then click `Sačuvaj`.
    Expected: `Grad Prag (110 00, Češka) je dodat.` The row shows `110 00` with the space.
11. Click `Novi grad`.
    Expected: empty fields, and `Srbija` is selected again.
12. Enter `Naziv` `Šabac` with the keyboard and `Poštanski broj` `15000`, then click `Sačuvaj`.
    Expected: `Grad Šabac (15000, Srbija) je dodat.` The order is `Bor`, `Prag`, `Šabac`.

**C. A name pasted with a separate accent**

13. Open a second PowerShell window and run `Set-Clipboard ("S" + [char]0x030C + "abac")`.
    Expected: no error. The clipboard holds `Šabac` written as `S` and a separate accent.
14. Go back to Edge and click `Novi grad`. Click in `Naziv`, press Ctrl+V, enter `Poštanski broj` `15000`, and click `Sačuvaj`.
    Expected: `Grad Šabac (15000, Srbija) već postoji.`
15. Click `Otkaži`.
    Expected: the panel closes and there are still three cities.

**D. Widths**

16. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive`, set the size to 1280 × 800, and set the zoom beside it to 100 %.
    Expected: a table without a horizontal scrollbar.
17. Change the width to 360.
    Expected: cards with the city name as the heading, `Aktivan` beside it, and `Poštanski broj` and `Država` below. The page does not scroll sideways.
18. Click `Novi grad`.
    Expected: the panel fits the width, and the three fields and both buttons can be reached.
19. Click `Otkaži`, turn off the device toolbar with Ctrl+Shift+M, and close the tools with F12.
    Expected: the normal page.

**E. Viewer**

20. Sign out with `Odjavi se`, then sign in as the viewer and click `Gradovi` in the side menu.
    Expected: the three cities, without the button `Novi grad`.

**F. Restore**

21. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back.
22. In the same PowerShell folder, run:
    `Remove-Item TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Projekti\tm-backup-cities\* TransportManager-be\TransportManager.Api`
    Expected: no error. The database is again as before step 2, so the next start adds the tables and countries again.

### Scope check

The change stayed inside the slice. Not included: editing a city (Slice 06), search, filters, and other sort orders (Slice 07), and deactivation with the text about an inactive existing city (Slice 08). The list therefore has no actions column. Until Slice 08 no user can make a city inactive.

### Remaining issues

- The manual script has not been run by the user.

### Git state

- Working branch: `claude/trips-view-and-add-cities`.
- Base: `master` at `bd78b29914663620e9552c4cd4e60b876354943b`. HEAD is the same commit.
- The working tree contains only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The check in a visible browser waits for the manual script, which hides no known defect.
