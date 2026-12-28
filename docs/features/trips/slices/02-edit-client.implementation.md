# Slice 02 — Edit a client: implementation record

## Pass 1 - 2026-12-27 - initial

### Implemented

Trips Slice 02, "Edit a client". An operator or administrator can correct a client's name, city, or tax number with `Izmeni` on the table row or the card. A repeated name or tax number is refused beside its field. A save over someone else's newer change is refused, and the panel then shows the current data.

### Decisions

No material decision was open. The user approved the preview with two additions:

1. `CLIENT_NAME_TAKEN` is shown beside `Naziv` and `CLIENT_TAX_NUMBER_TAKEN` beside `PIB`, as in the panel `Novi klijent`.
2. `CLIENT_VERSION_CONFLICT` is added to the codes that show the hint about an earlier attempt, with a test in the edit panel.

The approved preview also fixed the texts the slice left open. They follow the driver panel: `Izmena podataka klijenta {name}`, `Podaci klijenta {name} su sačuvani.`, `Podaci klijenta nisu sačuvani. Pokušajte ponovo.`, `Podaci klijenta trenutno nisu dostupni.`, `Verzija klijenta je obavezna.`, the column heading `Radnje`, and the accessible name `Izmeni podatke klijenta {name}`. `docs/DESIGN.md` was not changed.

### Changed files

Backend, all under `TransportManager-be/TransportManager.Api/`:

- `Controllers/ClientsController.cs`: `PUT /api/clients/{id}`.
- `Services/ClientService.cs`: the edit with its checks, the unchanged save, and the audit entry. The create now shares the text normalization and the "already taken" check with it; its behavior is the same.
- `Services/IServices/IClientService.cs`: the new operation.
- `Services/Dtos/Clients/UpdateClientRequestDto.cs` (new): the three fields and the version.
- `Services/Validation/ClientFieldRules.cs`: the message for a missing version.
- `Domain/IRepositories/IClientRepository.cs`, `Infrastructure/Repositories/ClientRepository.cs`: a read of one client for a change.
- `Domain/AuditEntry.cs`: the name `ClientUpdated`.

Frontend, all under `TransportManager-fe/src/`:

- `api/clients.ts`: the requests that read and save one client.
- `api/generated/api-schema.d.ts` (generated): the new API types.
- `components/EditClientDialog.tsx` (new): the edit panel.
- `utils/clientCache.ts` (new): replaces the client's row in the loaded list.
- `utils/vehicleDriverWriteFailure.ts`: the added code `CLIENT_VERSION_CONFLICT`.
- `pages/ClientsPage.tsx`: `Izmeni` on the row and the card, and the column `Radnje`.

Documents:

- `docs/features/trips/slices/02-edit-client.implementation.md` (new): this record.

### Tests added or changed

Under `Tests/TransportManager.Api.Tests/`:

- `Controllers/ClientUpdateTests.cs` (new): roles, the anti-forgery header, limits, the order of the checks, stale versions, the unchanged save, the audit entry, both uniqueness rules, old values that become free, four simultaneous cases, the rollback when the audit write fails after the client update, and a busy database.
- `Services/ClientUpdateIndexTests.cs` (new): a unique index violation gives the right refusal. A request cannot reach this case, because the check runs under the write lock, so the test makes the first check miss.

Under `TransportManager-fe/src/`:

- `components/EditClientDialog.test.tsx` (new): the panel, the updated row and card, both refusals beside their fields, the conflict with the reload, a failed reload, and the lost connection with the hint.
- `pages/ClientsPage.test.tsx`: `Izmeni` and the column `Radnje` by role, on rows and cards.
- `utils/vehicleDriverWriteFailure.test.ts`: the added code.

### Verification performed

