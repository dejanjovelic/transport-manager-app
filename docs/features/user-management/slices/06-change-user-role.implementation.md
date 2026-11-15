# Slice 06 — Change a user's role: implementation record

## Pass 1 - 2026-11-11 - initial

### Implemented

Slice 06, "Change a user's role" (`docs/features/user-management/slices/06-change-user-role.md`).

- `PUT /api/users/{id}/role` with `X-CSRF-TOKEN`, body `{ role, concurrencyStamp }`, `200 UserDto`.
- The checks run in one transaction inside the SQLite busy retry policy, in the order from DESIGN:
  1. Acting administrator re-check: `401`, or an empty `403`.
  2. `404 USER_NOT_FOUND`.
  3. `403 OWN_ACCOUNT_ACTION_FORBIDDEN`.
  4. `409 USER_VERSION_CONFLICT`, compared against the stamp the client sent.
  5. `400 ACCOUNT_INACTIVE`.
  6. `400 LAST_ACTIVE_ADMINISTRATOR`.
- A change replaces every role with exactly the requested one and rotates the security stamp, so every session of that user ends on its next request. It also adds one `UserRoleChanged` audit entry and returns the user with the new version.
- The same single role with a current stamp is a no-op: no write, no audit entry, no ended session.
- Exhausted busy retries return `503 DATABASE_BUSY`.
- Frontend: a `Promeni ulogu` action in the `Radnje` column on `/korisnici`.
  - It is disabled, with an explanation, on the administrator's own row (matched by username) and on a deactivated account.
  - It opens the **Promena uloge korisnika** dialog. The dialog reads the account fresh and moves focus to `Uloga` after the first load.
  - After a `409` it resets the choice to the reloaded role.
  - It updates the row from the response and uses the shared write-failure handling.
- Shared `Dialog`: Escape while focus is in the session warning does nothing. This applies to every user-management dialog.

### Decisions

Resolved one at a time before the preview. Decisions 1–3 and 5 are recorded in `docs/DESIGN.md` with "(Confirmed by the user on 2026-11-11, user-management Slice 06.)".

1. **Audit entry for a role change.**
   - Alternatives:
     - Role lists (recommended): `{ "Roles": { "Old": [...], "New": [role] }, "SecurityStampRotated": true }`.
     - A single `Role { Old, New }` with `Old` null for an invalid-role account.
     - The same as either, without `SecurityStampRotated`.
   - User chose: role lists, with operation `UserRoleChanged`. `Old` is sorted ordinally.
2. **Missing or blank `concurrencyStamp` on the role request.**
   - Alternatives: the same `400` field error as the profile edit, `Verzija naloga je obavezna.` (recommended); or `409`.
   - User chose: the `400` field error.
3. **Role dialog after a `409`.**
   - Alternatives: reset the choice to the reloaded role and stamp, like the profile dialog (recommended); or keep the chosen role and swap only the stamp.
   - User chose: reset.
4. **Verification of criteria 7 and 8.**
   - The `400 LAST_ACTIVE_ADMINISTRATOR` cannot be reached through the API with the confirmed check order. The acting administrator is re-checked first, is an active administrator, and cannot be the target. In the race, `BEGIN IMMEDIATE` serializes the transactions, and the second one fails its actor re-check with `401`.
   - Alternatives:
     - A pure Domain helper with unit tests, plus the integration race test (recommended).
     - A test seam in production code.
     - Return to design.
   - User chose: unit-test the helper. This is a verification decision, so it is recorded here only.
5. **Approval additions (user, with the preview approval):**
   - Condition from Slice 05 Review 1: focus goes to `Uloga` when the form appears, covered by a test and a manual step.
   - Decision: while focus is in the session warning, Escape does nothing. It does not close the warning or the dialog and does not continue the session. Recorded in DESIGN.
     - Finding: the shared `Dialog` handled Escape on `document` regardless of focus, so it closed the open dialog. This is the same issue Slice 05 Review 1 recorded. The fix ignores Escape when focus is in a dialog companion (the session warning). It changes the create and edit dialogs too. The test was red first on the unchanged code: create and edit failed, and the one-time password dialog passed because it has no Escape.
   - Hint wording `Promena uloge završava sve sesije ovog korisnika; korisnik će morati ponovo da se prijavi.`
   - The report must state exactly what M7 showed (see Verification).

Serbian wording approved with the preview:
- `Promeni ulogu`
- `Promena uloge korisnika`
- `Uloga`
- `Izaberite ulogu`
- `Korisničko ime: …`
- `Trenutna uloga: …`
- `Ulogu vašeg naloga može da promeni drugi administrator.`
- `Uloga korisnika nije sačuvana. Pokušajte ponovo.`

The loading and load-failure texts reuse those of the profile dialog.

### Changed files

Backend (`TransportManager-be/TransportManager.Api/`):

