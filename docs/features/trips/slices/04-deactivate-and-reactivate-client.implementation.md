# Slice 04 — Deactivate and reactivate a client: implementation record

## Pass 1 - 2026-12-29 - initial

### Implemented

Slice 04 — Deactivate and reactivate a client.

An administrator can deactivate an active client and reactivate an inactive one from the row or the card, after a confirmation without a reason. An inactive client cannot be edited, and the refusal of a repeated name or tax number says when the existing client is inactive.

### Decisions

- Icon of the client status action. `docs/DESIGN.md` gave the person icons to every list except vehicles and did not mention clients. Options: A, `circle-minus` and `circle-check` as for vehicles; B, `user-minus` and `user-check` as for drivers. Recommended: A, because a client is a company. The user chose A, on the condition that the existing entries it affects are updated too. Recorded in `docs/DESIGN.md`, "Client and city pages", "Row actions in lists", "Row action buttons", and "Centred dialogs".
- User-visible texts. The user approved them as proposed. Recorded in `docs/DESIGN.md`, "Client and city pages".
- Structure (the user's change to the preview): one client status dialog for both actions, and one private transaction method shared by both on the backend.

### Changed files

Backend:

- `TransportManager-be/TransportManager.Api/Controllers/ClientsController.cs`: the two endpoints with the `Administrator` policy.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: the operation names `ClientDeactivated` and `ClientReactivated`.
- `TransportManager-be/TransportManager.Api/Services/ClientService.cs`: both actions through the shared method `ChangeIsActiveOnceAsync`, the `CLIENT_INACTIVE` refusal on edit, and the text about an inactive existing client.
- `TransportManager-be/TransportManager.Api/Services/IServices/IClientService.cs`: the two operations and the updated rules.

Frontend:

- `TransportManager-fe/src/components/ClientStatusDialog.tsx` (new): the confirmation for both actions.
- `TransportManager-fe/src/pages/ClientsPage.tsx`: the status button and the blocked `Izmeni`, on the row and the card.
- `TransportManager-fe/src/api/clients.ts`: the two API calls.
- `TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts`: the two new codes get the existing hint about an earlier attempt with an unknown outcome.
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated): the two endpoints.

Tests: listed below.

Design record: `docs/DESIGN.md`, the four entries named under Decisions.

