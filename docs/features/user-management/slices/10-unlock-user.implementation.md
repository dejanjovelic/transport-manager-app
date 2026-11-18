# Slice 10 — Unlock a user: implementation record

## Pass 1 - 2026-11-18 - initial

### Implemented

Slice 10, "Unlock a user". An administrator can end another active user's running sign-in lockout through `POST /api/users/{id}/unlock`. Inside one transaction wrapped in the SQLite busy retry policy, on freshly read data, the checks run in this order:

1. Re-check the acting administrator.
2. Unknown id → `404 USER_NOT_FOUND`.
3. Own account → `403 OWN_ACCOUNT_ACTION_FORBIDDEN`.
4. Deactivated account → `400 ACCOUNT_INACTIVE` with `Nalog je neaktivan i ne može se otključati.`

What the unlock writes depends on the account's state:

- **Locked account** (`LockoutEnd` later than the current time): the unlock writes only `LockoutEnd = null` and `AccessFailedCount = 0`, and adds one `UserUnlocked` audit entry. The password and the security stamp stay unchanged, so no session ends.
- **Account that is not locked:** the unlock returns `200` with the unchanged user, without a write or an audit entry.

Exhausted busy retries return `503 DATABASE_BUSY`.

In the frontend, `/korisnici` has an `Otključaj` row action that opens the `Otključavanje korisnika` confirmation dialog. On success, the row is updated from the response, so `Zaključan` disappears and the action becomes blocked. The dialog uses the shared write-failure handling. The action is blocked, not hidden, on the own row, on a deactivated account, and on an account that is not locked, each with a tooltip.

### Decisions

1. **Shape of the unlock audit entry.** The slice asked for "previous and new values" but did not name the operation or the fields. Identity usually resets `AccessFailedCount` to 0 when it locks an account, so the counter is often unchanged.
   - Options offered: (a) always both `LockoutEnd` and `AccessFailedCount`; (b) only the fields whose value changed; (c) facts only, `{ "LockoutCleared": true }`.
   - Recommendation: (a), for consistency with the reactivation entry.
   - User's choice: **(b)**. Operation `UserUnlocked`. `Changes` always contains `LockoutEnd { Old, New: null }`, and contains `AccessFailedCount { Old, New: 0 }` only when the count was not 0.
   - At approval, the user also asked for endpoint tests of both shapes and for a mutation check that always writing `AccessFailedCount` fails a test.
   - Recorded in `docs/DESIGN.md`, in the audit bullets under the administrator account actions.
2. **Unlock UI: confirmation dialog or direct click.**
   - Options offered: a confirmation dialog like deactivate and reset, or a direct click with errors shown above the table.
   - Recommendation: the dialog, because it reuses the shared failure handling unchanged.
   - User's choice: **the confirmation dialog**.
   - Recorded in `docs/DESIGN.md`, "User-management page", under the list of dialogs.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: adds the audit operation `UserUnlocked`.