- `Controllers/UsersController.cs`: the `PUT {id}/role` action with `[ValidateAntiForgeryToken]` and response types 200/400/401/403/404/409/503. Thin; it forwards to the service.
- `Services/Dtos/Users/ChangeUserRoleRequestDto.cs` (new): `Role` (`[Required]` and `[UserRole]`, message `Izabrana uloga nije ispravna.`) and `ConcurrencyStamp` (`[Required]`, `Verzija naloga je obavezna.`).
- `Services/IServices/IUserManagementService.cs`: `ChangeUserRoleAsync`.
- `Services/UserManagementService.cs`: `ChangeUserRoleAsync` and `ChangeRoleOnceAsync` (the workflow above).
  - New `OwnAccountActionForbidden()` and `ThrowIfFailed`, which maps an Identity concurrency failure to `409`.
  - `ReadActor` was extracted. It replaces two identical blocks in create and profile edit (behavior-preserving) instead of adding a third copy.
- `Domain/ActiveAdministrators.cs` (new): `Counts(isActive, roles)` and `WouldLeaveNone(targetCounts, newRole, otherActiveAdministrators)`.
- `Domain/AuditEntry.cs`: `AuditOperations.UserRoleChanged`.

Frontend (`TransportManager-fe/src/`):

- `api/generated/api-schema.d.ts` (**generated** by `npm run generate:api`): the role endpoint and `ChangeUserRoleRequestDto`.
- `api/users.ts`: `ChangeUserRoleRequest` and `changeUserRole`.
- `components/ChangeUserRoleDialog.tsx` (new): the dialog.
- `pages/UsersPage.tsx`:
  - the `Promeni ulogu` action with its disabled states and explanations;
  - own-row recognition through `useAuth().session.username`;
  - the dialog.
- `components/Dialog.tsx`: Escape is ignored while focus is in a companion (the session warning).
- `utils/userCache.ts` (new): `replaceUserRows` and `fetchUserFresh`, moved out of `EditUserProfileDialog` so that both dialogs share them.
- `components/EditUserProfileDialog.tsx`: uses `utils/userCache.ts`. No behavior change.
- `utils/userForm.ts`: `roleMessage`, now shared.
- `components/CreateUserDialog.tsx`: uses `roleMessage`. No behavior change.

Tests: see below.

Design record: `docs/DESIGN.md`, four additions (decisions 1, 2, 3, and the Escape rule).

Implementation record: `docs/features/user-management/slices/06-change-user-role.implementation.md` (this file).

### Tests added or changed

- `Tests/TransportManager.Api.Tests/Controllers/UserRoleChangeTests.cs` (new, 34 cases):
  - valid change: response, roles, rotated stamp, exactly one audit entry with `Roles` and `SecurityStampRotated` and no stamp values, success log;
  - the affected user's sessions on two clients get `401`; after signing in again, the session role is new;
  - a demoted administrator gets `401`, then `403` from the policy after signing in again (the DESIGN-required test);
  - no role and several roles become exactly one role, with audit `Old` lists;
  - same-role no-op: case-insensitive role, both stamps unchanged, no audit entry, session alive, no log;
  - stale stamp `409` for a different role and for the same role;
  - `404`;
  - own account `403` with a current or a stale stamp (own before stamp);
  - deactivated account `400`, and deactivated plus stale gives `409`;
  - demoting another administrator (normal, locked, pending change) succeeds and leaves one active administrator;
  - promotion to Administrator;
  - **mutual-demotion race** with `TransactionBarrier.Arm(2)`: `[OK, Unauthorized]`, exactly one active administrator, one audit entry;
  - invalid, blank, and missing role give the `role` validation error; missing fields and a blank stamp give camelCase keys;
  - anti-forgery `400`; policy anonymous `401`, restricted `403`, operator `403`;
  - actor deactivated `401`, changed stamp `401`, demoted empty `403`;
  - `503 DATABASE_BUSY` with the retry log.

  Every rejection asserts unchanged roles, both stamps, `IsActive`, and no audit entry. Where the target has a session, it is still valid.
