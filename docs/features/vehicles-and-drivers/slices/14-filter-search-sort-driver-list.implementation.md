# Slice 14 — Filter, search, and sort the driver list: implementation record

## Pass 1 - 2026-12-23 - initial

### Implemented

vehicles-and-drivers Slice 14, "Filter, search, and sort the driver list".

- `GET /api/drivers` now accepts these parameters next to `page`:
  - `status`: `active` (default), `inactive`, or `all`;
  - `assignment`: `all` (default), `assigned`, or `unassigned`;
  - `search`;
  - `sort`: `lastName` (default), `firstName`, or `vehiclePlate`.

  The value rules are the vehicle list's, through the same binder (`EnumNameModelBinder`). Names are accepted in any letter case. A number, a comma-separated combination, any other value, or a filter or sort parameter given more than once returns `400` `ValidationProblemDetails`, with the parameter name as the error key. An empty value counts as absent. The response shape is unchanged.
- The service filters, searches, and sorts in memory, like the vehicle list.
  - Search is trimmed and uppercased with `sr-Latn-RS` casing. It matches substrings character by character in the first name, last name, and the assigned vehicle's plate.
  - The phone number is compared after removing whitespace, `/`, and `-` from both the stored number and the search text. When nothing remains of the search text, phone numbers are not compared at all. The stored and returned number keeps its entered form.
  - Sorting is ascending. With `vehiclePlate`, drivers without a vehicle come after every driver with one. Ties are broken by last name, then first name (Serbian alphabet), then the identifier.
- `/vozaci` gets the shared filter bar, every control with its label above it:
  - `Status`: the shared switch `Aktivni` / `Neaktivni` / `Svi`;
  - `Vozilo`: `Svi` / `Sa vozilom` / `Bez vozila`;
  - `Sortiranje`: `Prezime` / `Ime` / `Registarska oznaka`;
  - `Pretraga`: the shared search field with the placeholder `Ime, prezime, telefon ili oznaka`.

  Choices apply at once with the current search text. The search applies on `Pretraži` or Enter; typing alone sends nothing. Every change returns to page 1. While a new list loads, the list area keeps its height, as on the user and vehicle lists.
- The search helper that the user list and the vehicle list each had their own identical copy of is now one shared class, `Services/ListSearch.cs`, used by all three list services.

### Decisions

Resolved by the user on 2026-12-23, in the preview approval:

1. **Option texts.** The design fixed the `Vozilo` options but not the sort texts or the search placeholder. Proposed and approved: `Prezime`, `Ime`, `Registarska oznaka`; placeholder `Ime, prezime, telefon ili oznaka`. Recorded in `docs/DESIGN.md`, "Driver list".
2. **Behavior choices.** Approved as proposed, with no design record needed because none changes a confirmed rule:
   - the frontend always sends `status` and `sort`, and sends `assignment` and `search` only when they narrow the list;
   - phone matching treats every whitespace character as a space; other dash characters, such as `–`, are not removed;
   - the list area keeps its height while loading.
3. **One shared search helper (the user's change to the preview).** Instead of adding a third copy of `ContainsSearch`, extract it into one small shared class under `Services/` and use it in `UserManagementService`, `VehicleService`, and `DriverService`. The user and vehicle lists must behave as before, and their existing search tests must pass without edits.
   - Implemented as `ListSearch.Contains`.
   - `ListSearch.Prepare` also moved there. It is the matching half: it trims the search text and uppercases it with the same culture. It was an identical line in both services, and keeping it beside `Contains` keeps the two culture uses together.
   - `UserListTests.cs`, `VehicleListTests.cs`, and the other user and vehicle tests are unchanged and pass.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Services/ListSearch.cs` (new): the shared search helper (decision 3).
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs`: uses `ListSearch` in place of its own copy (decision 3). No behavior change.
- `TransportManager-be/TransportManager.Api/Services/VehicleService.cs`: the same change. No behavior change.
- `TransportManager-be/TransportManager.Api/Services/Models/DriverListQuery.cs` (new):
  - the driver list query record;
  - the enums `DriverStatusFilter`, `DriverAssignmentFilter`, and `DriverSort`, with their API names as `JsonStringEnumMemberName`, as for the vehicle list.
- `TransportManager-be/TransportManager.Api/Controllers/DriversController.cs`: the new query parameters, bound through `EnumNameModelBinder`.
- `TransportManager-be/TransportManager.Api/Services/IServices/IDriverService.cs`: `GetDriversAsync` takes a `DriverListQuery`.
- `TransportManager-be/TransportManager.Api/Services/DriverService.cs`: filtering, the search with the phone rule, and the three sorts with their tie-breakers.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated by `npm run generate:api`): the new query parameters and enum types.
- `TransportManager-fe/src/api/drivers.ts`: type aliases for the status, assignment, and sort values.
- `TransportManager-fe/src/pages/DriversPage.tsx`: the `DriverFilters` form, the filter state with the return to page 1, the request parameters, and the held list height.