- `TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs`: adds `UnlockUserAsync`.
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs`: adds `UnlockUserAsync` and `UnlockOnceAsync` (the unlock workflow, the no-op, the audit entry, and the log line `User {UserId} unlocked by administrator {ActorUserId}`, written only on a real unlock).
- `TransportManager-be/TransportManager.Api/Controllers/UsersController.cs`: adds the `POST {id}/unlock` endpoint with `[ValidateAntiForgeryToken]`, returning `UserDto`.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (**generated** by `npm run generate:api`): the unlock endpoint.
- `TransportManager-fe/src/api/users.ts`: adds `unlockUser(id)`.
- `TransportManager-fe/src/components/UnlockUserDialog.tsx` (new): the confirmation dialog.
- `TransportManager-fe/src/pages/UsersPage.tsx`: adds the `Otključaj` row button, its three explanations, and the dialog state.

Tests:
- `Tests/TransportManager.Api.Tests/Controllers/UserUnlockTests.cs` (new)
- `Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs`
- `TransportManager-fe/src/components/UnlockUserDialog.test.tsx` (new)
- `TransportManager-fe/src/pages/UsersPage.test.tsx`

Design record and implementation record:
- `docs/DESIGN.md`: the two decisions above.
- `docs/features/user-management/slices/10-unlock-user.implementation.md`: this record.

### Tests added or changed

**`UserUnlockTests` (17 endpoint tests):**
- **Success:** returns `200` with the user. The stored account equals the earlier snapshot except `LockoutEnd = null` and `AccessFailedCount = 0`, so the password hash, security stamp, profile, roles and lockout setting are unchanged. The audit entry has the actor, operation, entity and `Changes`, and contains no secret. The log line is written.
- **Audit shape** (requested at approval):
  - a locked account with `AccessFailedCount = 0` → `Changes` has only `LockoutEnd`;
  - a locked account with `AccessFailedCount = 2` → `Changes` also has `AccessFailedCount { Old: 2, New: 0 }`.
- **Sign-in and sessions:** while locked, sign-in fails. After the unlock, sign-in with the existing password gives a normal session, and a session opened before the lockout still works.
- **No-op** (no lockout; expired lockout with 2 failures): returns `200` with the unchanged version stamp. Nothing is written, there is no audit entry, and there is no unlock log line.
- **Rejections** (each checks that nothing was written and nothing audited):
  - deactivated account → `400 ACCOUNT_INACTIVE` with the unlock message;
  - own account, even when locked → `403`;
  - unknown id → `404`;
  - missing or invalid anti-forgery token → `400`;
  - administrator policy: anonymous → `401`, restricted administrator → `403`, operator → `403`;
  - acting administrator deactivated or with a changed security stamp → `401`; demoted → empty `403`;
  - exhausted busy retries → `503 DATABASE_BUSY`.

**`UserManagementServiceTests.Unlock_writes_and_audits_only_while_the_lockout_is_still_running`:** the exact time boundary, using an injected clock. A lockout ending 1 s ago or exactly now is a no-op without a write or an audit entry; a lockout ending 1 s from now is unlocked.

**`UnlockUserDialog.test.tsx` (17 tests):**
- the dialog text, no input fields, and focus on `Otkaži`;
- `Otkaži` sends nothing;
- success sends no body with the anti-forgery header, removes `Zaključan` without a refetch, keeps `Čeka promenu lozinke`, caches the account, and blocks the action with `Nalog nije zaključan.`;
- rejections (`400`, `403`, `404`), generic failures, and `DATABASE_BUSY`;
- the five unknown-outcome kinds, which mark the list stale and resend nothing;
- a repeat after an unknown outcome that succeeds;
- the dialog cannot be closed while the request is in flight.

**`UsersPage.test.tsx`:**
- a new "unlock action on the user list" group (5 tests): enabled for other locked active accounts of any role; blocked with its tooltip on the own row even when locked, on a deactivated account even when locked, and on an account that is not locked; the dialog opens for the row's account.
- The existing column test now expects the `Otključaj` button and its explanation in every row's action cell. Only the expected text changed; the test checks the same things as before.

### Verification performed

All checks ran in the working tree, on the final state of the code. Only `docs/DESIGN.md` and this record changed after the last checks, and neither affects them.

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln` | PASS, 652 of 652 |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `npm run generate:api` | PASS; only the unlock endpoint was added |
| `npm run build` (includes `check:api`, `tsc -b`, `vite build`) | PASS |
| `npm run lint` | PASS |
| `npm test` | PASS, 400 of 400 in 19 files |
| Repeated runs | NOT APPLICABLE: no test infrastructure, concurrency or timing code changed |

**Mutation checks.** Each mutation was applied temporarily, the targeted tests ran, and the file was restored and checked by hash or byte comparison. Every mutation was caught:

| Mutation | Caught by |
|---|---|
| Own-account check removed | `The_administrators_own_account_returns_403_even_when_locked_and_nothing_is_written` |
| Inactive check removed | `A_deactivated_account_returns_400_account_inactive_and_nothing_is_written` |
| Lockout ending exactly now treated as locked (`>=`) | `Unlock_writes_and_audits_only_while_the_lockout_is_still_running(0, false)` |
| No-op branch removed (an account that is not locked is written and audited) | 4 tests: both service no-op cases and both endpoint no-op cases |
| Security stamp rotated instead of a plain update | 3 tests, including `After_an_unlock_..._existing_sessions_stay_valid` |
| `AccessFailedCount` always written into `Changes` (requested) | `A_locked_account_with_no_failed_attempts_records_only_the_lockout_end` |
| Frontend: "not locked" rule removed | 3 tests |
| Frontend: own-row rule removed | 2 tests |