- `Tests/TransportManager.Api.Tests/Domain/ActiveAdministratorsTests.cs` (new, 18 cases): who counts (active single Administrator; not inactive, no role, several roles, operator, viewer); locked and pending-change administrators count; demoting the last one gives true; another remains gives false; keeping Administrator gives false; a target that does not count, including Neispravna uloga or an operator, is skipped.
- `TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx` (new, 22 cases):
  - fresh read on every open, and the newest stamp is sent;
  - loading text, username, current role, hint as the select's description, options, **focus on `Uloga` after load and after the retry read**, no focus move on the 409 reload;
  - body and CSRF header;
  - Neispravna uloga: no preselection, a choice is required, nothing is sent without it;
  - row and cache update without a list refetch;
  - 409 resets to the reloaded role (and to none for Neispravna uloga) and saves with the new stamp;
  - remembered-outcome hint;
  - `LAST_ACTIVE_ADMINISTRATOR`, `ACCOUNT_INACTIVE`, `USER_NOT_FOUND`, and `OWN_ACCOUNT_ACTION_FORBIDDEN` as form errors;
  - field errors;
  - `DATABASE_BUSY`;
  - five unknown-outcome cases;
  - Escape and the in-flight close guard;
  - load retry.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`:
  - **pre-existing test changed:** "shows every column…" now expects `Promeni ulogu` in every actions cell and the own-row explanation on the administrator row. It still asserts every other column and cell as before.
  - New block "role action on the user list": enabled for other active rows, including Neispravna uloga; disabled with an explanation on the own row (a namesake with the same full name is not treated as own) and on a deactivated row, where a click opens nothing; opens the dialog.
- `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx`: the `role` dialog kind was added to every shared dialog rule (R1–R5, session check). There is a new test, red first, for every kind: Escape with focus on `Nastavi sesiju` keeps the dialog and the warning open and sends no renewal.

### Verification performed

All checks ran in the working tree on the final code. The only change after the 10 repeated runs was a whitespace-only test edit for `dotnet format`. After it, build, format, the changed test class, and one more full backend run were repeated.

- `dotnet build TransportManager.sln`: **PASS**, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: **PASS**. The first run failed on whitespace in `ActiveAdministratorsTests.cs` (a comment after `=>`), which was fixed.
- `dotnet test TransportManager.sln`: **PASS**, 555 of 555 (final run). The new classes are 52 tests.
- **Repeated runs** (concurrency slice): 10 full backend runs on one build, with per-run TRX capture. All 10 passed 555 of 555, in 1 min 8 s to 1 min 40 s.
- `npm run generate:api`: run. `npm run check:api`: **PASS**.
- `npm run build` (check:api, tsc, vite): **PASS**.
- `npm run lint`: **PASS**. The first run found an unused assignment in the new test, which was fixed.
- `npm test`: **PASS**, 15 files, 313 tests.
- **Mutation evidence.** A script backed up each file, applied the mutation, ran the targeted tests, restored the file, and verified the restore by SHA-256. All restores were `OK`.

  | Mutation | Result |
  |---|---|
  | M1: no stamp rotation | caught (stamp-rotation assertions: strings equal) |
  | M2: no-op branch removed | caught (same-role test: stamp changed) |
  | M3: loaded stamp compared | caught (stale tests: `400`/`200` instead of `409`) |
  | M4: own check removed | caught (`409`/`200` instead of `403`) |
  | M5: own and stamp checks swapped | caught (own plus stale: `409` instead of `403`) |
  | M6a: helper, inactive counts | caught (unit) |
  | M6b: helper, multi-role counts | caught (unit) |
  | M6c: helper, skip condition removed | caught (unit) |
  | M6d: helper, keeping Administrator triggers | caught (unit) |
  | M6e: service rule call removed | **survived, as expected**: unreachable through the API (decision 4) |
  | M7: actor re-check removed | caught; see below |
  | M8: actor re-check and rule removed | caught: race `[OK, OK]`, no active administrator left |

  **M7 exactly:** with the acting-administrator re-check removed from the role change, the race test expected `[OK, Unauthorized]` and got `[OK, BadRequest]`. The second request passed the actor step, reached the last-active-administrator rule on the first one's committed data, and got `400`. Only the status was captured, not the response code. The deactivated-actor test also failed (`OK` instead of `Unauthorized`). So without the re-check the rule is the guard that keeps one administrator, and M8 shows that without both, both demotions succeed.

  Frontend mutations F1–F7 were all caught:
  - F1: own row not recognized.
  - F2: role action enabled on a deactivated row.
  - F3: after a 409, only the stamp swaps and the chosen role is kept.
  - F4: no focus move after load.
  - F5: focus moves after every load.
  - F6: Escape guard removed (create, edit, and role fail).
  - F7: a Neispravna uloga account preselects a role.

- Artifacts: build outputs, the ignored `openapi/TransportManager.Api.json`, temporary test databases (deleted by the factories), and TRX and log files in the session scratchpad. Mutation backups were removed after restore.
- Real-browser behavior: **NOT VERIFIED** until the manual script below is run.

### Acceptance criteria status

1. Valid change gives `200`, exactly the requested role, a rotated stamp, and one audit entry: **PASS** (`Valid_change_…`, M1).
2. The affected user's next request gets `401`; after signing in again, the new role: **PASS** (`The_affected_users_next_request_…`, `A_demoted_administrator_…`). The real browser is NOT VERIFIED (manual steps 6–7).
3. No role or several roles become exactly one: **PASS** (`An_account_without_exactly_one_role_…`).
4. Same role with the current stamp is a no-op: **PASS** (`Saving_the_same_single_role_…`, M2).
5. Stale stamp gives `409`, also for the same role: **PASS** (`A_stale_stamp_…`, M3).
6. Own `403`, deactivated `400` with the edit message, unknown `404`: **PASS** (own, deactivated, and unknown tests; M4, M5).
7. Demoting the only active administrator gives `400`; the race keeps one administrator: **PASS**. The `400` is verified at unit level only, because it cannot be reached through the API (decision 4). The race is verified by the integration test (`[OK, Unauthorized]`), M7, and M8.
8. Locked and pending-change administrators count: **PASS** at unit level. The helper's inputs are only `IsActive` and roles. The integration test demotes a locked or pending administrator while another one remains.
9. Any rejection writes nothing and ends no session: **PASS** (`AssertNothingWrittenAsync` in every rejection test, plus session checks).
10. Invalid role gives `400` `ValidationProblemDetails` under `role`: **PASS** (`An_invalid_role_…`, `Missing_fields_…`).
11. Dialog disabled with an explanation on the own row and on a deactivated account, and it updates the row: **PASS** in automated tests (`UsersPage.test.tsx`, `ChangeUserRoleDialog.test.tsx`, F1–F3). The real browser is NOT VERIFIED (manual steps 3–5, 8).

Condition (focus on `Uloga`) and decision (Escape in the warning): **PASS** in automated tests (F4–F6). The real browser is NOT VERIFIED (manual steps 5, 10–12).

### Manual test script

Preconditions:

- A bootstrapped administrator (`--bootstrap-admin`).
- Run the backend without a debugger, from the repository root: `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session` (idle 3 min, absolute 8 min, warning lead 1 min).
- Run `npm run dev` in `TransportManager-fe/` and open `https://localhost:5173` in Chrome. Keep DevTools → Network open.
- Accounts created here start with `um06-` so that the cleanup can find them.

