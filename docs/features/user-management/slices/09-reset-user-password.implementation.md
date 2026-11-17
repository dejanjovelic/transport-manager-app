# Slice 09 — Reset a user's password: implementation record

## Pass 1 - 2026-11-17 - initial

### Implemented

Slice 09, "Reset a user's password" (`docs/features/user-management/slices/09-reset-user-password.md`).

- `POST /api/users/{id}/password-reset`:
  - requires `X-CSRF-TOKEN` and has no body;
  - returns `200 { user, temporaryPassword }` (the existing `CreateUserResponseDto`, whose string form hides the password);
  - `Cache-Control: no-store` comes from the existing middleware.
- The checks run in one transaction inside the SQLite busy retry policy (`UserPasswordResetTransaction`), on freshly read data, in the order from DESIGN:
  1. Acting administrator re-check: `401`, or an empty `403`.
  2. `404 USER_NOT_FOUND`.
  3. `403 OWN_ACCOUNT_ACTION_FORBIDDEN`.
  4. `400 ACCOUNT_INACTIVE` — `Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.`
- No version is used. A repeated reset runs again.
- Success writes the following in the same transaction:
  - the password is replaced with a Slice 04 generated temporary password (`RemovePasswordAsync` + `AddPasswordAsync`);
  - `MustChangePassword = true`, `LockoutEnd = null`, `AccessFailedCount = 0`;
  - a rotated security stamp, which ends every session of the user on its next request.