**Artifacts:** test runs create and delete temporary SQLite databases. `npm run build` overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`, and the ignored backend `openapi/` document was regenerated.

**Environment:** on this machine, Vitest fails under Git Bash with "failed to find the current suite", even for unchanged test files. When run from PowerShell with the working folder set to `C:\Projekti\…` (uppercase drive letter), it works. All frontend results above come from PowerShell.

### Acceptance criteria status

| # | Criterion | Status | Evidence |
|---|---|---|---|
| 1 | Unlocking a locked active account returns `200`, sets `LockoutEnd = null` and `AccessFailedCount = 0`, adds one audit entry with previous and new values; nothing else changes | PASS | Success test with snapshot comparison; both audit-shape tests; stamp-rotation mutation caught |
| 2 | The user can sign in right away with the existing password, and existing sessions stay valid | PASS (tests) | Sign-in and sessions endpoint test; manual steps 21–24 confirm it in a real browser |
| 3 | Unlocking an account that is not locked returns `200`, writes nothing, adds no audit entry | PASS | Endpoint no-op theory; service boundary test; no-op mutation caught |
| 4 | Deactivated → `400 ACCOUNT_INACTIVE` with the unlock message; own → `403`; unknown → `404` | PASS | One endpoint test each |
| 5 | Any rejection writes nothing and adds no audit entry | PASS | Every rejection test checks the snapshot, the version stamp and the empty audit table |
| 6 | The action is disabled with an explanation on the own row, a deactivated account and an account that is not locked; after success `Zaključan` disappears and the action becomes disabled | PASS (jsdom); real browser NOT VERIFIED | Page and dialog tests; the real tooltip on hover and keyboard focus needs the manual script below |

#### Manual test script (real browser)

It checks what jsdom only simulates: the real tooltips on hover and keyboard focus, the dialog, a real lockout made by real failed sign-ins, and a real session that survives the unlock. It works on a backup of the local database and restores it at the end, so no SQL cleanup is needed.

**Session lifetime.** The backend runs with the normal `https` profile: a session ends after 30 minutes without activity. The whole script takes about 15 minutes, so no session warning should appear. If `Sesija uskoro ističe zbog neaktivnosti` appears anyway, click `Nastavi sesiju`.

**Part 0 — back up the database and start the application**

1. In the terminals where the backend (`dotnet run`) and the frontend (`npm run dev`) run, press `Ctrl+C`.
   Expected: both commands end, so nothing holds the database open.
2. In PowerShell, run:
   ```powershell
   $db = "C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api"
   $backup = "$env:USERPROFILE\tm-slice10-backup"
   New-Item -ItemType Directory -Force $backup | Out-Null
   Get-ChildItem "$db\transport-manager.db*" | Copy-Item -Destination $backup
   Get-ChildItem $backup | Select-Object Name, Length
   ```
   Expected: the list shows `transport-manager.db` (and `-wal` and `-shm` files if they existed) with non-zero sizes.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https`.
   Expected: the output contains `Now listening on: https://localhost:7155`.
4. In a second terminal, from `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`.
   Expected: the output shows `https://localhost:5173/`.

**Part 1 — create a test account and check the blocked states**

5. Open `https://localhost:5173` in a normal browser window (window A).
   Expected: the **Prijava** page.