1. Sign in as the administrator and click `Korisnici`. On **Korisnici**, use `Novi korisnik` to create `um06-operater` (Ime `Ana`, Prezime `Anić`, role Operater). Write down the temporary password from **Privremena lozinka**, then close that dialog with its close button. Create `um06-vise` and `um06-neaktivan` the same way, both with role Operater.
2. No UI can give an account several roles or deactivate it yet. Close the app's other tabs and stop the backend (Ctrl+C). Open `TransportManager-be/TransportManager.Api/transport-manager.db` in DB Browser for SQLite and run:
   ```sql
   INSERT INTO AspNetUserRoles (UserId, RoleId)
   SELECT u.Id, r.Id FROM AspNetUsers u, AspNetRoles r
   WHERE u.UserName = 'um06-vise' AND r.Name = 'Viewer';
   UPDATE AspNetUsers SET IsActive = 0 WHERE UserName = 'um06-neaktivan';
   ```
   Click **Write Changes**, close DB Browser, and start the backend again with the same command. If DB Browser is left open with unwritten changes, the backend's later writes get `503 DATABASE_BUSY`.
   - Reload `/korisnici` (F5) and sign in again if asked. Expected: `um06-vise` shows `Neispravna uloga` in the **Uloga** column.
3. **Own row.** On your own (administrator) row, look at **Radnje**.
   - Expected: `Promeni ulogu` is greyed out (disabled, not hidden), with `Ulogu vašeg naloga može da promeni drugi administrator.` beneath it, and clicking it does nothing. `Izmeni podatke` on the same row is enabled.
4. **Deactivated account.** Set Status to `Neaktivni`.
   - Expected: on `um06-neaktivan`, `Promeni ulogu` is disabled, with `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.` beneath it. Set Status back to `Aktivni`.
5. **Opening and focus.** Click `Promeni ulogu` on `um06-operater`, using the mouse and no reload.
   - Expected: **Promena uloge korisnika** shows `Učitavanje podataka korisnika...` briefly, then `Korisničko ime: um06-operater`, `Trenutna uloga: Operater`, the `Uloga` select with `Operater` chosen, and the hint `Promena uloge završava sve sesije ovog korisnika; korisnik će morati ponovo da se prijavi.` Network shows `GET /api/users/{id}`.
   - Expected: focus is on the `Uloga` select (a visible focus ring). Pressing the Down arrow changes the choice without clicking first. Close with `Otkaži`.
6. **Session revocation.** Open a private window at `https://localhost:5173` and sign in as `um06-operater` with the temporary password. Change it on the mandatory-change screen to `Lozinka1!x`, then sign in again with it. You are on the home page.
   - In the main window, open `Promeni ulogu` on `um06-operater`, choose `Posmatrač`, and click `Sačuvaj`.
   - Expected: the dialog closes, and the row shows `Posmatrač` without a reload. Network shows one `PUT …/role` with status 200 and no `GET /api/users?…` after it.
7. In the private window, click `Promeni lozinku` (a link, no reload).
   - Expected: the sign-in screen with `Sesija je istekla ili više nije važeća. Izmene koje niste sačuvali su izgubljene. Prijavite se ponovo.`
   - Sign in again as `um06-operater` / `Lozinka1!x`. Expected: the home page, without a `Korisnici` link. Keep the private window open.
8. **Neispravna uloga.** In the main window, open `Promeni ulogu` on `um06-vise`.
   - Expected: `Trenutna uloga: Neispravna uloga` and `Izaberite ulogu` selected. Click `Sačuvaj`. Expected: `Izabrana uloga nije ispravna.` under the select, and no `PUT` in Network.
   - Choose `Operater` and save. Expected: 200, and the row shows `Operater`.