Design record:
- `docs/DESIGN.md`, "Driver list": decision 1.

Implementation record:
- `docs/features/vehicles-and-drivers/slices/14-filter-search-sort-driver-list.implementation.md` (this file).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/DriverListTests.cs`:
  - **Status filter:** each value, plus the default.
  - **Assignment filter:** each value, combined with `all` and `inactive` status.
  - **Search:**
    - names: `petrović` and a trimmed `  PETROVIĆ  `; `petrovic` finds nothing;
    - first name;
    - plate: `253` and `bg 253-kl`;
    - Serbian casing: `š`/`Š` find `Šarić`; `s` finds only `Stojanović-Radovanović`, not `Šarić`; `l` and `ljubomir` work as casing, not collation;
    - phone: `0641234`, `064-1234`, `064 / 123 - 4`, and `4567` find both `064 123 4567` and `064/123-4567`; `011` and `11/22` find `011 1122 33`; `0642` finds nothing;
    - an inactive driver is not found in the default view.
  - **Separator-only search:** `-`, `/`, and ` - / ` do not match phone numbers. `-` still finds a hyphen in a plate and in a last name.
  - **Number as entered:** the found phone numbers are returned exactly as stored.
  - **Blank search, and search combined:** a blank search gives the unfiltered view; search combines with `status=all` and with `assigned`.
  - **First-name sort:** Serbian alphabet (`Č` before `Ć`, `Luka` before `Ljubomir`), ties by last name (`Sarić`, `Šarić`, `Žarić`).
  - **Plate sort:** Serbian alphabet (`LZ` before `LJ`, `SA` before `ŠA` before `ZA`); drivers without a vehicle come last, ordered by last name. The seeding order matches neither the identifiers nor the last names.
  - **`400` cases:** every case for each parameter, including `sort=plate`, which is the vehicle list's name, not the driver list's.
  - **Letter case and empty values:** accepted names in any case, and empty values counting as absent.
  - `SeedDriverAsync` can now give a driver a vehicle (`vehiclePlate`).
- `Tests/TransportManager.Api.Tests/Services/DriverServiceTests.cs`: the identifier tie-breaker test now runs for each of the three sorts, with a repository that returns rows in reverse identifier order. An API test cannot show this, because SQLite returns rows in identifier order. The test passes a `DriverListQuery`.
- `TransportManager-fe/src/pages/DriversPage.test.tsx`:
  - `requests the default first page` now expects `{ page: 1, status: "active", sort: "lastName" }`.
  - New `driver list filters` group:
    - labels, option texts, the default values, the search field's placeholder, `enterKeyHint`, icon, and `Pretraži` button, and the default request;
    - each control's request and the return to page 1, on wide and narrow screens (table and cards);
    - typed search text applied with a `Vozilo` or `Sortiranje` change;
    - a new status applied with the search text and page 1;
    - no request when the selected status is clicked again;
    - no previous list under a new status whose read fails, with the held height;
    - an inactive driver found through `Neaktivni`, with its `Neaktivan` tooltip.

### Verification performed

All checks ran in the working tree, on the final code. Only the design record and this file changed after them.

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| Focused backend tests (`DriverListTests`, `DriverServiceTests`, `VehicleListTests`, `UserListTests`) | PASS, 197 |
| `dotnet test TransportManager.sln` | PASS, 1179 |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `npm run generate:api` | PASS; the generated file changed only by the driver list parameters and enums |
| `npx tsc -b` | PASS |
| `npm run build` (includes `check:api`) | PASS |
| `npm run lint` | PASS |
| `npx vitest run src/pages/DriversPage.test.tsx` | PASS, 57 |
| `npm test` from `C:\Projekti\TransportManager\TransportManager-fe` | PASS, 55 files, 1047 tests, 193 s |

The full frontend run took 193 s against the usual idle minute. It ran alone, after the backend tests had finished, and it passed, so no rerun was needed.

Mutation checks. Each mutation was applied to production code, only the targeted tests were run, and the file was restored and confirmed identical by SHA-256 hash:

| Mutation | Caught by |
|---|---|
| Plate sort with ordinal comparison | `Vehicle_plate_sort_follows_the_serbian_alphabet_and_puts_drivers_without_a_vehicle_last` |
| "Drivers without a vehicle last" removed | the same test, and `Listed_names_in_any_case_…(?sort=vehicleplate)` |
| Phone separators not removed | 7 tests, among them the `0641234`, `064-1234`, and `11/22` search cases and `Found_phone_number_is_returned_as_entered` |
| Identifier tie-breaker removed | `Drivers_with_the_same_name_are_ordered_by_identifier_…` for all three sorts |
| Empty phone search allowed to match | `Search_of_only_phone_separators_does_not_match_phone_numbers`, all three cases |
| `assigned` filter ignored | `Assignment_filter_…`, `Blank_search_…`, and `Listed_names_…(?assignment=ASSIGNED)` |
| Frontend: no return to page 1 on a filter change | 4 tests in `driver list filters`, among them the wide and narrow control sequences |

The first run of the frontend mutation used a lower-case `c:\` path. Vitest then executed no tests, so that run was discarded as evidence and rerun from `C:\`.

Artifacts: the builds wrote ignored outputs (`bin/`, `obj/`, `openapi/`, and the frontend build in the backend `wwwroot/`). The test hosts created and deleted temporary SQLite databases.

### Acceptance criteria status

1. **The status and assignment filters return exactly the matching drivers and combine:** PASS. `Status_filter_…` and `Assignment_filter_…_combines_with_the_status_filter`.
2. **`0641234` and `064-1234` find both phone forms, the number is shown as entered, and `-` or `/` alone does not match phones:** PASS.
   - The API returns the stored text: `Search_matches_…`, `Found_phone_number_is_returned_as_entered`, and `Search_of_only_phone_separators_…`.
   - The page displays `phoneNumber` unchanged, as before this slice.
3. **`253` finds the driver of `BG 253-KL`; `š` finds `Š`; `s` does not find `š`:** PASS. The `Search_matches_…` cases.
4. **`vehiclePlate` puts drivers without a vehicle last, and two drivers with the same name keep a stable order:** PASS. `Vehicle_plate_sort_…` and the service tie-breaker test for each sort.
5. **Every invalid parameter returns `400`, and an empty value counts as absent:** PASS. `Unknown_numeric_combined_or_repeated_values_…` and `Listed_names_in_any_case_…`.
6. **The `/vozaci` controls (default switch, labels, `Neaktivan` tooltip, apply rules, return to page 1):** PASS in jsdom, through the `driver list filters` group. The real look of the filter bar in a browser is NOT VERIFIED; see the manual test script.
7. **The filters work identically with the table and with the cards:** PASS in jsdom, through the control-sequence test on wide and narrow screens. The real narrow layout is NOT VERIFIED; see the manual test script.

### Manual test script

Purpose: check the real look of the filter bar on a wide and a narrow screen, and the search and filters against a real database. The script changes data, so it starts with a backup and ends with a restore.

Preconditions:
- An administrator account you can sign in with.
- Chrome or Edge at 100 % zoom, with the window maximised on a screen at least 1280 px wide.
- Existing drivers may also appear in the lists. The search texts below (`testić`, `0997771`) are chosen so that only the test drivers are likely to match. If an existing driver also matches, ignore that row.

1. Stop the application if it runs. In `TransportManager-be/TransportManager.Api/`, copy `transport-manager.db` into a backup folder, together with `transport-manager.db-wal` and `transport-manager.db-shm` if they exist.
   Expected: the copies exist.
2. From the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`. Open `https://localhost:7155` and sign in as the administrator.
   Expected: the home page with the side menu.