6. Sign in with your administrator account (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected: the home page `Dobro došli, …` with the `Korisnici` link.
7. Click `Korisnici`.
   Expected: the **Korisnici** page with the line `Aktivnih naloga: N0`. Write down N0.
8. If N0 is 6 or more: click `Deaktiviraj` on another account's row (not your own), then `Deaktiviraj` in the **Deaktivacija korisnika** dialog. Repeat until the line shows `Aktivnih naloga: 5`. The backup restores these accounts at the end.
   Expected: the line shows a number below 6.
9. Click `Novi korisnik`, enter `Korisničko ime` `test-otkljucaj`, `Ime` `Test`, `Prezime` `Otkljucaj`, choose `Uloga` `Operater`, and click `Sačuvaj`.
   Expected: the **Privremena lozinka** dialog with `Korisničko ime` `test-otkljucaj` and a 12-character password.
10. Write down the password (P1), then click the dialog's closing button.
    Expected: the dialog closes; the `test-otkljucaj` row shows `Čeka promenu lozinke` and no `Zaključan`.
11. Hover the mouse over `Otključaj` in the `test-otkljucaj` row, without clicking.
    Expected: the button looks dimmed with the not-allowed cursor, and the tooltip `Nalog nije zaključan.` appears.
12. Click that `Otključaj` button.
    Expected: nothing opens.
13. Hover over `Otključaj` in your own row.
    Expected: the tooltip `Vaš nalog može da otključa drugi administrator.`

**Part 2 — give the test account a known password and keep a session (window B)**

14. Open a private (incognito) window (window B) and open `https://localhost:5173`.
    Expected: the **Prijava** page.
15. Sign in as `test-otkljucaj` with P1.
    Expected: the page **Promena lozinke je obavezna**.
16. Enter `Otkljucaj-2026!` in `Nova lozinka` and in `Potvrda nove lozinke`, then click `Promeni lozinku`.
    Expected: the **Prijava** page with a notice to sign in with the new password.
17. Sign in as `test-otkljucaj` with `Otkljucaj-2026!`.
    Expected: the home page `Dobro došli, Test.` Leave window B open; this is the session that must survive.

**Part 3 — lock the account with real failed sign-ins (window A)**

18. In window A, click `Odjavi se`.
    Expected: the **Prijava** page.
19. Sign in as `test-otkljucaj` with the wrong password `Pogresna-1!`. Do this 5 times.
    Expected: each attempt shows `Prijava nije uspela. Proverite korisničko ime i lozinku.`
20. Sign in as `test-otkljucaj` with the correct password `Otkljucaj-2026!`.
    Expected: the same message `Prijava nije uspela. Proverite korisničko ime i lozinku.`, because the account is now locked for 15 minutes.

**Part 4 — unlock and check the effects**

21. In window A, sign in with your administrator account and click `Korisnici`.
    Expected: the `test-otkljucaj` row shows `Zaključan`; its `Otključaj` button is not dimmed, and hovering over it shows no tooltip.
22. Click `Otključaj` in the `test-otkljucaj` row.
    Expected: the **Otključavanje korisnika** dialog: `Da li želite da otključate nalog test-otkljucaj (Test Otkljucaj)?` and `Korisnik će moći odmah da se prijavi postojećom lozinkom. Lozinka i sesije se ne menjaju.`
23. Click `Otključaj` in the dialog.
    Expected: the dialog closes. The row no longer shows `Zaključan`, and its `Otključaj` button is dimmed with the tooltip `Nalog nije zaključan.` on hover.
24. In window B, reload the page (F5).
    Expected: still the home page `Dobro došli, Test.`, not the **Prijava** page. The existing session survived the unlock.
25. Back in window A, press `Tab` until the focus reaches `Otključaj` in the `test-otkljucaj` row.
    Expected: the button gets the focus outline and the tooltip `Nalog nije zaključan.` appears without the mouse.
26. Press `Escape`.
    Expected: the tooltip hides and the focus stays on the button.
27. Press `Enter`, then `Space`.
    Expected: nothing opens.

**Part 5 — sign in with the existing password after the unlock (window B)**

28. In window B, click `Odjavi se`, then sign in as `test-otkljucaj` with `Otkljucaj-2026!`.
    Expected: the home page `Dobro došli, Test.` The existing password works right away. Close window B.

**Part 6 — deactivated account**

29. In window A, on the **Korisnici** page, click `Deaktiviraj` in the `test-otkljucaj` row, then `Deaktiviraj` in the **Deaktivacija korisnika** dialog.
    Expected: the row shows `Neaktivan`.
30. Hover over `Otključaj` in the `test-otkljucaj` row.
    Expected: the button is dimmed, with the tooltip `Nalog je neaktivan i ne može se otključati.`

**Part 7 — restore the database**

31. Press `Ctrl+C` in the backend and frontend terminals.
    Expected: both commands end; the database file is no longer in use.
32. In PowerShell, run:
    ```powershell
    $db = "C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api"
    $backup = "$env:USERPROFILE\tm-slice10-backup"
    Remove-Item "$db\transport-manager.db*" -Confirm:$false
    Get-ChildItem $backup | Copy-Item -Destination $db
    Get-ChildItem "$db\transport-manager.db*" | Select-Object Name, Length
    ```
    Expected: the list shows the same files and sizes as in step 2. The `-wal` and `-shm` files are removed first, so that no file from the test run stays beside the restored database. If the backend is still running, `Remove-Item` fails because the file is in use; stop it and run the block again.
33. Start the backend again (step 3), start the frontend (step 4), sign in as the administrator, and click `Korisnici`.
    Expected: no `test-otkljucaj` row, and the line shows `Aktivnih naloga: N0` again.

Report back: the number of each step whose result differed from the expected one, with what you saw.

### Scope check

The change stayed inside the slice: the endpoint, the service workflow, the audit entry, the row action and the confirmation dialog.

Left out, as planned:
- changes to the lockout policy;
- the login-page text (Slice 11);
- a test that makes the audit write fail for unlock. This slice's criteria do not ask for it; Slice 09a covered that pattern for reset and reactivation.

The only addition is the one the user requested at approval: tests for both audit shapes and the mutation check that always writing `AccessFailedCount` fails a test.

### Remaining issues

- Criterion 6 in a real browser is NOT VERIFIED until the user runs the manual script.
- Environmental: Vitest fails under Git Bash on this machine, so all frontend tests ran from PowerShell.
- `master` does not yet contain the Slice 09a commit (`2f9ab3b`, test-only). This branch is based on `master` without it; the two do not touch the same files.

### Git state

- Working branch: `claude/user-management-unlock-user`.
- Base branch: `master`, base commit `a7210d9` (`feat(user-management): reset a user's password with a new temporary password`).
- HEAD: `a7210d9`. All changes are uncommitted in the working tree.
- The working tree contains only the changes reported above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser part of criterion 6 waits for the user's manual test run (the script above).