9. **Conflict.** Open `Promeni ulogu` on `um06-operater` and leave it open. In the private window, sign out, then sign in as `um06-operater` with a wrong password (`Pogresna1!`); the failed sign-in changes the account's version. Back in the dialog, choose `Administrator` and click `Sačuvaj`.
   - Expected: `Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`, a new `GET /api/users/{id}`, and the select shows `Posmatrač` again.
   - Choose `Operater` and save. Expected: 200, and the dialog closes.
10. **Escape in the session warning (decision).** Open `Promeni ulogu` on `um06-operater` and choose `Posmatrač` without saving. Then touch nothing for about 2 minutes.
    - Expected: **Sesija uskoro ističe zbog neaktivnosti** appears above the dialog, and focus stays in the dialog.
    - Press Tab until focus is on `Nastavi sesiju`. Press Escape.
    - Expected: the warning and the dialog both stay open, the select still shows `Posmatrač`, focus stays on `Nastavi sesiju`, and Network shows **no** `POST /api/auth/session/activity`.
    - Press Enter. Expected: the warning closes, Network shows `POST /api/auth/session/activity` with 200, and focus returns to the dialog control you tabbed from. Close the dialog with `Otkaži`.
11. Repeat step 10 with `Novi korisnik` (type `um06-x` in `Korisničko ime`) and with `Izmeni podatke` on `um06-operater`.
    - Expected: the same, with no dialog closing and the typed input kept. Close each dialog with `Otkaži` without saving.
12. **Tab cycle.** Open `Promeni ulogu` on `um06-operater`. Press Tab repeatedly, then Shift+Tab repeatedly.
    - Expected: focus moves only among `Uloga`, `Otkaži`, and `Sačuvaj` and wraps at both ends. Press Escape (focus in the dialog). Expected: the dialog closes.

Cleanup: close the private window and stop the backend. Open the database in DB Browser for SQLite, run the following, click **Write Changes**, and close DB Browser. Audit rows are append-only in the application; deleting these dev-database test rows is a manual cleanup of test data only.

```sql
DELETE FROM AspNetUserRoles WHERE UserId IN (SELECT Id FROM AspNetUsers WHERE UserName LIKE 'um06-%');
DELETE FROM AuditEntries WHERE EntityKey LIKE 'um06-%';
DELETE FROM AspNetUsers WHERE UserName LIKE 'um06-%';
```

### Scope check