- It adds one `UserPasswordReset` audit entry with facts only (see Decisions) and logs `Password of user {UserId} reset by administrator {ActorUserId}`. The password is generated once per request, so a busy retry stores the same password that the response returns.
- Exhausted busy retries return `503 DATABASE_BUSY`.
- The password replacement steps shared with reactivation were extracted into the private helper `IssueTemporaryPasswordAsync`. Reactivation behaves as before: all `UserReactivationTests` pass.
- Frontend:
  - Each row of the user list has a `Resetuj lozinku` action (a `RuleBlockedButton`), between `Promeni ulogu` and the status action.
  - The action is blocked, not hidden, with a tooltip:
    - on the administrator's own row: `Lozinku vašeg naloga može da resetuje drugi administrator. Svoju lozinku menjate preko veze Promeni lozinku.`;
    - on a deactivated account: `Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.` (the API's text).
  - **Resetovanje lozinke** confirmation dialog:
    - it names the account and shows the hint `Korisnik dobija novu privremenu lozinku, koju mora da promeni pri sledećoj prijavi. Prethodna lozinka više ne važi, a korisnik će odmah biti odjavljen sa svih uređaja.` (the user's wording, given at approval);
    - its buttons are `Otkaži` (initial focus) and `Resetuj lozinku` (`Resetovanje…` while waiting);
    - it cannot be closed while the request is in flight.
  - On success:
    - only `user` is cached (the detail query);
    - the row is replaced in place (`replaceUserRows`);
    - the Slice 04 `Privremena lozinka` dialog opens with the username and password.
  - Failures use `useUserWriteOutcome` with `issuesTemporaryPassword: true`, which adds the temporary-password note on an unknown outcome. A following `ACCOUNT_INACTIVE` adds no remembered-outcome hint, because DESIGN limits that hint to four other codes.

### Decisions

1. **Audit entry of a password reset.**
   - Options:
     - facts only: operation `UserPasswordReset`, `Changes` `{ PasswordReplaced: true, SecurityStampRotated: true }`, plus `LockoutCleared: true` only when a lockout was still running (recommended, matches DESIGN's "only facts" wording);
     - the reactivation field set with old and new values (would have required amending DESIGN).
   - The user chose facts only.
   - Recorded in `docs/DESIGN.md` (audit bullets) with "(Confirmed by the user on 2026-11-17, user-management Slice 09.)".
2. **Dialog hint wording** (a change the user made when approving the preview). The proposed "…a sve sesije korisnika biće odmah završene." became "…a korisnik će odmah biti odjavljen sa svih uređaja." Not a design decision; not recorded in DESIGN.

Derived, not decided:
- **Contract:**
  - route, method, and no body (DESIGN "User-management API");
  - `{ user, temporaryPassword }` with `UserDto` (same);
  - error codes and Serbian messages (DESIGN "User-management rejections");
  - check order (DESIGN, and the slice);
  - `503 DATABASE_BUSY` (AGENTS.md §13);
  - actor re-check `401` and empty `403`, and the anti-forgery `400` (existing writes).
  - `403` is declared without a body type, like deactivation, because it can be either empty or `OWN_ACCOUNT_ACTION_FORBIDDEN`.
- **Response DTO:** reuses `CreateUserResponseDto`, as reactivation does.
- **Row tooltip texts:** the deactivated-row text is the API's message; the own-row text follows the slice's required content. The user approved both with the preview.
- **Generic failure text** `Lozinka nije resetovana. Pokušajte ponovo.` (for an empty `403`, `500`, or an unexpected `400`): follows the pattern of the other confirmation dialogs (`Nalog nije deaktiviran. …`, `Nalog nije ponovo aktiviran. …`). It was not listed in the preview.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Controllers/UsersController.cs`: the `POST {id}/password-reset` action with its response types.
- `TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs`: `ResetUserPasswordAsync`.
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs`:
  - `ResetUserPasswordAsync` and `ResetPasswordOnceAsync`;
  - the extracted helper `IssueTemporaryPasswordAsync`, now used by reactivation too (no behavior change).
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: `AuditOperations.UserPasswordReset`.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (**generated** by `npm run generate:api`): the new endpoint.
- `TransportManager-fe/src/api/users.ts`: `resetUserPassword(id)`.
- `TransportManager-fe/src/components/ResetUserPasswordDialog.tsx` (new): the confirmation dialog.
- `TransportManager-fe/src/pages/UsersPage.tsx`: the row action, its two blocked reasons, and the dialog state.

Tests:
- `Tests/TransportManager.Api.Tests/Controllers/UserPasswordResetTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs`: the lockout-boundary theory for a reset.
- `TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx` (new).
- `TransportManager-fe/src/pages/UsersPage.test.tsx`:
  - a new block for the reset action;
  - the existing column test now expects `Resetuj lozinku` in every row's actions and the own-row reset tooltip text.

Design record: `docs/DESIGN.md`, Decision 1.

Implementation record: `docs/features/user-management/slices/09-reset-user-password.implementation.md` (this file).

### Tests added or changed

**`UserPasswordResetTests` (16 test methods, 18 cases):**
- **Success** (running lockout, 5 failures):
  - `200` with exactly `user` and `temporaryPassword`;
  - the password has 12 characters from the look-alike-free set and every required class;
  - the user fields (`isActive`, `mustChangePassword`, `isLockedOut: false`, the stored `concurrencyStamp`, no `securityStamp`);
  - stored `MustChangePassword`, `LockoutEnd = null`, `AccessFailedCount = 0`, a new stamp, and a new hash that matches the returned password;
  - profile, role, `IsActive`, and `LockoutEnabled` unchanged;
  - the exact audit entry: actor, operation `UserPasswordReset`, entity, and `Changes` keys `PasswordReplaced`, `SecurityStampRotated`, `LockoutCleared`, all `true`;
  - no password, hash, or stamp in `Changes`;
  - the info log and `no-store`.
- **Old and new password:** the old password fails with the same body as a wrong password and creates no session. The temporary password gives a session with `RequiresPasswordChange` and `403` on `/api/application/access`.
- **Session revocation:** two signed-in sessions of the user each get `401` on their next request. The acting administrator's session still works.
- **Lockout recording:**
  - with no lockout (3 failures, `MustChangePassword` already true), `Changes` has exactly the two facts and the count is cleared;
  - with an expired lockout, it is removed and not recorded.
- **Logs:** the temporary password is in no log record at any level (Trace/Debug captured), including after the user signs in with it.
- **Repeated reset:** two consecutive resets return different passwords and rotate the stamp each time. Only the second password works. There are two `UserPasswordReset` entries.
- **Rejections:**
  - `ACCOUNT_INACTIVE` for a deactivated (and locked) account; the old password stays valid;
  - `OWN_ACCOUNT_ACTION_FORBIDDEN` for the own account; both of the administrator's sessions survive;
  - `USER_NOT_FOUND`.
- **Request and access checks:**
  - missing or invalid anti-forgery token: `400`, and the user's session survives;
  - the policy gives anonymous `401`, and a restricted administrator or an operator an empty `403`;
  - a deactivated, re-stamped, or demoted acting administrator gets `401`, `401`, or an empty `403`. For the deactivated administrator, the target's session also survives.
- **Busy database:** exhausted busy retries return `503 DATABASE_BUSY`, write the retry-budget log, write nothing, keep the old password valid, and the user's session survives.
- **Nothing written:** every rejection compares the full account snapshot (all stored fields, the roles, the password hash, and the security stamp) and the `ConcurrencyStamp`, and checks that there is no audit entry.

**`UserManagementServiceTests.Password_reset_records_a_cleared_lockout_only_while_it_is_still_running`** (3 cases):
- Uses the injected `MutableTimeProvider`: a 15-minute lockout, with the clock moved to 1 s before, exactly at, and 1 s after its end.
- `LockoutCleared` is present / absent / absent, `OccurredAtUtc` follows the clock, and the response has `isLockedOut: false`.

**`ResetUserPasswordDialog.test.tsx` (11 tests, 17 cases):**
- **Content:** names the account, shows the exact hint, has no inputs, and focuses `Otkaži`. `Otkaži` sends nothing.
- **Success:**
  - no body, plus the anti-forgery header;
  - the one-time dialog shows the username and password;
  - the detail cache holds only the user, and the password is nowhere in the query cache;
  - after the dialog closes: the row shows `Čeka promenu lozinke` and no `Zaključan`, the count is unchanged, and there is no list read.
- **Repeat:** a second reset from the list shows the second password.
- **Rejections and failures:**
  - `ACCOUNT_INACTIVE`, `OWN_ACCOUNT_ACTION_FORBIDDEN`, and `USER_NOT_FOUND` are shown as form errors, without the one-time dialog;
  - the generic failure for an empty `403` or `500`;
  - `DATABASE_BUSY` is resent only by hand.
- **Unknown outcome:**
  - five cases (no response, timeout, 502, 504, 503 without code), each with the unknown-outcome text and the temporary-password note. The lists are marked stale and nothing is resent;
  - a manual retry after an unknown outcome succeeds and opens the one-time dialog;
  - `ACCOUNT_INACTIVE` after an unknown outcome gets no remembered-outcome hint.
- **In flight:** the dialog cannot be closed while the request is in flight.

**`UsersPage.test.tsx`:**
- New block "password reset action on the user list":
  - enabled with no description for other active accounts (another administrator, a locked operator, a `Neispravna uloga` account);
  - blocked by rule on the own row (recognized by username, not by name) and on a deactivated account, each with its tooltip: focusable, `aria-disabled`, click/Enter/Space open nothing, and no request is sent;
  - opens the confirmation for the row.
- Changed: the column test expects the new action in every row and the own-row reset tooltip text.

### Verification performed

All checks ran in the working tree on the final code. After the last check, only this record changed.

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `dotnet test` (filter `UserPasswordResetTests`, `UserReactivationTests`, `UserManagementServiceTests`) | PASS, 51/51 (before the mutation runs) |
| `dotnet test TransportManager.sln` (full backend suite) | PASS, 632/632 |
| `npm run generate:api` | PASS; the regenerated file is the one in the working tree (`check:api` inside `npm run build` passes) |
| `npm run build` (check:api + tsc -b + vite build) | PASS |
| `npm run lint` | PASS |
| `npm test` | PASS, 18 files, 380 tests |
| Repeated runs | NOT APPLICABLE: no test infrastructure, concurrency, or timing code changed |
| Manual browser check | NOT VERIFIED, waiting for the user (script below) |

Mutation runs. For each run, the file was mutated, only the targeted tests were run, and the file was restored. Each restore was verified by a SHA-256 hash. Every run executed tests.

| # | Mutation | Result |
|---|---|---|
| B1 | `ACCOUNT_INACTIVE` check removed | Caught by the deactivated-account test. The first attempt's pattern matched three places, so nothing was changed or run; it was retargeted by the reset's message and counted only then |
| B2 | Own-account check removed | Caught by the own-account test |
| B3 | `LockoutCleared` always written | Caught by 5 tests (no lockout, expired lockout, repeated reset, 2 boundary cases) |
| B4 | Running lockout uses `>=` (counts a lockout ending exactly now) | Caught by the boundary case at exactly the end |
| B5 | `LockoutEnd` not cleared | Caught by 3 tests |
| B6 | Security stamp restored before the save (no session revocation) | Caught by 3 tests, including the session-revocation test. A first, malformed version of this mutation did not actually keep the stamp; its passing run is not counted |
| F1 | `issuesTemporaryPassword: false` | Caught by the 5 unknown-outcome cases |
| F2 | No reason on the own row (reset allowed) | Caught by 2 tests |

Artifacts:
- The backend tests create temporary SQLite databases, which `AuthenticationWebApplicationFactory` and `TestEnvironment` delete on dispose. The mutation runs logged only to in-memory test loggers.
- `dotnet build` writes `openapi/TransportManager.Api.json` (ignored).
- `npm run build` overwrites `TransportManager-be/TransportManager.Api/wwwroot/` (ignored).
- The mutation scripts and logs are in the session temp folder, outside the repository.

Environment notes:
- As in Slices 07 and 08, every vitest command was run from PowerShell, because vitest under Git Bash fails for every file ("failed to find the current suite").
- A Python edit wrote `UserManagementService.cs` with CRLF line endings. It was converted back to LF before any check ran (`.gitattributes` uses `eol=lf`), and the diff contains only the intended lines.

### Acceptance criteria status

| # | Criterion | Status | Evidence |
|---|---|---|---|
| 1 | `200 { user, temporaryPassword }`, all fields in one transaction | PASS | `Resetting_an_active_account_returns_200_…`; the busy test shows nothing is committed on failure (B5, B6) |
| 2 | Old password fails; temporary password gives a restricted session | PASS | `The_old_password_no_longer_signs_in_…` |
| 3 | Every existing session gets `401` on its next request | PASS | `Every_existing_session_of_the_user_gets_401_on_its_next_request` (B6) |
| 4 | Running lockout cleared and recorded | PASS | Success test, no-lockout and expired-lockout tests, service boundary theory (B3, B4, B5) |
| 5 | One audit entry in the same transaction, without password, hash, stamp, or token | PASS | Exact `Changes` assertions and secret checks; rejections and the busy failure leave no entry |
| 6 | Slice 04 password rules; never logged, audited, or cached | PASS | Format assertions; `Temporary_password_appears_in_no_log_entry_at_any_level`; the audit secret check; the frontend cache check |
| 7 | `ACCOUNT_INACTIVE` (reactivation message), own account `403 OWN_ACCOUNT_ACTION_FORBIDDEN`, unknown id `404 USER_NOT_FOUND` | PASS | Rejection tests (B1, B2) |
| 8 | Any rejection writes nothing, adds no audit entry, ends no session | PASS | `AssertNothingWrittenAsync` in every rejection test; session survival in the own-account, anti-forgery, deactivated-actor, and busy tests |
| 9 | Two consecutive resets each produce a new password and their own audit entry | PASS | `Two_consecutive_resets_…`; frontend repeat test |
| 10 | Action blocked with an explanation on the own row and on a deactivated account; one-time dialog opens on success | PASS in tests, real browser NOT VERIFIED | `UsersPage.test.tsx`, `ResetUserPasswordDialog.test.tsx` (F1, F2); manual script below |

#### Manual test script (real browser)

It checks what jsdom only simulates: the real tooltips on hover and focus, the dialogs, the end of a real session in a second window, a real lockout, and real sign-ins. It works on a backup of the local database and restores it at the end, so no SQL cleanup is needed.

**Session lifetime.** The backend runs with the `https-short-session` profile:
- An idle session ends after 3 minutes. After 2 minutes without activity, the warning `Sesija uskoro ističe zbog neaktivnosti` appears; click `Nastavi sesiju` whenever it appears (this is not a test failure).
- Every session ends 8 minutes after sign-in, without extension. At 7 minutes the warning `Sesija uskoro ističe` (without `Nastavi sesiju`) appears.
- Each part below therefore starts with a fresh sign-in and takes less than 6 minutes. If `Sesija uskoro ističe` appears while no dialog is open, do nothing more in that part: click `Odjavi se`, sign in again, click `Korisnici`, and continue with the next step. Do not sign out while the `Privremena lozinka` dialog is open; the password would be lost.

**Part 0 — back up the database and start the application**

1. In the terminals where the backend (`dotnet run`) and the frontend (`npm run dev`) run, press `Ctrl+C`.
   Expected: both commands end, so nothing holds the database open.
2. In PowerShell, run:
   ```powershell
   $db = "C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api"
   $backup = "$env:USERPROFILE\tm-slice09-backup"
   New-Item -ItemType Directory -Force $backup | Out-Null
   Get-ChildItem "$db\transport-manager.db*" | Copy-Item -Destination $backup
   Get-ChildItem $backup | Select-Object Name, Length
   ```
   Expected: the list shows `transport-manager.db` (and `-wal` and `-shm` files if they existed) with non-zero sizes.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session`.
   Expected: the output contains `Now listening on: https://localhost:7155`.
4. In a second terminal, from `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`.
   Expected: the output shows `https://localhost:5173/`.

**Part 1 — create two test accounts and deactivate one**

5. Open `https://localhost:5173` in a normal browser window.
   Expected: the **Prijava** page.
6. Sign in with your administrator account (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected: the home page `Dobro došli, …` with the `Korisnici` link.
7. Click `Korisnici`.
   Expected: the **Korisnici** page with the line `Aktivnih naloga: N0`. Write down N0.
8. If N0 is 5 or more: click `Deaktiviraj` on another account's row (not your own), then `Deaktiviraj` in the **Deaktivacija korisnika** dialog. Repeat until the line shows `Aktivnih naloga: 4`. The backup restores these accounts at the end.
   Expected: the line shows a number N of 4 or less. Write down N.
9. Check the active-account count before creating an account.
   Expected: `Aktivnih naloga: N`, below 6.
10. Click `Novi korisnik`, enter `Korisničko ime` `test-reset`, `Ime` `Test`, `Prezime` `Reset`, choose `Uloga` `Operater`, and click `Sačuvaj`.
    Expected: the **Privremena lozinka** dialog with `Korisničko ime` `test-reset` and a 12-character password.
11. Write down this password as P1, then click `Lozinka je kopirana, zatvori`.
    Expected: the dialog closes; the line shows `Aktivnih naloga: N+1`.
12. Check the active-account count before creating the second account.
    Expected: `Aktivnih naloga: N+1`, below 6.
13. Click `Novi korisnik`, enter `test-neaktivan`, `Test`, `Neaktivan`, choose `Posmatrač`, and click `Sačuvaj`.
    Expected: the **Privremena lozinka** dialog for `test-neaktivan`.
14. Click `Lozinka je kopirana, zatvori`.
    Expected: the line shows `Aktivnih naloga: N+2`.
15. On the `test-neaktivan` row, click `Deaktiviraj`, then `Deaktiviraj` in the **Deaktivacija korisnika** dialog.
    Expected: the row shows `Neaktivan`; the line shows `Aktivnih naloga: N+1`.

**Part 2 — blocked actions (same window, same session)**

16. Hover the mouse over `Resetuj lozinku` on your own row (your username).
    Expected: a not-allowed cursor, the button is dimmed, and a tooltip shows `Lozinku vašeg naloga može da resetuje drugi administrator. Svoju lozinku menjate preko veze Promeni lozinku.`
17. Click that button.
    Expected: no dialog opens; the tooltip may stay visible.
18. Move the mouse away, then press `Tab` until `Resetuj lozinku` on your own row has the keyboard focus.
    Expected: the same tooltip appears while the button has focus.
19. Press `Escape`.
    Expected: the tooltip hides; the focus stays on the button.
20. Press `Enter`.
    Expected: no dialog opens.
21. Hover the mouse over `Resetuj lozinku` on the `test-neaktivan` row.
    Expected: dimmed, not-allowed cursor, tooltip `Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.`
22. Click that button.
    Expected: no dialog opens.
23. Hover the mouse over `Resetuj lozinku` on the `test-reset` row.
    Expected: a normal pointer cursor, no tooltip, the button is not dimmed.

**Part 3 — a reset ends the user's session (two windows)**

24. Open a private window (`Ctrl+Shift+N`) and go to `https://localhost:5173`.
    Expected: the **Prijava** page.
25. In the private window, sign in as `test-reset` with P1.
    Expected: the page **Promena lozinke je obavezna** (a restricted session). Do not change the password.
26. Switch back to the normal window (click inside it).
    Expected: the **Korisnici** page; if the session warning or the **Prijava** page appears instead, follow the session rule above and click `Korisnici` again.
27. On the `test-reset` row, click `Resetuj lozinku`.
    Expected: the **Resetovanje lozinke** dialog with `Da li želite da resetujete lozinku naloga test-reset (Test Reset)?`, the hint `Korisnik dobija novu privremenu lozinku, koju mora da promeni pri sledećoj prijavi. Prethodna lozinka više ne važi, a korisnik će odmah biti odjavljen sa svih uređaja.`, and focus on `Otkaži`.
28. Click `Otkaži`.
    Expected: the dialog closes; nothing else changes.
29. Click `Resetuj lozinku` on the `test-reset` row again, then `Resetuj lozinku` in the dialog.
    Expected: the dialog closes and the **Privremena lozinka** dialog opens with `Korisničko ime` `test-reset` and a password that differs from P1.
30. Press `Escape`, then click outside the dialog.
    Expected: the **Privremena lozinka** dialog stays open after both.
31. Write down the password as P2, then click `Lozinka je kopirana, zatvori`.
    Expected: the dialog closes; the `test-reset` row shows `Aktivan` and `Čeka promenu lozinke`; the line still shows `Aktivnih naloga: N+1`.
32. Switch to the private window and press `F5` (a reload).
    Expected: the **Prijava** page (the restricted session has ended). The window may already show **Prijava** when it regains focus, before the reload; that is the same result.
33. In the private window, sign in as `test-reset` with P1.
    Expected: `Prijava nije uspela. Proverite korisničko ime i lozinku.`

**Part 4 — a reset clears a running lockout** (start right after Part 3)

34. In the private window, click `Prijavi se` again with `test-reset` and P1. This is failure 2; step 33 was failure 1.
    Expected: the same message.
35. Click `Prijavi se` again.
    Expected: the same message (failure 3).
36. Click `Prijavi se` again.
    Expected: the same message (failure 4).
37. Click `Prijavi se` a fifth time.
    Expected: the same message; the account is now locked for 15 minutes.
38. In the private window, sign in as `test-reset` with P2.
    Expected: `Prijava nije uspela. Proverite korisničko ime i lozinku.` (the lockout refuses even the correct password).
39. Switch to the normal window. Click `Odjavi se`, sign in as the administrator, and click `Korisnici`.
    Expected: the **Korisnici** page; the `test-reset` row shows `Zaključan` and `Čeka promenu lozinke`.
40. On the `test-reset` row, click `Resetuj lozinku`, then `Resetuj lozinku` in the dialog.
    Expected: the **Privremena lozinka** dialog with a password that differs from P1 and P2.
41. Write down the password as P3, then click `Lozinka je kopirana, zatvori`.
    Expected: the `test-reset` row no longer shows `Zaključan`; it shows `Čeka promenu lozinke`.
42. In the private window, sign in as `test-reset` with P2.
    Expected: `Prijava nije uspela. Proverite korisničko ime i lozinku.` (the second reset replaced P2).
43. In the private window, sign in as `test-reset` with P3.
    Expected: the page **Promena lozinke je obavezna**.
44. Close the private window.
    Expected: only the normal window remains.

**Part 5 — stop the application and restore the database**

45. In both terminals, press `Ctrl+C`.
    Expected: both commands end. The restore fails if the backend still runs, because it holds the database open.
46. In PowerShell, run:
    ```powershell
    $db = "C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api"
    $backup = "$env:USERPROFILE\tm-slice09-backup"
    Remove-Item "$db\transport-manager.db*" -Confirm:$false
    Get-ChildItem $backup | Copy-Item -Destination $db
    Get-ChildItem "$db\transport-manager.db*" | Select-Object Name, Length
    ```
    Expected: the list shows the same files and sizes as in step 2. The `-wal` and `-shm` files must be removed first, so that no file from the test run is left beside the restored database.
47. Start the backend again (step 3) and sign in as the administrator.
    Expected: the **Korisnici** page shows neither `test-reset` nor `test-neaktivan`, and the active-account count is N0 again.

Report back: the number of each step whose result differed from the expected one, with what you saw.

### Scope check

The change stayed inside the slice: the endpoint, the service workflow, the audit entry, the row action, and the confirmation dialog. The extracted helper only removes duplication between the reset and the reactivation; reactivation behaves as before.

Left out, as planned:
- self-service or email reset;
- an administrator-chosen password;
- the login-page text (Slice 11);
- unlock (Slice 10).

No deviation from the slice.

### Remaining issues

- The real-browser part of the last criterion is NOT VERIFIED until the user runs the manual script.
- Environmental: vitest fails under Git Bash on this machine; all frontend tests ran from PowerShell.

### Git state

- Working branch: `claude/user-management-reset-user-password`.
- Base branch: `master`, base commit `17cd2ab` (`docs(skills): keep implement-slice backup rule database-neutral`).
- HEAD: `17cd2ab`; all changes are uncommitted in the working tree.
- The working tree contains only the changes reported above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser part of the last criterion waits for the user's manual test run (the script above).

## Manual verification - 2026-11-17

The user ran the real-browser manual test script from Pass 1 (steps 1 to 47) and reported that every step gave the expected result.

| Check | Result |
|---|---|
| Manual browser check (steps 1 to 47) | PASS, reported by the user |

Acceptance criteria status update:

| # | Criterion | Status |
|---|---|---|
| 10 | Action blocked with an explanation on the own row and on a deactivated account; one-time dialog opens on success | PASS (tests and real browser) |

All ten acceptance criteria are now PASS. No code changed after the Pass 1 checks; only this record changed, so no check needs to be rerun.

### Handoff

Ready for review-slice, with no NOT VERIFIED items.