3. Click `Vozači`, then `Novi vozač`, three times, and save each with `Sačuvaj`:
   - Ime `Ana`, Prezime `Testić`, Broj telefona `099 777 1234`;
   - `Bora` `Testić`, `099/777-1234`;
   - `Ceca` `Testić`, no phone.

   Expected: a pop-up after each save, and three new rows.
4. Click `Vozila`, then `Novo vozilo`. Enter Registarska oznaka `TS 253-KL`, Marka `Test`, Model `Test`, Početna kilometraža `0`, and choose Vozač `Testić Ceca`. Click `Sačuvaj`.
   Expected: the row `TS 253-KL` with Vozač `Testić Ceca`.
5. Click `Vozači`. Look at the bar above the list.
   Expected:
   - four controls in one row, each with a small label above it: `Status`, `Vozilo`, `Sortiranje`, `Pretraga`;
   - `Aktivni` highlighted in the switch, `Vozilo` showing `Svi`, and `Sortiranje` showing `Prezime`;
   - the search field with a magnifier icon, the grey text `Ime, prezime, telefon ili oznaka`, and a `Pretraži` button next to it.
6. Click in `Pretraga`, type `0997771`, and press Enter.
   Expected: only `Testić Ana` with `099 777 1234` and `Testić Bora` with `099/777-1234`. The numbers are shown as entered.
