# Slice 01 — View the client list and add a client: implementation record

## Pass 1 - 2026-12-26 - initial

### Implemented

Trips Slice 01, "View the client list and add a client". Every signed-in user can open `/klijenti` from the new side-menu group `Šifarnici` and see the active clients, as a table or as narrow-screen cards. An operator or administrator can add a client in the side panel. A repeated name or tax number is refused, also when two saves happen at the same moment.

### Decisions

Both were decided by the user on 2026-12-26 and are recorded in `docs/DESIGN.md`, "Client and city pages".

1. **Which letters a tax number may contain.** Alternatives: only Latin `A`–`Z`, or letters of any alphabet. Recommendation: only `A`–`Z`, because Cyrillic `АТУ` looks like Latin `ATU` and would let one tax number be saved twice. The user chose `A`–`Z`, with the words "latinična slova A–Z" in the message.
2. **Which error is returned when both the name and the tax number are taken.** The user decided this before alternatives were presented: only `CLIENT_TAX_NUMBER_TAKEN`, also when they belong to two different clients. A taken name is reported on the next save.

The preview, approved by the user, also fixed the texts the slice left open, the place of the two refusals (under their fields), the order of the fields (`Naziv`, `Grad`, `PIB`), and the icons.

### Changed files

Backend, all under `TransportManager-be/TransportManager.Api/`:

- `Domain/Client.cs` (new): the client. Setting the name or tax number also sets its comparison value, so no write path can forget it.
- `Domain/ComparisonKey.cs` (new): the one place that calculates the comparison values, with `sr-Latn-RS` casing.
- `Domain/IRepositories/IClientRepository.cs`, `Infrastructure/Repositories/ClientRepository.cs` (new): reads and the insert.
- `Domain/AuditEntry.cs`: the names `ClientCreated` and `Client`.
- `Infrastructure/AppDbContext.cs`: the `Clients` table with its two unique indexes and the version token.
- `Infrastructure/Migrations/20261226075628_AddClients.cs`, `Infrastructure/Migrations/20261226075628_AddClients.Designer.cs` (new, generated), `Infrastructure/Migrations/AppDbContextModelSnapshot.cs` (generated): the migration. It only creates the table and its indexes.
- `Services/IServices/IClientService.cs`, `Services/ClientService.cs` (new): the list, one client, and the create with its checks and audit entry.
- `Services/Dtos/Clients/ClientDto.cs`, `ClientListDto.cs`, and `CreateClientRequestDto.cs` in the same folder (new): the API shapes.
- `Services/Mappings/ClientMappingProfile.cs` (new): client to API shape.
- `Services/Validation/ClientFieldRules.cs` (new): limits, messages, and the tax number rule.
- `Controllers/ClientsController.cs` (new): the three endpoints.
- `Startup/ServiceCollectionExtensions.cs`: registers the repository and the service.

Frontend, all under `TransportManager-fe/src/`:

- `api/clients.ts` (new): the two requests and the query keys.
- `api/generated/api-schema.d.ts` (generated): the new API types.
- `utils/clientForm.ts`, `components/ClientFormFields.tsx`, `components/CreateClientDialog.tsx` (new): the panel, its fields, and its checks.
- `pages/ClientsPage.tsx` (new), `App.tsx`: the page and its route.
- `layouts/menuEntries.ts`: the group `Šifarnici` with `Klijenti`.
- `utils/vehicleDriverWriteFailure.ts`, `utils/useVehicleDriverWriteOutcome.ts`: the shared handling of a lost connection also covers a client. Their names still say "vehicle driver"; renaming them would touch ten unrelated files.
- `utils/writeFailure.ts`: one comment.

Documents:

- `docs/DESIGN.md`: the two decisions above.
- `docs/features/trips/slices/01-view-and-add-clients.implementation.md` (new): this record.

### Tests added or changed

Under `Tests/TransportManager.Api.Tests/`:

- `Controllers/ClientListTests.cs` (new): roles, `401` and `403`, the API shape, Serbian order, stable order, 25 and 26 clients, a page beyond the last, a page below 1, `404`.
- `Controllers/ClientCreateTests.cs` (new): roles, the anti-forgery header, every limit, both uniqueness rules, the order of the two refusals, three simultaneous-save cases, the audit entry, the rollback when the audit write fails after the client insert, and a busy database.
- `Controllers/ClientTestSupport.cs` (new): setup shared by these two files.
- `Domain/ClientTests.cs` (new): a change of the name or tax number changes the comparison value.
- `Infrastructure/MigrationTestDatabase.cs`, `Infrastructure/DatabaseMigrationTests.cs`, `Infrastructure/StartupMigrationTests.cs`: existing tests that list every migration; the new one was added. They assert the same as before.

Under `TransportManager-fe/src/`:

- `pages/ClientsPage.test.tsx`, `components/CreateClientDialog.test.tsx`, `utils/clientForm.test.ts` (new): the menu group by role, the table, the cards without a table, the button by role, paging, the empty and failed list, and the panel with its checks, refusals, and lost connection.
- `utils/vehicleDriverWriteFailure.test.ts`: the client wording and the two new codes.
- `layouts/AppLayout.test.tsx`: three existing tests that list the menu entries now include `Klijenti`.

### Verification performed

All on the final code in the working tree, except the mutations, which ran in temporary copies.

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS. The first run failed on the line endings of the generated migration; they were corrected.
- `dotnet test Tests/TransportManager.Api.Tests`: PASS, 1247/1247, 2 min 41 s. The first full run failed in the five migration-list tests named above (1242/1247, 5 min 10 s); after they were updated, all passed.
- Repeated runs: the full backend suite 10 times in a row on one build: PASS, 1247/1247 in every run. Eight runs took 2 min 35 s to 2 min 54 s; runs 4 and 5 took 4 min 23 s and 5 min 16 s, with no failure, and the cause was not investigated.
- `npm run generate:api`, `npm run build` (includes `check:api`), `npm run lint`: PASS.
- `npm test`: PASS, 1157/1157 in 60 files, 2 min 20 s. This is longer than the usual minute or so; nothing failed or timed out, and the cause was not investigated.
- Mutations, each caught by the intended test:
  - the create policy removed: `Viewer_restricted_and_anonymous_callers_are_refused...`
  - the name checked before the tax number: `Tax_number_error_comes_first...` and the simultaneous case with both taken
  - the unique index violation not handled: all three simultaneous cases
  - invariant instead of Serbian order, and the active filter removed: `Default_view_has_only_active_clients...`
  - letters of any alphabet accepted, and 31 characters accepted: `Tax_number_outside_the_rules...`
  - the client committed before the audit entry: `Failed_audit_write_after_the_client_insert...`
- Artifacts: rebuilt `wwwroot/` and `openapi/`, build output, and test logs, all ignored by Git. The development database was not opened or changed.

### Acceptance criteria status

1. **Reading by role; empty `401` and `403`:** PASS, `ClientListTests`.
2. **Only active clients, Serbian order, stable, 25 per page, page limits:** PASS, `ClientListTests`.
3. **Operator and administrator create; a viewer gets an empty `403` and no button:** PASS, `ClientCreateTests` and `ClientsPage.test.tsx`.
4. **Field limits and `ATU12345678`; nothing saved otherwise:** PASS, `ClientCreateTests`.
5. **`šabac  trans` refused, `Šabac Trans doo` accepted:** PASS, `ClientCreateTests`.
6. **`100123456` and `100/123 456` refused after `100-123.456`:** PASS, `ClientCreateTests`.
7. **Simultaneous creates: one succeeds, the other gets the matching code:** PASS, `ClientCreateTests`.
8. **One `ClientCreated` entry on success, none on a refusal:** PASS, `ClientCreateTests`.
9. **`Šifarnici` with `Klijenti` for every role opens the page:** PASS in jsdom. The look in a real browser is NOT VERIFIED.
10. **Cards and no table on a narrow screen:** PASS in jsdom. The look in a real browser is NOT VERIFIED.

