# Slice 01 — View the client list and add a client: review record

## Review 1 - 2026-12-26 - ACCEPT

- Base commit: `8e9eaaaf6c7ee6d2996052e880170b8bf599e998` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/trips-view-and-add-clients`.
- Implementation-record pass reviewed: Pass 1 (initial).
- Manual test: the user reported that the whole script was run on 2026-12-26 and that all steps match. The development database contradicts this for part E (restore); see "Tests and verification".

### Verdict

**ACCEPT.** Every acceptance criterion is met, and the automated tests fail when the protected behavior is broken. The automated frontend tests have no real layout or browser, so the look and behavior in a real browser rest on the user's manual test and on my small layout measurement in headless Edge. One open decision and one optional improvement do not block the commit.

### Findings

Required findings: None.

Open decisions:

1. **P3 — A name with a combining accent passes the duplicate check.** `Š` can be stored as one character or as `S` followed by a separate accent character; both look the same. This can happen with pasted text.
   - Observed: with `Šabac Trans` saved, a create with the second spelling and another tax number returned `201`. Confirmed with a temporary test. `Domain/ComparisonKey.cs` (`ForName`) changes only spaces and letter case.
   - Consequence: two clients that look identical in the list. The tax number check still stops a repeated client with the same tax number.
   - `docs/DESIGN.md`, "Clients", says that the comparison ignores letter case and extra spaces; it does not mention this case.
   - Decision needed: convert names to the one-character form before comparing, or accept the case. It is cheapest before real clients are entered and before cities use the same comparison (Slice 05), because stored comparison values would otherwise have to be recalculated.

Optional improvements:

1. A name, city, or tax number that is one very long word without spaces does not wrap. With a 200-character word, a card in a 360 px page was 2160 px wide. A realistic long name with spaces fits. The shared card heading and field styles in `src/styles/_lists.scss` have no wrapping rule for this, and this slice did not change them.

### Acceptance criteria

1. **Reading by role; empty `401` and `403` — PASS.** `ClientsController` uses the default policy for reads. `ClientListTests` covers all three roles, anonymous, and restricted sessions on both read endpoints.
2. **Active only, Serbian order, stable, 25 per page, page limits — PASS.** `ClientService.GetClientsAsync` and the shared `ListPaging`. `ClientListTests` checks the order with `Č`, `Đ`, `Dž`, `Lj`, `Nj`, `Š`, `Ž`, equal names across pages, 25 and 26 clients, a page beyond the last, and pages 0 and -1. My probe with the largest page number returned an empty list with the correct total.
3. **Operator and administrator create; a viewer gets an empty `403` and no button — PASS.** `ClientCreateTests` and `ClientsPage.test.tsx`; removing either protection made its test fail.
4. **Field limits and `ATU12345678`; nothing saved otherwise — PASS.** `ClientFieldRules.cs`, `CreateClientRequestDto`. Tests use exact limits (2, 30, 31; 200, 201; 100, 101) and check that nothing was written.
5. **`šabac  trans` refused, `Šabac Trans doo` accepted — PASS.** `ClientCreateTests`; removing the letter-case rule made the test fail.
6. **`100123456` and `100/123 456` refused after `100-123.456` — PASS.** `ClientCreateTests`; no longer ignoring `/` made the test fail.
7. **Simultaneous creates — PASS.** Unique indexes on both comparison values. The test holds both requests until both have passed the first check, for the name, the tax number, and both together. Without the handling of the index error, all three cases returned `500` and failed.
8. **One `ClientCreated` entry on success, none on a refusal — PASS.** Both saves are in one transaction. A test makes the audit write fail after the client insert and checks that no client remains; committing the client earlier made it fail.
9. **`Šifarnici` with `Klijenti` for every role opens the page — PASS.** `ClientsPage.test.tsx`, `AppLayout.test.tsx`, and the user's manual test.
10. **Cards and no table on a narrow screen — PASS.** `ClientsPage.test.tsx` and the user's manual test.

### Tests and verification

Independently reproduced, in an isolated copy in the session's temporary folder:

- `dotnet build`: PASS, 0 warnings. `dotnet format --verify-no-changes`: PASS.
- EF Core check for model changes without a migration: none.
- Full backend suite, 10 runs: 1247/1247 passed in every run, 160 to 191 s each. No intermittent failure.
- `npm run generate:api`: the committed file is unchanged. `npm run build` and `npm run lint`: PASS. The first build attempt failed only because my copy lacked the `bin` folders of `node_modules`; it passed after they were copied.
- Full frontend suite: 1157/1157 in 60 files, 138 s. This is longer than the usual minute; nothing failed or timed out.
- 12 mutations of my own (7 backend, 5 frontend), each caught by the intended test. Backend: letter case in the name comparison, `/` in the tax number comparison, handling of the unique index error, one transaction for the client and its audit entry, the create policy, the anti-forgery check, the active filter. Frontend: the button by role, cards on a narrow screen, menu visibility, reading the list again after a create, the place of the tax number error.
- Headless Edge with the built styles and static test pages: a long realistic name fits a card in a 360 px page and a table in an 880 px page. This did not run the application itself.

Reported by the user, not reproduced by me: the manual script. What the development database shows, read from a copy:

- It supports steps 8 and 9: `Šabac Trans` and `Sava` were created with the expected values, with one audit entry each, and no other client was saved.
- It contradicts step 20: both test clients and the client table are still there. The backup folder from step 1, `C:\Projekti\tm-backup-clients`, does not exist.
- The application's own backup from before the new migration exists: `pre-migration-backups/transport-manager-20261226-090526Z-20261216092816_AddVehicleCurrentDriver.db`.
- The restore step does not test the slice, so this does not affect the acceptance criteria.

The build that the user tested was made after the last change of the application code.

Not verified: a physical touch device and a screen reader. The slice does not require them.

Artifacts: the checks wrote only to the temporary folder, and the copies were deleted. In the project folder this review wrote only this file.

### Scope assessment

The change stayed inside the slice. The shared handling of a lost connection was extended to clients, which the slice needs. The three changed migration test files only add the new migration to the expected lists. There is no edit, search, filter, or deactivation.

### Completion-report assessment

The changed-file list is complete, and the test descriptions match the tests. The build, test, format, lint, and API type results were reproduced. The implementer's own 10 backend runs and mutations were not confirmed as such, but mine lead to the same conclusion. The two decisions of 2026-12-26 are recorded in `docs/DESIGN.md` and implemented as written. The Git state is described correctly.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 01, Review 1

Paths:

```text
Tests/TransportManager.Api.Tests/Infrastructure/DatabaseMigrationTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs
Tests/TransportManager.Api.Tests/Infrastructure/StartupMigrationTests.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Infrastructure/AppDbContext.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/AppDbContextModelSnapshot.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/layouts/menuEntries.ts
TransportManager-fe/src/utils/useVehicleDriverWriteOutcome.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts
TransportManager-fe/src/utils/writeFailure.ts
docs/DESIGN.md
Tests/TransportManager.Api.Tests/Controllers/ClientCreateTests.cs
Tests/TransportManager.Api.Tests/Controllers/ClientListTests.cs
Tests/TransportManager.Api.Tests/Controllers/ClientTestSupport.cs
Tests/TransportManager.Api.Tests/Domain/ClientTests.cs
TransportManager-be/TransportManager.Api/Controllers/ClientsController.cs
TransportManager-be/TransportManager.Api/Domain/Client.cs
TransportManager-be/TransportManager.Api/Domain/ComparisonKey.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IClientRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261226075628_AddClients.Designer.cs
TransportManager-be/TransportManager.Api/Infrastructure/Migrations/20261226075628_AddClients.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/ClientRepository.cs
TransportManager-be/TransportManager.Api/Services/ClientService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Clients/ClientDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Clients/ClientListDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Clients/CreateClientRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IClientService.cs
TransportManager-be/TransportManager.Api/Services/Mappings/ClientMappingProfile.cs
TransportManager-be/TransportManager.Api/Services/Validation/ClientFieldRules.cs
TransportManager-fe/src/api/clients.ts
TransportManager-fe/src/components/ClientFormFields.tsx
TransportManager-fe/src/components/CreateClientDialog.test.tsx
TransportManager-fe/src/components/CreateClientDialog.tsx
TransportManager-fe/src/pages/ClientsPage.test.tsx
TransportManager-fe/src/pages/ClientsPage.tsx
TransportManager-fe/src/utils/clientForm.test.ts
TransportManager-fe/src/utils/clientForm.ts
docs/features/trips/slices/01-view-and-add-clients.implementation.md
docs/features/trips/slices/01-view-and-add-clients.review.md
```

Not to be included: nothing else is modified or untracked. The database, `pre-migration-backups/`, `openapi/`, `wwwroot/`, and build output are ignored by Git. One new ignored file appeared during the slice: the automatic backup of 2026-12-26 named above.

Suggested message:

```text
feat(trips): view the client list and add a client

Add the page Klijenti in the new menu group Šifarnici, open to every role.
Operators and administrators can add a client with a name, city, and tax
number. A repeated name or tax number is refused, also when two saves
happen at the same moment, and each new client gets an audit entry.
```
