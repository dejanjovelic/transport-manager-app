# Slice 03 — Filter, search, and sort the client list: implementation record

## Pass 1 - 2026-12-28 - initial

### Implemented

Trips Slice 03, "Filter, search, and sort the client list". On `/klijenti`, users can choose active, inactive, or all clients, search by name, city, or tax number, and sort by name or city. On a narrow screen the filters are in the existing shared filter box.

### Decisions

No material decision was open. The user approved the preview with three additions:

1. A service test of the identifier tie-breaker for both sorts, with a repository that returns the rows in reverse identifier order. An API test cannot show a missing tie-breaker, because SQLite already returns the rows in identifier order.
2. The approved sort option texts and search placeholder are recorded in `docs/DESIGN.md`, "Client and city pages".
3. The inactive client card shares the style rule of the inactive driver card.

The approved preview also fixed these choices: the options `Naziv` and `Grad`, the placeholder `Naziv, grad ili PIB`, clients of one city sorted by name, inactive clients muted in the table and on the card, and the existing text `Nema klijenata za prikaz.` when nothing matches.

### Changed files

Backend, all under `TransportManager-be/TransportManager.Api/`:

- `Services/Models/ClientListQuery.cs` (new): the query and the allowed values of the status and the sort.
- `Services/ClientService.cs`: the filter, the search, and the sort. The search text is converted to one-character accented letters before comparing.
- `Services/IServices/IClientService.cs`: the list read takes the query.
- `Controllers/ClientsController.cs`: the parameters `status`, `search`, and `sort`.

Frontend, all under `TransportManager-fe/src/`:

- `pages/ClientsPage.tsx`: the filter bar, page 1 after every change, and the muted inactive row and card.
- `api/clients.ts`: the types of the new parameters.
- `api/generated/api-schema.d.ts` (generated): the new parameters.
- `styles/_lists.scss`: `.client-card--inactive` added to the rule of `.driver-card--inactive`.

Documents:

- `docs/DESIGN.md`: the approved texts, in "Client and city pages".
- `docs/features/trips/slices/03-filter-search-sort-client-list.implementation.md` (new): this record.

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/ClientListTests.cs`: the status filter, the search (Serbian letters, an accent typed as a separate character, the tax number as stored), the search with each status, the city sort, the `400` values, and accepted and empty values. The existing test of equal names across pages now also runs for the city sort.
- `Tests/TransportManager.Api.Tests/Services/ClientServiceTests.cs` (new): the identifier tie-breaker for both sorts, with rows in reverse order.
- `TransportManager-fe/src/pages/ClientsPage.test.tsx`: the controls, the apply rules on both layouts, a failed read, the filter box, and the muted row and card. The existing test of the first request now expects `status` and `sort` as well.

### Verification performed

All on the final code in the working tree, except the backend mutations, which ran in temporary copies.

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- Backend tests: PASS, 1330/1330. The suite ran as two parts at the same time: the tests in `Controllers` (1016, 6 min 37 s) and all others (314, 2 min 54 s). This is slower than the usual 3 minutes for the whole suite; the cause was not investigated.
- `npm run generate:api`, `npm run build` (includes `check:api`), and `npm run lint`: PASS.
- `npm test`: PASS, 1189/1189 in 61 files, 2 min 56 s, with no backend test running. This is longer than the usual minute, as in Slices 01 and 02; nothing failed or timed out, and the cause was not investigated.
- Repeated full runs: NOT APPLICABLE. No test infrastructure, concurrency, or timing changed.
- Backend mutations, 13 of 13 caught:
  - no identifier tie-breaker: only by `ClientServiceTests`, for both sorts
  - name sort and city sort with invariant instead of Serbian rules; no name order within a city
  - each of the three status values returning the wrong clients
  - search that ignores accents, without the city, by the tax number without its separators, or without the conversion of separate accents
  - the framework's own reading of `status` and of `sort`, which accepts numbers
- The computer went to standby during the first run of four of these (the three status values and the conversion). They were run again without a standby, with the same results.
- Frontend mutations, 7 caught: page not reset, a choice that ignores the typed text, search not trimmed, a changed status not counted, typed text shown as applied, row not muted, card not muted. A first form of "typed text shown as applied" was not caught, because typing does not redraw that form and so nothing visible changed; a form that does redraw was caught. The file was restored and compared by hash.
- Artifacts: rebuilt `wwwroot/` and `openapi/`, build output, and test logs, all ignored by Git or outside the repository. The development database was read only through a copy.

### Acceptance criteria status

1. **Each filter returns exactly the matching clients, and filters combine with the search:** PASS, `ClientListTests`.
2. **`š` finds `Š`, `s` does not find `š`, and a part of the stored tax number finds the client:** PASS, `ClientListTests`.
3. **Equal sort values keep a stable order across pages:** PASS, `ClientServiceTests` and `ClientListTests`.
4. **Unknown, numeric, combined, or repeated values return `400`; an empty value counts as absent:** PASS, `ClientListTests` for `status` and `sort`. As on the driver list, a repeated `search` or `page` is not refused.
5. **Choices apply at once with the typed text, typing alone sends nothing, and every change returns to page 1:** PASS in jsdom, `ClientsPage.test.tsx`. In a real browser NOT VERIFIED.
6. **The narrow-screen box with `Filteri`, `Aktivni`, `Filteri (1)`, and `Aktivni · „petr“`:** PASS in jsdom, `ClientsPage.test.tsx`; the 860/861 px limit by the existing `FilterBox.test.tsx`. In a real browser NOT VERIFIED.

#### Manual test script

You need Edge, Python (installed on this computer), and your administrator account. The script expects the three clients that are in your database now: `Avala Trans` (`Šabac`, `200`), `Sava` (`Bor`, `ATU12345678`), and `Šabac Trans` (`Šabac`, `100-123.456`). It takes less time than a session lasts if you do not pause for 30 minutes. Reload the page only where a step says so. The return to page 1 cannot be seen with three clients; the automated tests cover it.

**A. Backup and start**

1. Stop the application if it is running. In PowerShell at `C:\Projekti\TransportManager`, run:
   `New-Item -ItemType Directory C:\Projekti\tm-backup-client-filter; Copy-Item TransportManager-be\TransportManager.Api\transport-manager.db* C:\Projekti\tm-backup-client-filter`
   Expected: the folder contains `transport-manager.db`, and also the `-wal` and `-shm` files if they exist.
2. The application cannot make a client inactive yet, so in the same folder run:
   `python -c "import sqlite3; c = sqlite3.connect('TransportManager-be/TransportManager.Api/transport-manager.db'); print(c.execute('UPDATE Clients SET IsActive = 0 WHERE Id = 1').rowcount); c.commit(); c.close()"`
   Expected: `1`. `Avala Trans` is now inactive. The command saves the change and closes the database itself.
3. Run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`.
4. Open `https://localhost:7155` in Edge, with the window maximized, and sign in as the administrator.
   Expected: the home page.