7. Clear the field, type `099-777`, and click `Pretraži`.
   Expected: the same two rows.
8. Clear the field, type `253`, and press Enter.
   Expected: `Testić Ceca` with `TS 253-KL` under `Vozilo`.
9. Clear the field, type `testić`, and press Enter. Then choose `Sa vozilom` in `Vozilo`, then `Bez vozila`.
   Expected:
   - after Enter: `Testić Ana`, `Testić Bora`, `Testić Ceca`;
   - with `Sa vozilom`: only `Testić Ceca`;
   - with `Bez vozila`: `Testić Ana` and `Testić Bora`.
10. Choose `Svi` in `Vozilo`, then `Registarska oznaka` in `Sortiranje`.
    Expected: `Testić Ceca` first, then `Testić Ana`, then `Testić Bora`.
11. On the row `Testić Bora`, click `Još ▾`, then `Deaktiviraj`. Type `Test` and click `Deaktiviraj`. Do not reload or switch browser tabs before the next step.
    Expected: the row turns grey with `Neaktivan`. It stays in the list until the list is read again.
12. Click `Neaktivni` in the switch. Then move the mouse over `Neaktivan`.
    Expected:
    - `Neaktivni` is highlighted, the search field still shows `testić`, and only `Testić Bora` is listed;
    - the bubble `Deaktivirao: {your first and last name}, {today's date} Razlog: Test` appears.
13. Click `Svi` in the switch.
    Expected: all three `Testić` drivers.
14. Press F12, open the device toolbar with Ctrl+Shift+M, choose "iPhone 12 Pro", and click once inside the page.
    Expected:
    - each control in the filter bar spans the full width, and the switch's three buttons share the width equally;
    - the `Pretraži` button is still visible next to the search field;
    - cards instead of the table.
15. In `Vozilo`, choose `Bez vozila`.
    Expected: the cards `Testić Ana` and `Testić Bora`. Bora's card is muted with `Neaktivan`.
16. Close the device toolbar and stop the application. Delete `transport-manager.db` and any `transport-manager.db-wal` and `transport-manager.db-shm` next to it, then copy the backed-up files back. If the backup had no `-wal` or `-shm` file, do not leave one there.
    Expected: the database is as it was before step 3.

### Scope check

- The change stays inside the slice: the driver list's API parameters, service logic, filter bar, tests, and the approved texts.
- The one approved deviation from the preview is the shared `ListSearch` class (decision 3). It touches `UserManagementService` and `VehicleService` without changing their behavior.
- Not included: an assignment action on the driver list, export and print, and driver reactivation (Slice 15).

### Remaining issues

- The real-browser look of the filter bar (acceptance criteria 6 and 7) waits for the manual test script.
- An unrelated detail, mentioned only: the comment above `SeedDriverAsync` in `DriverListTests.cs` still says that no endpoint creates or deactivates a driver. Both endpoints exist since Slices 02 and 13. It was left unchanged.

### Git state

- Branch: `claude/vehicles-and-drivers-filter-search-sort-driver-list`.
- Base: `master` at `ec9f5c8`. HEAD is the same commit, with no commits on the branch.
- The working tree contains only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The only open item is the manual check of the real-browser layout, which is an environmental limitation and hides no known defect.