All on the final code in the working tree, except the backend mutations, which ran in temporary copies, and the two probes before the preview.

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `dotnet test Tests/TransportManager.Api.Tests`: PASS, the full suite 10 times in a row on one build, 1295/1295 in every run, 2 min 42 s to 3 min 2 s each. No intermittent failure.
- `npm run generate:api`: PASS; a second run produced the same file. `npm run build` (includes `check:api`) and `npm run lint`: PASS.
- `npm test`: PASS, 1178/1178 in 61 files, 2 min 12 s, with no backend test running. This is longer than the usual minute, as in Slice 01; nothing failed or timed out, and the cause was not investigated.
- Backend mutations, each caught:
  - the access policy removed: `Viewer_restricted_and_anonymous_callers_are_refused...`
  - the anti-forgery check removed: `Missing_or_invalid_anti_forgery_token...`
  - the version not checked: `Stale_version_returns_409...` and two others
  - the "already taken" check before the version: `Stale_version_is_reported_before_a_taken_name...`
  - a client conflicting with its own name (9 failed tests) or its own tax number (10 failed tests); the names of these tests were not captured
  - a change of letter case only ignored: `Own_name_or_tax_number_in_another_spelling...`
  - the client committed before the audit entry: `Failed_audit_write_after_the_client_update...`
  - the transaction started after the checks: `Of_two_simultaneous_edits_of_one_client...`. The cases with two clients still passed, because the unique indexes protect them as well.
  - the unique index violation not handled: `Unique_index_violation_returns...`
- Frontend mutations, each caught: the hint code missing, the name refusal not beside its field, the tax number refusal beside the wrong field, `Izmeni` for every role, the row not updated, the old version kept after a reload, and the form not refilled after a reload. The files were restored and compared byte for byte.
- Artifacts: rebuilt `wwwroot/` and `openapi/`, build output, and test logs, all ignored by Git. The development database was read only through a copy.

### Acceptance criteria status

1. **Operator and administrator can edit; a viewer gets an empty `403` and no actions column:** PASS, `ClientUpdateTests` and `ClientsPage.test.tsx`.
2. **The comparison value changes with the name and tax number:** PASS, `ClientUpdateTests`.
3. **Changing only the letter case of the own name:** PASS, `ClientUpdateTests`.
4. **A stale version returns `409`, changes nothing, and the panel shows the message and the reloaded values:** PASS, `ClientUpdateTests` and `EditClientDialog.test.tsx` (jsdom). In a real browser NOT VERIFIED.
5. **An unchanged save returns `200` without a new version or audit entry:** PASS, `ClientUpdateTests`.
6. **After a rename, `EntityKey` is the new name and the old name is in `Changes`:** PASS, `ClientUpdateTests`.
7. **The row or card shows the new data:** PASS in jsdom, `EditClientDialog.test.tsx`. In a real browser NOT VERIFIED.

#### Manual test script

You need Edge, your administrator account, and, for part E, your `Posmatrač` account. The script expects the two clients that are in your database now: `Sava` and `Šabac Trans`. It takes less time than a session lasts if you do not pause for 30 minutes. Reload the page only where a step says so.

**A. Backup and start**

1. Stop the application if it is running. In PowerShell at `C:\Projekti\TransportManager`, run:
   `New-Item -ItemType Directory C:\Projekti\tm-backup-client-edit; Copy-Item TransportManager-be\TransportManager.Api\transport-manager.db* C:\Projekti\tm-backup-client-edit`
   Expected: the folder contains `transport-manager.db`, and also the `-wal` and `-shm` files if they exist.
2. Run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`.
3. Open `https://localhost:7155` in Edge, with the window maximized, and sign in as the administrator.
   Expected: the home page.
4. Click `Klijenti` in the side menu (open `☰` first if the menu is hidden).
   Expected: `Sava` and `Šabac Trans`, each with the button `Izmeni` in the last column, `Radnje`.

**B. Edit**

5. In the row `Šabac Trans`, click `Izmeni`.
   Expected: the panel `Izmena podataka klijenta Šabac Trans` opens from the right with `Šabac Trans`, `Šabac`, and `100-123.456`. The cursor is in `Naziv`.