5. Click `Klijenti` in the side menu (open `☰` first if the menu is hidden).
   Expected: `Sava` and `Šabac Trans`. Above them are `Status` with `Aktivni` selected, `Sortiranje` with `Naziv`, and the empty field `Pretraga` with the hint `Naziv, grad ili PIB`.

**B. Filter, sort, and search**

6. Click `Neaktivni`.
   Expected: only `Avala Trans`, in grey text, with the status `Neaktivan`. `Izmeni` still works on it until Slice 04.
7. Click `Svi`.
   Expected: `Avala Trans`, `Sava`, `Šabac Trans`.
8. In `Sortiranje`, choose `Grad`.
   Expected: `Sava` (`Bor`), then `Avala Trans` and `Šabac Trans` (both `Šabac`).
9. In `Pretraga`, type `š`. Do not press Enter.
   Expected: the list does not change.
10. Click `Pretraži`.
    Expected: `Avala Trans` (found by its city) and `Šabac Trans`.
11. Replace the text with `sabac` and press Enter.
    Expected: `Nema klijenata za prikaz.`
12. Replace the text with `100-12` and press Enter.
    Expected: only `Šabac Trans`.
13. Replace the text with `100123` and press Enter.
    Expected: `Nema klijenata za prikaz.`, because the tax number is searched as it is stored, with its hyphen and dot.
14. Replace the text with `bor`. Do not press Enter.
    Expected: the list does not change.
15. Click `Aktivni`.
    Expected: only `Sava`. The click also applied the typed text.

**C. Narrow screen**

16. Reload the page with F5.
    Expected: the starting view again: `Aktivni`, `Naziv`, an empty search, and two clients.
17. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive` and set the size to 860 × 800.
    Expected: the clients are cards. Above them is a closed box with `Filteri` and the line `Aktivni`.
18. Click `Filteri`.
    Expected: the box opens and shows `Status`, `Sortiranje`, and `Pretraga`.
19. In `Pretraga`, type `petr` and click `Pretraži`.
    Expected: `Filteri (1)`, the line `Aktivni · „petr“`, and `Nema klijenata za prikaz.` The box stays open.
20. Empty the field `Pretraga` and click `Svi`.
    Expected: `Filteri (1)`, the line `Svi`, and three cards. The name, city, and tax number of `Avala Trans` are grey.
21. Change the width to 861.
    Expected: the box is gone, the filters are visible with `Svi` selected, and the clients are in a table.
22. Turn off the device toolbar with Ctrl+Shift+M and close the tools with F12.
    Expected: the normal page.

**D. Restore**

23. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back.
24. In the same PowerShell folder, run:
    `Remove-Item TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Projekti\tm-backup-client-filter\* TransportManager-be\TransportManager.Api`
    Expected: no error.
25. Start the application as in step 3, sign in as the administrator, and open `Klijenti`.
    Expected: three active clients: `Avala Trans`, `Sava`, `Šabac Trans`.

### Scope check

The change stayed inside the slice. Not included: deactivation and the refusal to edit an inactive client (Slice 04), changes to the shared filter box, export, and print.

### Remaining issues

- The manual script has not been run by the user.

### Git state

- Working branch: `claude/trips-filter-search-sort-client-list`.
- Base: `master` at `88d2443806bb43f0eda595dd911d1d3afcbdb53a`. HEAD is the same commit.
- The working tree contains only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser check waits for the manual script, which hides no known defect.