Implementation record: `docs/features/trips/slices/04-deactivate-and-reactivate-client.implementation.md` (this file).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/ClientStatusTests.cs` (new): for both actions, the result and version, audit entries, refused callers, anti-forgery, wrong state, unknown client, two simultaneous requests, `409` for a panel opened earlier, rollback after a failed audit write, and a locked database. Also `CLIENT_INACTIVE` before an unchanged save and a taken name, and editing after reactivation.
- `Tests/TransportManager.Api.Tests/Controllers/ClientCreateTests.cs` and `Tests/TransportManager.Api.Tests/Controllers/ClientUpdateTests.cs`: the existing tests with an inactive client now expect the whole new message.
- `TransportManager-fe/src/components/ClientStatusDialog.test.tsx` (new): for both actions, the texts, icons, initial focus, `Otkaži` and Escape, success with focus on the relabelled button (wide and narrow), waiting, failures, and the unknown outcome.
- `TransportManager-fe/src/pages/ClientsPage.test.tsx`: the buttons by role and state on the row and the card, and the blocked `Izmeni`. The existing actions-column test now expects `Deaktiviraj` for an administrator.
- `TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts`: the two codes get the hint; `CLIENT_INACTIVE` does not.

### Verification performed

All on the final code. Build, format, lint, and frontend tests ran in the working tree. Where noted, tests ran in a temporary copy outside the repository.

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- Backend tests: PASS, 1,348 of 1,348, run as two complementary halves at the same time: the controller tests (1,034) in the working tree, and all others (314) in a temporary copy with identical binaries (compared by hash).
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `npm run generate:api`: PASS. `npm run build` (including `check:api`): PASS. `npm run lint`: PASS.
- `npx vitest run`, first full run: FAIL, 1,221 of 1,222, 342 s. `src/pages/VehiclesPage.test.tsx`, "requests the list with each changed control and returns to the first page (narrow screen)", exceeded its 5,000 ms limit (5,043 ms). This slice does not change that page. The laptop was on battery with about 3 GB of free memory.
- `npx vitest run --maxWorkers=6`, second full run: PASS, 1,222 of 1,222, 342 s. An idle run normally takes about 1 minute, so the machine was still slow. The first failure did not repeat and is not explained.
- Repeated runs: the two simultaneous-request tests (one per action) 10 times: PASS, 10 of 10. Ten full runs: NOT APPLICABLE, because the locking and the shared test setup did not change.
- Mutations in temporary copies, each restored and compared with the original. All were caught:

  | Broken rule | Caught by |
  |---|---|
  | An operator may deactivate | the refused-callers test |
  | An operator may reactivate | the refused-callers test |
  | No state check for either action | the wrong-state and simultaneous-request tests |
  | No state check for reactivation | the wrong-state and simultaneous-request tests |
  | The version is not raised | five tests, including the `409` test |
  | An inactive client can be edited | the `CLIENT_INACTIVE` test |
  | The inactive text is never added | the create and edit tests with an inactive client |
  | The inactive text is always added | the create and edit tests with an active client |
  | An operator sees the status button | three page tests |
  | `Izmeni` is not blocked | the page and dialog tests |
  | A separate button for each state | the four focus-after-success tests |

- Measurement in headless Edge of the built page, with a stand-in API and long values (a 76-character and a 200-character name, a 30-character tax number, inactive clients): PASS.
  - The table does not scroll sideways at 1280 px (1165 px of room) or 1521 px (1166 px).
  - The two buttons need 234 px and stay on one line at 360 px, where 257 px remain beside a scrollbar. They also stayed on one line at 345 px.
  - At 1280 px and 360 px, a click on each action opened the dialog with focus on `Otkaži`, and after success focus was on the relabelled button.
- Check in a visible browser against the real application: NOT RUN; it is the manual script below.

Artifacts: the build replaced the ignored `wwwroot/`, `openapi/`, and build output, and the tests wrote ignored logs under the test output. A read-only look at the local database left empty, ignored `-wal` and `-shm` files next to it; its content did not change. The temporary copies and screenshots are in the session's temporary folder.

### Acceptance criteria status

1. An `Administrator` can do both; an `Operator` and a `Viewer` get an empty `403` and do not see the button: PASS. API and page tests per role.
2. The wrong state returns the matching code and changes nothing; of two simultaneous requests one succeeds: PASS. API tests for both actions, repeated 10 times.
3. The confirmation asks for no reason; the audit entry records the user, the time, and the change of `IsActive`: PASS. Dialog test without an input, and the exact audit content.
4. A panel opened before a deactivation or reactivation gets `409` on save: PASS. API test for both.
5. Editing an inactive client returns `CLIENT_INACTIVE`; after reactivation it works again: PASS. API test, and page tests for the blocked button.
6. Repeating an inactive client's name or tax number shows the message that it is inactive: PASS. API tests on create and edit compare the whole message; the forms already show the server's message at the field.
7. After success or `Otkaži`, focus is on the row's status button, also when its label changed: PASS. Frontend tests on the row and the card, and headless Edge for success.
8. The table with long values fits at 1280 px, and the card's buttons stay on one line at 360 px: PASS in headless Edge; NOT VERIFIED in a visible browser (manual script, part D).

#### Manual test script

You need Edge and your administrator account. The script expects the three active clients that are in your database now: `Avala Trans` (`200`), `Sava` (`ATU12345678`), and `Šabac Trans` (`100-123.456`). It uses the normal session; do not pause for 30 minutes. Reload the page only where a step says so.

**A. Backup and start**

1. Stop the application if it is running. In PowerShell at `C:\Projekti\TransportManager`, run:
   `New-Item -ItemType Directory C:\Projekti\tm-backup-client-status; Copy-Item TransportManager-be\TransportManager.Api\transport-manager.db* C:\Projekti\tm-backup-client-status`
   Expected: the new folder contains `transport-manager.db`, and also the `-wal` and `-shm` files if they exist.
2. Run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the console reports that it listens on `https://localhost:7155`.
3. Open `https://localhost:7155` in Edge and sign in as the administrator.
   Expected: the home page.
4. Click `Klijenti` in the side menu (open `☰` first if the menu is hidden).
   Expected: three clients. Each row has `Izmeni` and, right after it, `Deaktiviraj` with a minus in a circle.
5. Under `Status`, click `Svi`.
   Expected: the same three clients. From now on a deactivated client stays visible.

**B. Deactivate and reactivate**

6. In the row `Sava`, click `Deaktiviraj`.
   Expected: the dialog `Deaktivacija klijenta`, without a field for a reason. `Otkaži` has the focus.
7. Press Enter.
   Expected: the dialog closes and `Sava` is still `Aktivan`.
8. Press Enter again.
   Expected: the same dialog opens, because the focus returned to `Deaktiviraj` in the row `Sava`.
9. Click the red `Deaktiviraj` in the dialog.
   Expected: the message `Klijent Sava je deaktiviran.` The row is grey, with `Neaktivan`, a pale `Izmeni`, and `Ponovo aktiviraj`.
10. Move the pointer over `Izmeni` in the row `Sava`.
    Expected: `Neaktivan klijent se ne može menjati.`
11. Click `Izmeni` in the row `Sava`.
    Expected: no panel opens.
12. Click `Novi klijent`. In the panel, enter `Naziv` `sava`, `Grad` `Bor`, and `PIB` `999`, then click `Sačuvaj`.
    Expected: under `Naziv`: `Klijent Sava već postoji. Neaktivan je. Obratite se administratoru da ga ponovo aktivira.`
13. Click `Otkaži` in the panel.
    Expected: the panel closes and no client was added.
14. In the row `Sava`, click `Ponovo aktiviraj`.
    Expected: the dialog `Ponovna aktivacija klijenta` with `Klijent Sava biće ponovo aktiviran.`