- The change stays inside the slice: the role endpoint, workflow, rule, audit entry, revocation, dialog, and row action.
- Approved additions:
  - the shared `Dialog` Escape rule (the user's decision; it affects the create and edit dialogs too);
  - the focus condition.
- Small refactors to avoid duplication the slice would add (behavior-preserving, existing tests pass):
  - `ReadActor`;
  - `utils/userCache.ts`;
  - `roleMessage`.
- Left out:
  - the initial focus of the profile edit dialog (Slice 05 Review 1 also noted it; it was not requested here);
  - deactivate, reactivate, reset, and unlock with their own-row states (Slices 07–10).

### Remaining issues

- `400 LAST_ACTIVE_ADMINISTRATOR` and the counting of locked and pending-change administrators are verified only below the API (decision 4). M6e documents that removing the rule call from the service is not detectable by any test.
- The real-browser manual script has not been run.

### Git state

- Working branch: `claude/user-management-change-user-role`.
- Base: `master` at `6269c23003dae67365d58c8d24b4e4af39a37bf4`. HEAD is the same commit (no commits made).
- The working tree contains only the reported slice changes: 14 modified files and 8 new files, including this record. There are no unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The real-browser manual script is open: the user runs it and reports the results.

## Pass 2 - 2026-11-14 - correction

### Implemented

Correction pass for Slice 06 (Change a user's role), before commit. The contract is the user's request after the manual test, with these items:

1. The Slice 05 Review 1 condition: when the **Izmena podataka korisnika** form appears after loading, focus moves to `Ime`.
2. The user's change request for buttons blocked by a rule (own row, deactivated account), extended on approval to `Novi korisnik` at the active-account limit:
   - not-allowed cursor;
   - the reason in a tooltip on hover and keyboard focus instead of text below the button;
   - `aria-disabled` instead of `disabled`, so the button stays focusable;
   - a click does nothing;
   - the reason stays linked through `aria-describedby`.

   Only a button waiting for the server stays `disabled`, with the wait cursor.

Manual test results of Pass 1, as reported by the user: steps 1–12 **PASS**.

- Step 7: the private window showed the session-ended notice when the user switched back to it, before any click. This is consistent with the code: the session check also runs when the page becomes visible again (`visibilitychange` in `SessionLifetimeMonitor.tsx`, covered by `SessionLoss.test.tsx`). After signing in again there is no `Korisnici` link.
- Step 8: the instruction to click `Sačuvaj` before choosing a role was easy to miss. When the user followed it, the error appeared and no `PUT` was sent. Pass 2's script puts each such action in its own step.

### Decisions

- **Buttons blocked by a rule** (the user's decision): the user proposed it, and on approval extended it to every button blocked by a rule, including `Novi korisnik`. There were no alternatives to weigh.
  - Recorded in `docs/DESIGN.md` under "User-management page" → "Buttons blocked by a rule", which covers Slices 07–10.
- Ordinary choices:
  - The busy cursor stays the existing `cursor: wait`. I read "keeps the progress cursor" as "unchanged".
  - The tooltip is CSS-only and positioned beside the button: before it for row actions, after it for `Novi korisnik`. The table's `overflow-x: auto` container would clip a tooltip below the last row or to the right of the last column.
  - Escape hides the tooltip, and the tooltip stays while the pointer is over it (WCAG 1.4.13).
  - Pagination `Prethodna`/`Sledeća` at the ends are a boundary, not a rule with a reason, so they are unchanged.

### Changed files

This pass, beyond the Pass 1 list:

- `TransportManager-fe/src/components/RuleBlockedButton.tsx` (new): the button with an optional `blockedReason`:
  - `aria-disabled` and `aria-describedby` to a `role="tooltip"` element;
  - a click guard;
  - Escape sets a dismissed state, which is reset on blur and mouse leave;
  - `disabled` stays only for waiting on the server.
- `TransportManager-fe/src/pages/UsersPage.tsx`: `Izmeni podatke`, `Promeni ulogu`, and `Novi korisnik` use `RuleBlockedButton`; the explanation paragraphs below the buttons are gone. `Novi korisnik` stays `disabled` until the list has loaded, and is blocked by the rule at the limit.
- `TransportManager-fe/src/styles/main.scss`:
  - `button[aria-disabled="true"]` gets the not-allowed cursor, the dimmed look, and no hover change;
  - the `.blocked-action` tooltip styles;
  - `button:disabled` keeps `cursor: wait`.
- `TransportManager-fe/src/components/EditUserProfileDialog.tsx`: `setFocus("firstName")` once after the first load, using the same pattern as `ChangeUserRoleDialog`.
- Tests: `TransportManager-fe/src/pages/UsersPage.test.tsx`, `TransportManager-fe/src/components/EditUserProfileDialog.test.tsx`.

Design record: `docs/DESIGN.md`, the new "Buttons blocked by a rule" entry.

Implementation record: this entry.

### Tests added or changed

- `EditUserProfileDialog.test.tsx`, new:
  - focus moves to `Ime` after a delayed load (red on the unchanged code);
  - focus does not move back to `Ime` after a 409 reload.
- `UsersPage.test.tsx`:
  - new helper `expectBlockedByRule`: not `disabled`, `aria-disabled="true"`, accessible description equal to the reason, `role="tooltip"` element with the reason, focus after a click, and no dialog after click, Enter, or Space;
  - **changed:** the edit action on a deactivated account, which also checks for no `GET`;
  - **changed:** the role action on the own row and on a deactivated account;
  - **changed:** `Novi korisnik` at 6 and 7 active accounts;
  - **changed:** the enabled cases also assert no `aria-disabled`;
  - **changed:** `Novi korisnik` before the list loads is `disabled`, with no `aria-disabled` and no description;
  - new: a blocked role button can be reached with Tab; Escape keeps focus and the description and sets the dismissed state; moving focus away clears it.
  - The "shows every column…" test is unchanged and still passes, because the tooltip text stays in the actions cell.

### Verification performed

All checks ran in the working tree on the final code; only `docs/DESIGN.md` and this record changed after them.

- Focused: `npx vitest run` on `UsersPage`, `EditUserProfileDialog`, `ChangeUserRoleDialog`, and `DialogSessionInteraction`: **PASS**, 104/104.
- The new initial-focus test on the unchanged `EditUserProfileDialog`: **FAIL**, as expected (red first).
- Mutation: removing the click guard in `RuleBlockedButton`: caught, 5 tests failed. The file was restored from a copy and verified identical.
- `npm test`: **PASS**, 15 files, 316 tests.
- `npm run lint`: **PASS**.
- `tsc -b`: **PASS**.
- `npm run build`: **PASS**. It includes `check:api` and overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot` build output.
- `npx sass src/styles/main.scss`: compiles; the generated tooltip and `aria-disabled` selectors were inspected.
- Backend build and tests: **NOT RUN** in this pass, because no backend file changed. The Pass 1 results stand.
- Cursor, tooltip visibility, hover persistence, and position: jsdom renders no CSS, so these are **NOT VERIFIED** until the manual script below is run.

### Acceptance criteria status

1–10: **PASS**, unchanged from Pass 1. No backend change in this pass; the Pass 1 evidence stands.

- Criterion 2's real-browser part is now verified by the user's manual steps 6–7.

11. The dialog is blocked with a reason on the own row and on a deactivated account, and the save updates the row: **PASS** in automated tests (`UsersPage.test.tsx`, `ChangeUserRoleDialog.test.tsx`).
    - The Pass 1 browser steps 3–5 and 8 passed for the earlier presentation.
    - The new presentation (cursor and tooltip) is **NOT VERIFIED** in a real browser: manual steps 2–7 below.

Pass 1 condition and decision (focus on `Uloga`, Escape in the warning): **PASS**, verified by the user's manual steps 5 and 10–12.

Correction items:

- Item 1 (edit dialog focus): **PASS** in automated tests. The real browser is **NOT VERIFIED** (manual step 8).
- Item 2 (buttons blocked by a rule): **PASS** in automated tests for the attributes, focusability, inertness, description, and Escape state. The real-browser look and behavior are **NOT VERIFIED** (manual steps 2–7, 9–11).

### Manual test script (changed parts only)

Preconditions:

- Run the backend without a debugger, from the repository root: `dotnet run --project TransportManager-be/TransportManager.Api`.
- Run `npm run dev` in `TransportManager-fe/` and open `https://localhost:5173` in Chrome with DevTools → Network open.
- Test accounts start with `um06-`.

1. **Setup.** Sign in as the administrator and click `Korisnici`.
   - On **Korisnici**, use `Novi korisnik` to create `um06-operater` and `um06-neaktivan` (any first and last name, role Operater). Close each **Privremena lozinka** dialog with its close button.
   - Close the app's other tabs and stop the backend (Ctrl+C). Open `TransportManager-be/TransportManager.Api/transport-manager.db` in DB Browser for SQLite and run:
     ```sql
     UPDATE AspNetUsers SET IsActive = 0 WHERE UserName = 'um06-neaktivan';
     ```
   - Click **Write Changes**, close DB Browser, and start the backend again. If DB Browser stays open with unwritten changes, later saves fail with `503 DATABASE_BUSY`.
   - Reload `/korisnici` (F5) and sign in again if asked.
2. **Cursor and look, own row.** On your own (administrator) row, hover the mouse over `Promeni ulogu`. Do not click.
   - Expected: the not-allowed cursor (a circle with a slash), the button dimmed, and no hover color change.
   - Expected: a dark tooltip to the left of the button with `Ulogu vašeg naloga može da promeni drugi administrator.`
   - Expected: no explanation text below the button.
   - Hover `Izmeni podatke` on the same row. Expected: the normal pointer, no tooltip.
3. **Hover persistence.** Move the pointer slowly from `Promeni ulogu` onto the tooltip.
   - Expected: the tooltip stays while the pointer is over it.
   - Move the pointer away from both. Expected: the tooltip disappears.
4. **Click does nothing.** Click `Promeni ulogu` on your own row.
   - Expected: no dialog opens, and Network shows no new request.
5. **Keyboard focus.** Click on an empty area of the page heading. Then press Tab until focus reaches `Promeni ulogu` on your own row. Do not use the mouse.
   - Expected: a focus ring on the button, and the tooltip shows while focus is on it.
   - Press Enter, then Space. Expected: no dialog and no request.
6. **Escape.** With focus still on that button, press Escape.
   - Expected: the tooltip disappears, and the focus ring stays on the button.
   - Press Shift+Tab, then Tab. Expected: back on the button, the tooltip shows again.
   - Now hover the button with the mouse until the tooltip shows, and press Escape. Expected: the tooltip disappears. Move the pointer away and back. Expected: it shows again.
7. **Deactivated account.** Set Status to `Neaktivni`. On `um06-neaktivan`, hover `Izmeni podatke`, then `Promeni ulogu`, and click each one.
   - Expected: both show the not-allowed cursor and the tooltip `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.`
   - Expected: a click opens nothing, and Network shows no `GET /api/users/{id}`.
   - Set Status back to `Aktivni`.
8. **Edit dialog focus.** Click `Izmeni podatke` on `um06-operater` with the mouse.
   - Expected: **Izmena podataka korisnika** shows `Učitavanje podataka korisnika...` briefly, then the form, with the focus ring on `Ime`.
   - Type `x` without clicking. Expected: it appears at the end of `Ime`. Close with `Otkaži` without saving.
9. **`Novi korisnik` at the limit.** Use `Novi korisnik` to create `um06-a1`, `um06-a2`, … one at a time (role Operater), closing **Privremena lozinka** each time, until the page shows `Aktivnih naloga: 6`.
   - Expected: `Novi korisnik` is dimmed with the not-allowed cursor on hover.
   - Expected: a tooltip to the right of the button with `Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).`
   - Expected: no text below the button.
   - Click it. Expected: no dialog.
   - Reach it with Tab. Expected: the tooltip shows; Escape hides it, and focus stays.
10. **Accessible description (optional).** In DevTools → Elements, select `Novi korisnik`, then open the **Accessibility** pane.
    - Expected: **Description** shows the limit text, and `aria-disabled` is `true`.
11. **Busy cursor stays.** In DevTools → Network, set throttling to `Slow 4G` (or `3G`), reload `/korisnici` (F5), and hover `Novi korisnik` at once, while `Učitavanje korisnika...` is shown.
    - Expected: the wait cursor (not the not-allowed cursor), and no tooltip.
    - Set throttling back to `No throttling`.

Cleanup: stop the backend, then open the database in DB Browser for SQLite and run the following. Click **Write Changes** and close DB Browser. This is a manual cleanup of dev-database test data only.

```sql
DELETE FROM AspNetUserRoles WHERE UserId IN (SELECT Id FROM AspNetUsers WHERE UserName LIKE 'um06-%');
DELETE FROM AuditEntries WHERE EntityKey LIKE 'um06-%';
DELETE FROM AspNetUsers WHERE UserName LIKE 'um06-%';
```

### Scope check

- Only the approved correction items changed.
- `Novi korisnik` is included on the user's instruction. It is outside Slice 06, but it is the same rule the user set, recorded for every button blocked by a rule.
- Unchanged:
  - pagination buttons (a boundary, not a rule with a reason);
  - dialog buttons that wait for the server (`disabled`, wait cursor);
  - the backend.

### Remaining issues

- The real-browser parts of the correction (cursor, tooltip, Escape, position, edit dialog focus) are NOT VERIFIED until the manual script above is run.
- The Pass 1 remaining issue still applies: `LAST_ACTIVE_ADMINISTRATOR` is verified only below the API.

### Git state

- Working branch: `claude/user-management-change-user-role`.
- Base: `master` at `6269c23003dae67365d58c8d24b4e4af39a37bf4`. HEAD is the same commit.
- The working tree contains only slice changes:
  - Pass 1's files;
  - this pass's changes to `UsersPage.tsx`, `UsersPage.test.tsx`, `EditUserProfileDialog.tsx`, `EditUserProfileDialog.test.tsx`, `main.scss`, and `docs/DESIGN.md`;
  - the new `RuleBlockedButton.tsx`.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice after the manual script above. A new review is required after this correction pass.

## Pass 3 - 2026-11-15 - correction

### Implemented

The user reported that Pass 2's manual steps 1–11 all **PASS**.

This pass is a CSS-only visual change at the user's request: the blocked-button tooltip now looks like a speech bubble, centered vertically on its button, with an arrow pointing at the button.

- Row actions: the tooltip sits on the left, with the arrow on its right side.
- `Novi korisnik`: the tooltip sits on the right, with the arrow on its left side.

There is no behavior change.

### Decisions

None. The user specified the look; the mechanics are ordinary.

- The arrow is a `::after` border triangle in the gap.
- The hover bridge moved from a transparent border to a `::before` strip. The transparent border would have flattened the rounded corners on the bridge side.
- The button's top margin moved to the `.blocked-action` wrapper, so `top: 50%` is the button's center. `.user-actions` keeps a zero margin, so the layout is unchanged.

### Changed files

- `TransportManager-fe/src/styles/main.scss`:
  - the `.blocked-action` block: margin on the wrapper, centered tooltip with radius `0.85rem`, `::before` bridge, and `::after` arrow per side;
  - `.user-actions` also zeroes the wrapper's margin.
- This record.

### Tests added or changed

None. jsdom applies no styles; the change is verified manually.

### Verification performed

All checks ran in the working tree on the final code.

- `npx sass src/styles/main.scss`: compiles.
- `npm test`: **PASS**, 15 files, 316 tests.
- `npm run lint`: **PASS**.
- `npm run build`: **PASS** (includes `tsc -b`; overwrote the ignored `wwwroot` output).
- Backend: **NOT RUN**, because no backend file changed.

### Acceptance criteria status

1–11 and the Pass 2 correction items: unchanged from Pass 2, which the user has now verified in the browser: **PASS**.

The speech-bubble look is **NOT VERIFIED** until manual check 1 below is run.

### Manual test script

1. **Speech bubble.** On **Korisnici**, check three buttons:
   - hover `Promeni ulogu` on your own row;
   - Tab to `Promeni ulogu` on your own row;
   - with 6 active accounts, hover `Novi korisnik`.

   Expected:
   - The tooltip has clearly rounded corners and is vertically centered on its button.
   - The row tooltip is on the left with a small arrow on its right side pointing at the button. The `Novi korisnik` tooltip is on the right with the arrow on its left side.
   - Moving the pointer from the button across the arrow onto the bubble keeps it open.
   - The buttons sit where they did before: no row height change, and `Novi korisnik` is at the same height.

### Scope check

CSS only, inside the approved tooltip.

### Remaining issues

The speech-bubble look is not yet verified in the browser.

### Git state

- Branch: `claude/user-management-change-user-role`.
- Base: `master` at `6269c23003dae67365d58c8d24b4e4af39a37bf4`, and HEAD is the same commit.
- The working tree contains only slice changes.
- No commit, push, or merge.

### Handoff

Ready for review-slice after manual check 1. A new review is required.

### manual check 
speech-bubble tooltip on Promeni ulogu and on Novi korisnik at the limit — PASS (user, 2026-11-15).