6. Change `Naziv` to `šabac trans` and click `Sačuvaj`.
   Expected: the panel closes, `Podaci klijenta šabac trans su sačuvani.` appears, and the row shows `šabac trans`.
7. In the same row, click `Izmeni`.
   Expected: the panel `Izmena podataka klijenta šabac trans` opens.
8. Change nothing and click `Sačuvaj`.
   Expected: the panel closes and the same message appears.
9. In the same row, click `Izmeni`, change `Naziv` to `SAVA`, and click `Sačuvaj`.
   Expected: under `Naziv`: `Klijent Sava već postoji.` The panel stays open.
10. Change `PIB` to `ATU 123-45678` and click `Sačuvaj`.
    Expected: only under `PIB`: `Klijent sa PIB-om ATU12345678 već postoji: Sava.`
11. Change `Naziv` to `Avala Trans` and `PIB` to `200`, and click `Sačuvaj`.
    Expected: the panel closes, `Podaci klijenta Avala Trans su sačuvani.` appears, and the second row shows `Avala Trans` and `200`. If you switched to another window in between, the row may already be first.
12. Reload the page with F5.
    Expected: `Avala Trans` is now above `Sava`.
13. Click `Novi klijent`, enter `Šabac Trans`, `Šabac`, `100-123.456`, and click `Sačuvaj`.
    Expected: `Klijent Šabac Trans je dodat.` The old name and tax number are free again. The list shows `Avala Trans`, `Sava`, `Šabac Trans`.

**C. Two people edit the same client**

14. In the row `Sava`, click `Izmeni` and change `Grad` to `Niš`. Do not save.
    Expected: the panel stays open with `Niš`.
15. Right-click the Edge tab and choose `Duplicate tab`.
    Expected: a second tab shows the client list without a panel.
16. In the second tab, in the row `Sava`, click `Izmeni`, change `Grad` to `Novi Sad`, and click `Sačuvaj`.
    Expected: `Podaci klijenta Sava su sačuvani.`, and the row shows `Novi Sad`.
17. Close the second tab and return to the first one.
    Expected: the panel is still open with `Niš`.
18. Click `Sačuvaj`.
    Expected: the panel stays open with `Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`, and `Grad` now shows `Novi Sad`.
19. Change `Grad` to `Niš` and click `Sačuvaj`.
    Expected: the panel closes and the row `Sava` shows `Niš`.

**D. Narrow screen**

20. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive` and set the size to 360 × 800.
    Expected: each client is a card with `Izmeni` at the bottom. The page does not scroll sideways.
21. On the card `Sava`, click `Izmeni`, change `Grad` to `Bor`, and click `Sačuvaj`.
    Expected: the panel fits the screen; after saving, the card shows `Bor`.
22. Turn off the device toolbar with Ctrl+Shift+M and close the tools with F12.
    Expected: the table is back.

**E. Viewer**

23. Click `Odjavi se` (open `☰` first if the menu is hidden) and sign in with the `Posmatrač` account.
    Expected: the home page.
24. Click `Klijenti` in the side menu.
    Expected: three clients, no `Izmeni`, no `Radnje` column, and no `Novi klijent`.

**F. Restore**

25. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back.
26. In the same PowerShell folder, run:
    `Remove-Item TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Projekti\tm-backup-client-edit\* TransportManager-be\TransportManager.Api`
    Expected: no error.
27. Start the application as in step 2, sign in as the administrator, and open `Klijenti`.
    Expected: only `Sava` (`Beograd`) and `Šabac Trans` (`100-123.456`), as before the test.

### Scope check

The change stayed inside the slice. Not included: search and filters, deactivation, and the refusal to edit an inactive client (Slice 04). Until then the API would accept an edit of an inactive client, but the application cannot make a client inactive.

### Remaining issues

- The manual script has not been run by the user.

### Git state

- Working branch: `claude/trips-edit-client`.
- Base: `master` at `08c02dc839cf5603c51ffcd7e38deebe381a8340`. HEAD is the same commit.
- The working tree contains only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser check waits for the manual script, which hides no known defect.