15. Click `Aktiviraj`.
    Expected: the message `Klijent Sava je ponovo aktiviran.` The row is no longer grey and has `Aktivan`, `Izmeni`, and `Deaktiviraj`.

**C. Two tabs**

16. In the row `Avala Trans`, click `Izmeni`. Leave the panel open.
    Expected: the panel `Izmena podataka klijenta Avala Trans`.
17. Open a second tab at `https://localhost:7155/klijenti`. In the row `Avala Trans`, click `Deaktiviraj`, then the red `Deaktiviraj` in the dialog.
    Expected: `Klijent Avala Trans je deaktiviran.` in the second tab.
18. Go back to the first tab. In the open panel, change `Grad` to `Niš` and click `Sačuvaj`.
    Expected: `Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.` `Grad` is `Šabac` again.
19. Click `Sačuvaj` again.
    Expected: `Neaktivan klijent se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.`
20. Click `Otkaži` in the panel.
    Expected: the panel closes, and `Avala Trans` is grey with `Neaktivan`.
21. In the first tab, click `Deaktiviraj` in the row `Šabac Trans`. Leave the dialog open.
    Expected: the dialog `Deaktivacija klijenta`.
22. In the second tab, click `Deaktiviraj` in the row `Šabac Trans`, then the red `Deaktiviraj` in the dialog.
    Expected: `Klijent Šabac Trans je deaktiviran.` in the second tab.
23. Go back to the first tab and click the red `Deaktiviraj` in the open dialog.
    Expected: `Klijent je već neaktivan.` in the dialog, which stays open.
24. Click `Otkaži`, then close the second tab.
    Expected: in the first tab, `Šabac Trans` is grey with `Neaktivan`.

**D. Widths**

25. In the first tab, click `Izmeni` in the row `Sava`. Enter `Naziv` `Preduzeće za međunarodni transport i špediciju Stojanović-Radovanović d.o.o.`, `Grad` `Sremska Mitrovica – Industrijska zona`, and `PIB` `ATU 12345678-1234567890/123.45`, then click `Sačuvaj`.
    Expected: the message that the client's data is saved, and the row shows the long values.
26. In that row, click `Deaktiviraj`, then the red `Deaktiviraj` in the dialog.
    Expected: the row is grey and has `Ponovo aktiviraj`, the longest button text.
27. Press F12, then Ctrl+Shift+M. Choose `Dimensions: Responsive`, set the size to 1280 × 800, and set the zoom beside it to 100 %.
    Expected: a table without a horizontal scrollbar. `Izmeni` and `Ponovo aktiviraj` are on one line.
28. Change the width to 360.
    Expected: cards. On each card, the two buttons are next to each other on one line, and the page does not scroll sideways.
29. Turn off the device toolbar with Ctrl+Shift+M and close the tools with F12.
    Expected: the normal page.

**E. Restore**

30. Stop the application with Ctrl+C in its terminal.
    Expected: the prompt is back.
31. In the same PowerShell folder, run:
    `Remove-Item TransportManager-be\TransportManager.Api\transport-manager.db*; Copy-Item C:\Projekti\tm-backup-client-status\* TransportManager-be\TransportManager.Api`
    Expected: no error.
32. Start the application as in step 2, sign in as the administrator, and open `Klijenti`.
    Expected: three active clients: `Avala Trans`, `Sava`, `Šabac Trans`.

### Scope check

The change stayed inside the slice. The two codes added to the shared failure helper make the new dialog follow the existing rule for an unknown outcome. Not included: refusing an inactive client on a trip (Slices 11 and 19) and the same actions for cities (Slice 08).

### Remaining issues

- The manual script has not been run by the user.
- One existing vehicle-page test exceeded its time limit in the first of two full frontend runs, on a slow machine. It did not repeat and is not explained.

### Git state

- Working branch: `claude/trips-deactivate-reactivate-client`.
- Base: `master` at `e07d01ab3951d22f68660dbb341f4d644b98bdf8`. HEAD is the same commit.
- The working tree contains only the slice changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The check in a visible browser waits for the manual script, which hides no known defect.

## Manual verification - 2026-12-29 - result reported by the user

No code changed after Pass 1.

- Manual test script, run by the user against the real application: PASS, 32 of 32 steps.
- Difference in steps 20 and 24: the first tab's status filter was on `Aktivni`, not on `Svi` as set in step 5, so the deactivated client left the list when the user returned to the tab. With `Svi`, both clients are shown grey with `Neaktivan`, as expected.
  - This is the documented list behavior: a changed row leaves the filtered view when the list is read again, which also happens when the window regains focus.
  - The page did not reset the filter when the user returned to the tab (checked by reading the code, not by a new test). The filter, the open panel, and the open dialog are state of the same page component, so a reset by reloading or remounting the page would also have closed the panel and the dialog, and both were still open in steps 18 and 23. Otherwise the filter changes only through its own controls. When it was changed to `Aktivni` is not known.
- Acceptance criterion 8 (widths): now PASS in a visible browser too (steps 27 and 28).
- The first remaining issue of Pass 1 (the manual script had not been run) is closed. The one-time timeout of the vehicle-page test stays open and unexplained.

Handoff: Ready for review-slice.