#### Manual test script

You need Edge, your administrator account, and, for part D, an active account with the role `Posmatrač`. Do not reload the page or type a URL unless a step says so.

**A. Backup and start**

1. Stop the application if it is running. In PowerShell at `C:\Projekti\TransportManager`, run:
   `New-Item -ItemType Directory C:\Projekti\tm-backup-clients; Copy-Item TransportManager-be\TransportManager.Api\transport-manager.db* C:\Projekti\tm-backup-clients`
   Expected: the folder contains `transport-manager.db`, and also the `-wal` and `-shm` files if they exist.
2. Run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`.
3. Open `https://localhost:7155` in Edge, with the window maximized, and sign in as the administrator.
   Expected: the home page.

**B. Wide screen**

4. Look at the side menu. If it is hidden, click `☰`.
   Expected: the group `Šifarnici` with `Klijenti` (a building icon) is below `Glavni meni` and above `Administracija`.
5. Click `Klijenti`.
   Expected: the heading `Klijenti`, the button `Novi klijent`, and the text `Nema klijenata za prikaz.`
6. Click `Novi klijent`.
   Expected: the panel `Novi klijent` slides in from the right with `Naziv`, `Grad`, and `PIB`, and the cursor is in `Naziv`.
7. Click `Sačuvaj`.
   Expected: a red message under each of the three fields.
8. Enter `Šabac Trans`, `Šabac`, `100-123.456`, and click `Sačuvaj`.
   Expected: the panel closes, `Klijent Šabac Trans je dodat.` appears, and the list shows the client with `Aktivan`.
9. Click `Novi klijent`, enter `Sava`, `Beograd`, `ATU12345678`, and click `Sačuvaj`.
   Expected: `Sava` is above `Šabac Trans`.
10. Click `Novi klijent`, enter `šabac trans`, `Bor`, `555`, and click `Sačuvaj`.
    Expected: under `Naziv`: `Klijent Šabac Trans već postoji.` The panel stays open.
11. Change `PIB` to `100123456` and click `Sačuvaj`.
    Expected: only under `PIB`: `Klijent sa PIB-om 100-123.456 već postoji: Šabac Trans.`
12. Change `PIB` to `АТУ999` (copy it from here; these letters are Cyrillic) and click `Sačuvaj`.
    Expected: under `PIB`, the message that contains `latinična slova A–Z`.
13. Click `Otkaži`.
    Expected: the panel closes and the list has two clients.

**C. Narrow screen**

14. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive` and set the size to 360 × 800.
    Expected: each client is a card with its name as the heading, `Aktivan` at the right, and `Grad` and `PIB` under it. There is no table, and the page does not scroll sideways.
15. Click `Novi klijent`.
    Expected: the panel fits the screen, and all three fields and both buttons can be reached.
16. Click `Otkaži`. Turn off the device toolbar with Ctrl+Shift+M and close the tools with F12.
    Expected: the table is back.

**D. Viewer**

17. Click `Odjavi se` (open `☰` first if the menu is hidden) and sign in with the `Posmatrač` account.
    Expected: the home page.
18. Click `Klijenti` in the side menu.
    Expected: both clients are shown, and there is no `Novi klijent` button.

**E. Restore**

19. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back.
20. In the same PowerShell folder, run:
    `Remove-Item TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Projekti\tm-backup-clients\* TransportManager-be\TransportManager.Api`
    Expected: no error. The test clients are gone, and the next start adds the empty client table again.

### Scope check

The change stayed inside the slice. Not included: editing, search, filters, other sort orders, deactivation, the text about an inactive existing client, and an actions column. Until Slice 04 adds that text, a name or tax number held by an inactive client gives the ordinary refusal; no inactive client can exist before then.

### Remaining issues

- The manual script has not been run by the user.

### Git state

- Working branch: `claude/trips-view-and-add-clients`.
- Base: `master` at `8e9eaaaf6c7ee6d2996052e880170b8bf599e998`. HEAD is the same commit.
- The working tree contains only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser check waits for the manual script, which hides no known defect.
