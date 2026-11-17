# Slice 08 — Reactivate a user with a new temporary password: implementation record

## Pass 1 - 2026-11-16 - initial

### Implemented

Slice 08, "Reactivate a user with a new temporary password" (`docs/features/user-management/slices/08-reactivate-user.md`).

- `POST /api/users/{id}/reactivate`: requires `X-CSRF-TOKEN`, has no body, and returns `200 { user, temporaryPassword }` (the existing `CreateUserResponseDto`, whose string form hides the password). `Cache-Control: no-store` comes from the existing middleware.
- The checks run in one transaction inside the SQLite busy retry policy (`UserReactivationTransaction`), on freshly read data, in the order from DESIGN:
  1. Acting administrator re-check: `401`, or an empty `403`.
  2. `404 USER_NOT_FOUND`.
  3. `400 ACCOUNT_ALREADY_ACTIVE` — `Nalog je već aktivan.`
  4. `400 ACTIVE_ACCOUNT_LIMIT_REACHED` — `Dostignut je najveći dozvoljeni broj aktivnih naloga.`, while six or more accounts are active (`ActiveAccountLimit.IsReached`, counted inside the transaction).
- No version is used. The own account needs no separate check: the acting administrator is active, so their own account gets `ACCOUNT_ALREADY_ACTIVE`.
- Success writes the following in the same transaction:
  - the password is replaced with a Slice 04 generated temporary password (`RemovePasswordAsync` + `AddPasswordAsync`, the same calls as the administrator recovery);
  - `MustChangePassword = true`, `LockoutEnd = null`, `AccessFailedCount = 0`, `IsActive = true`;
  - a rotated security stamp.
- It adds one `UserReactivated` audit entry with the recovery field set and logs `User {UserId} reactivated by administrator {ActorUserId}`. The password is generated once per request, so a busy retry stores the same password that the response returns.
- Exhausted busy retries return `503 DATABASE_BUSY`.
- Frontend:
  - The `Radnje` column has one status action: `Deaktiviraj` on an active account, and `Ponovo aktiviraj` on a deactivated account in its place (user decision, see Decisions).
  - `Ponovo aktiviraj` is a `RuleBlockedButton`, blocked only while `activeAccountCount` is 6 or more, with `Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).`
  - **Ponovna aktivacija korisnika** confirmation dialog. It names the account and explains that a new temporary password is issued and the old one stops working. Its buttons are `Otkaži` (initial focus) and `Aktiviraj`, and it cannot be closed while the request is in flight.
  - On success:
    - only `user` is cached (the detail query);
    - the row is replaced in place;
    - `activeAccountCount` on every cached list page rises by one (`applyReactivation`), so `Novi korisnik` and the other rows' `Ponovo aktiviraj` block at once at 6;
    - the Slice 04 `Privremena lozinka` dialog opens with the username and password.
  - Failures use `useUserWriteOutcome` with `issuesTemporaryPassword: true`. That gives the temporary-password note on an unknown outcome, and the remembered-outcome hint with its password note on a following `ACCOUNT_ALREADY_ACTIVE`.

### Decisions

1. **Audit entry of a reactivation.**
   - Options:
     - only the changed fields, plus `LockoutCleared: true` only when a lockout was running (recommended);
     - the administrator recovery's field set, always all fields: `IsActive`, `LockedOut`, `LockoutEnd`, `AccessFailedCount`, `MustChangePassword`, `PasswordReplaced`, `SecurityStampRotated`.
   - The user chose the recovery field set, with the operation name `UserReactivated`.
   - `LockedOut.Old` is true only for a lockout still running at that moment, so the entry never claims a cleared lockout when none was running.
   - Recorded in `docs/DESIGN.md` (audit bullets) with "(Confirmed by the user on 2026-11-16, user-management Slice 08.)". This specific rule deliberately records unchanged values too (for example `LockedOut` false → false), unlike the general "changed fields" bullet.
2. **Place of the reactivate action** (a change the user made when approving the preview).
   - The preview proposed `Ponovo aktiviraj` on every row, blocked on active accounts with `Nalog je već aktivan.`
   - The user decided:
     - `Ponovo aktiviraj` is shown only on deactivated accounts, in the place where an active row has `Deaktiviraj`;
     - a dimmed button with a tooltip remains only at the limit of 6 active accounts.
   - Consequence: a deactivated row no longer shows a blocked `Deaktiviraj` (`Nalog je već neaktivan.`, Slice 07); it shows `Ponovo aktiviraj` instead.
   - Recorded in `docs/DESIGN.md` under the read-only deactivated account rule, and in the "Buttons blocked by a rule" example list.
3. **Manual test script format** (the user's instructions when approving):
   - back up the database first and restore it at the end, without SQL cleanup;
   - check the active-account count before every step that creates or reactivates an account;
   - account for the 8-minute session;
   - one action per step, with its expected result on its own line.

Derived, not decided:
- **Contract:**
  - route, method, and no body (DESIGN "User-management API");
  - `{ user, temporaryPassword }` with `UserDto` (same);
  - error codes and Serbian messages (DESIGN "User-management rejections");
  - check order (DESIGN, and the slice);
  - `503 DATABASE_BUSY` (AGENTS.md §13);
  - actor re-check `401` and empty `403`, and the anti-forgery `400` (existing writes).
- **Response DTO:** reuses `CreateUserResponseDto`, which has exactly the established shape and already redacts the password. The frontend names the type `UserWithTemporaryPassword` (an alias).
- **Limit tooltip text:** follows the confirmed `Novi korisnik` wording; the user approved it with the preview.
- **Raising the cached count locally:** the same reasoning as Slice 07. The row must stay in place until the next list read, and the limit must apply at once.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Controllers/UsersController.cs`: the `POST {id}/reactivate` action with its response types.
- `TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs`: `ReactivateUserAsync`.
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs`: `ReactivateUserAsync` and `ReactivateOnceAsync`. The limit rejection was extracted into `ActiveAccountLimitReached()` so that create and reactivate share it; create's behavior is unchanged (`UserCreateTests` pass).
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: `AuditOperations.UserReactivated`.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (**generated** by `npm run generate:api`): the new endpoint.
- `TransportManager-fe/src/api/users.ts`: `reactivateUser(id)` and the `UserWithTemporaryPassword` type alias.
- `TransportManager-fe/src/utils/userCache.ts`: `applyReactivation`; `applyDeactivation` now shares `applyActiveChange` (same behavior, `DeactivateUserDialog` tests pass).
- `TransportManager-fe/src/components/ReactivateUserDialog.tsx` (new): the confirmation dialog.
- `TransportManager-fe/src/pages/UsersPage.tsx`:
  - the status action switches between `Deaktiviraj` and `Ponovo aktiviraj`;
  - the limit reason;
  - the dialog state;
  - removal of the now unused `alreadyInactiveExplanation`.

Tests:
- `Tests/TransportManager.Api.Tests/Controllers/UserReactivationTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs`: the lockout-boundary theory.
- `TransportManager-fe/src/components/ReactivateUserDialog.test.tsx` (new).
- `TransportManager-fe/src/pages/UsersPage.test.tsx`: a new block, plus one Slice 07 test changed by Decision 2.
- `TransportManager-fe/src/components/DeactivateUserDialog.test.tsx`: one assertion changed by Decision 2.

Design record: `docs/DESIGN.md`, Decisions 1 and 2.

Implementation record: `docs/features/user-management/slices/08-reactivate-user.implementation.md` (this file).

### Tests added or changed

**`UserReactivationTests` (21 test methods, 26 cases):**
- **Success:**
  - `200` with exactly `user` and `temporaryPassword`;
  - the password has 12 characters from the look-alike-free set and every required class;
  - the user fields (`isActive`, `mustChangePassword`, `isLockedOut: false`, the stored `concurrencyStamp`, no `securityStamp`);
  - stored `IsActive`, `MustChangePassword`, `LockoutEnd = null`, `AccessFailedCount = 0`, a new stamp, and a new hash that matches the returned password;
  - profile, role, and `LockoutEnabled` unchanged;
  - the exact audit entry for a running lockout with 5 failures: actor, operation, keys in order, and values;
  - no password, hash, or stamp in `Changes`;
  - the info log and `no-store`.
- **Old and new password:** the old password fails with the same body as a wrong password and creates no session. The temporary password gives a session with `RequiresPasswordChange` and `403` on `/api/application/access`.
- **Lockout recording:** with no lockout, `LockedOut.Old = false`, `LockoutEnd.Old = null`, and `MustChangePassword.Old` is recorded as it was. With an expired lockout, it is removed but `LockedOut.Old = false`.
- **Logs:** the temporary password is in no log record at any level (Trace/Debug captured), including after the user signs in with it.
- **Reads:** `activeAccountCount` +1, the account is in `active` and not in `inactive`, and `GET {id}` shows `isActive: true`.
- **Rejections:**
  - `ACCOUNT_ALREADY_ACTIVE` for an active account and for the administrator's own account (whose session survives);
  - a second reactivation (one audit entry; the first password stays valid);
  - `USER_NOT_FOUND`.
- **Limit:** 4 and 5 active → `200`; 6 and 7 → `ACTIVE_ACCOUNT_LIMIT_REACHED`, nothing written, and the old password still valid. At the limit, an active account still gets `ACCOUNT_ALREADY_ACTIVE` and an unknown id `404`.
- **Concurrency (`TransactionBarrier`):**
  - two reactivations of different accounts at 5 active → one `200`, one `ACTIVE_ACCOUNT_LIMIT_REACHED`, 6 active, one audit entry;
  - two reactivations of one account → one `200`, one `ACCOUNT_ALREADY_ACTIVE`, and the stored password is the one returned.
- **Request and access checks:** missing or invalid anti-forgery `400`. The policy gives anonymous `401`, and a restricted administrator or an operator an empty `403`. A deactivated, re-stamped, or demoted acting administrator gets `401`, `401`, or an empty `403`.
- **Busy database:** exhausted busy retries → `503 DATABASE_BUSY`, the retry-budget log, nothing written, and the old password still valid.
- **Nothing written:** every rejection compares the full account snapshot (all stored fields, the roles, and both stamps) and the `ConcurrencyStamp`, and checks that there is no audit entry.

**`UserManagementServiceTests.Reactivation_records_a_cleared_lockout_only_while_it_is_still_running`** (3 cases):
- Uses the injected `MutableTimeProvider`: a 15-minute lockout, with the clock advanced to 1 s before, exactly at, and 1 s after its end.
- `LockedOut.Old` is true / false / false, `OccurredAtUtc` follows the clock, and the response has `isLockedOut: false`.
- This is service-level because the web host uses the system clock (only the cookie uses the factory's clock).

**`ReactivateUserDialog.test.tsx` (16 tests):**
- **Content:** names the account, the password note, no inputs, and focus on `Otkaži`. `Otkaži` sends nothing.
- **Success:**
  - no body, plus the anti-forgery header;
  - the one-time dialog shows the username and password;
  - the detail cache holds only the user, and the password is nowhere in the query cache;
  - after the dialog closes: the row shows `Aktivan`, `Čeka promenu lozinke`, and no `Zaključan`, and `Aktivnih naloga` rises 1 → 2 without a list read;
  - the row's action is `Deaktiviraj` again.
- **At five active accounts:** a success blocks another deactivated row's `Ponovo aktiviraj` (with the limit tooltip) and `Novi korisnik` at once.
- **Rejections and failures:**
  - three rejections shown as form errors, without the one-time dialog;
  - the generic failure for an empty `403` or `500`;
  - `DATABASE_BUSY` is resent only by hand.
- **Unknown outcome:** five cases (no response, timeout, 502, 504, 503 without code), each with the unknown-outcome text and the temporary-password note. The lists are marked stale, the count is unchanged, and nothing is resent.
- **Remembered outcome:** the hint and its password note on `ACCOUNT_ALREADY_ACTIVE` after an unknown outcome.
- **In flight:** the dialog cannot be closed while the request is in flight.

**`UsersPage.test.tsx`:**
- New block "reactivate action on the user list":
  - shown only on deactivated rows, with `Deaktiviraj` on active rows (including the own row) and no `Deaktiviraj` on the deactivated row;
  - enabled with no description at 0, 1, and 5 active accounts;
  - blocked by rule at 6 and 7 (focusable, `aria-disabled`, the tooltip text, click/Enter/Space open nothing, no request);
  - opens the confirmation for the row.
- Changed by Decision 2: the Slice 07 test "blocks every action of a deactivated account…" is now "is not shown on a deactivated account, whose edit and role actions are blocked with their reasons". It no longer expects a blocked `Deaktiviraj` with `Nalog je već neaktivan.`; it asserts that `Deaktiviraj` is absent and `Ponovo aktiviraj` is present. The edit and role assertions are unchanged.

**`DeactivateUserDialog.test.tsx`:** changed by Decision 2. After a successful deactivation, the test no longer expects `Deaktiviraj` blocked on the row. It expects `Deaktiviraj` gone and `Ponovo aktiviraj` enabled (count 1 < 6). The `Izmeni podatke` assertion is unchanged.

### Verification performed

All checks ran in the working tree on the final code. After the last check, only this record changed.

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `dotnet test` (filter `UserReactivationTests`, `UserManagementServiceTests`) | PASS, 30/30 |
| Full backend suite, 10 runs on one build (`--no-build`, the final build), per-run trx | PASS, 10/10 runs, 611/611 each, 0 failures. Durations: 1 m 22 s for run 1, then 2 m 18 s – 2 m 56 s for runs 2–10, all green |
| `npm run generate:api` | PASS; the regenerated file is the one in the working tree (`check:api` inside `npm run build` passes) |
| `npm run build` (check:api + tsc -b + vite build) | PASS |
| `npm run lint` | PASS |
| `npm test` | PASS, 17 files, 359 tests |
| Manual browser check | NOT VERIFIED, waiting for the user (script below) |

Mutation runs. Each file was backed up, mutated, tested with only the targeted tests, restored, and the restore verified by `cmp` (backend) or a SHA-256 hash (frontend). Every run executed tests.

| # | Mutation | Result |
|---|---|---|
| B1 | Limit check removed | Caught by the 6 and 7 cases and the parallel limit test |
| B2 | `ACCOUNT_ALREADY_ACTIVE` check removed | Caught by 5 tests |
| B3 | `LockedOut.Old` = "any lockout end set" instead of "still running" | Caught by the expired-lockout test and 2 boundary cases |
| B4 | Password not replaced (no remove/add) | Caught by 5 tests, including old-password sign-in |
| B5 | `LockedOut.Old` uses `>=` (counts a lockout ending exactly now) | Caught by the boundary case at exactly the end |
| F1 | The whole response (with the password) cached as the detail | Caught by the success test |
| F2 | Cached active count not raised | Caught by 2 tests |
| F3 | Limit tooltip removed | Caught by the 6 and 7 cases. The first attempt passed two paths as one argument and ran no tests; it was rerun against `UsersPage.test.tsx` and counted only then |
| F4 | `issuesTemporaryPassword: false` | Caught by 6 tests |

Artifacts:
- The backend tests create temporary SQLite databases that `AuthenticationWebApplicationFactory` and `TestEnvironment` delete on dispose. The mutation runs logged only to in-memory test loggers.
- `dotnet build` writes `openapi/TransportManager.Api.json` (ignored).
- `npm run build` overwrites `TransportManager-be/TransportManager.Api/wwwroot/` (ignored).
- The trx files and logs of the repeated runs are in the session temp folder, outside the repository.

Environment note: as in Slice 07, every vitest command was run from PowerShell, because vitest under Git Bash fails for every file.

### Acceptance criteria status

| # | Criterion | Status | Evidence |
|---|---|---|---|
| 1 | `200 { user, temporaryPassword }`, all fields in one transaction | PASS | `Reactivating_an_inactive_account_returns_200_…`; the busy test shows nothing is committed on failure |
| 2 | Slice 04 password rules; never logged, audited, or cached | PASS | Format assertions; `Temporary_password_appears_in_no_log_entry_at_any_level`; the audit secret check; the frontend cache check (F1) |
| 3 | Old password fails; temporary password gives a restricted session | PASS | `The_previous_password_no_longer_signs_in_…` (B4) |
| 4 | Running lockout cleared and recorded; none claimed otherwise | PASS | Success test (running), no-lockout and expired-lockout tests, service boundary theory (B3, B5) |
| 5 | One audit entry in the same transaction with old/new values and facts, no secrets | PASS | Exact `Changes` assertions; secret checks; one entry after a second attempt and after parallel attempts |
| 6 | `ACCOUNT_ALREADY_ACTIVE`; `USER_NOT_FOUND` | PASS | Rejection tests (B2) |
| 7 | Six active → `ACTIVE_ACCOUNT_LIMIT_REACHED`, nothing written | PASS | Limit theory 4/5/6/7, parallel test at 5 (B1) |
| 8 | Any rejection writes nothing and adds no audit entry | PASS | `AssertNothingWrittenAsync` (full snapshot + stamps + no audit) in every rejection test |
| 9 | One-time dialog opens with the new password; action blocked with explanation at six or more | PASS in tests, real browser NOT VERIFIED | `ReactivateUserDialog.test.tsx`, `UsersPage.test.tsx` (F2, F3); manual script below |

#### Manual test script (real browser)

It checks what jsdom only simulates: the real dialogs, focus, the tooltip on hover, the copy button, the reload warning, and real sign-ins. It works on a backup of the local database and restores it at the end, so no SQL cleanup is needed.

**Session lifetime.** The backend runs with the `https-short-session` profile:
- An idle session ends after 3 minutes. After 2 minutes without activity, the warning `Sesija uskoro ističe zbog neaktivnosti` appears; click `Nastavi sesiju` whenever it appears (this is not a test failure).
- Every session ends 8 minutes after sign-in, without extension. At 7 minutes the warning `Sesija uskoro ističe` (without `Nastavi sesiju`) appears.
- Each part below therefore starts with a fresh sign-in and takes less than 6 minutes. If `Sesija uskoro ističe` appears while no dialog is open, finish nothing more in that part: click `Odjavi se`, sign in again, click `Korisnici`, and continue with the next step. Do not sign out while the `Privremena lozinka` dialog is open; the password would be lost.

**Part 0 — back up the database and start the application**

1. In the terminals where the backend (`dotnet run`) and the frontend (`npm run dev`) run, press `Ctrl+C`.
   Expected: both commands end, so nothing holds the database open.
2. In PowerShell, run:
   ```powershell
   $db = "C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api"
   $backup = "$env:USERPROFILE\tm-slice08-backup"
   New-Item -ItemType Directory -Force $backup | Out-Null
   Get-ChildItem "$db\transport-manager.db*" | Copy-Item -Destination $backup
   Get-ChildItem $backup | Select-Object Name, Length
   ```
   Expected: the list shows `transport-manager.db` (and `-wal` and `-shm` files if they existed) with non-zero sizes.
3. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session`.
   Expected: the output contains `Now listening on: https://localhost:7155`.
4. In a second terminal, from `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run dev`.
   Expected: the output shows `https://localhost:5173/`.

**Part 1 — create two test accounts**

5. Open `https://localhost:5173` in a normal browser window (no reload or typed URL is needed after this).
   Expected: the **Prijava** page.
6. Sign in with your administrator account (`Korisničko ime`, `Lozinka`, `Prijavi se`).
   Expected: the home page `Dobro došli, …` with the `Korisnici` link.
7. Click `Korisnici`.
   Expected: the **Korisnici** page with the line `Aktivnih naloga: N0`. Write down N0.
8. If N0 is 5 or more: click `Deaktiviraj` on another account's row (not your own), then `Deaktiviraj` in the **Deaktivacija korisnika** dialog. Repeat until the line shows `Aktivnih naloga: 4`. The backup restores these accounts at the end.
   Expected: the line shows a number N of 4 or less. Write down N.
9. Check the active-account count before creating an account.
   Expected: `Aktivnih naloga: N`, below 6.
10. Click `Novi korisnik`.
    Expected: the **Novi korisnik** dialog.
11. Enter `Korisničko ime` `test-povratak`, `Ime` `Test`, `Prezime` `Povratak`, choose `Uloga` `Operater`, and click `Sačuvaj`.
    Expected: the **Privremena lozinka** dialog with `Korisničko ime` `test-povratak` and a 12-character password.
12. Write down this password as P1, then click `Lozinka je kopirana, zatvori`.
    Expected: the dialog closes; the line shows `Aktivnih naloga: N+1`.
13. Check the active-account count before creating the second account.
    Expected: `Aktivnih naloga: N+1`, below 6.
14. Click `Novi korisnik`, enter `test-drugi`, `Test`, `Drugi`, choose `Posmatrač`, and click `Sačuvaj`.
    Expected: the **Privremena lozinka** dialog for `test-drugi`.
15. Click `Lozinka je kopirana, zatvori`.
    Expected: the line shows `Aktivnih naloga: N+2`.

**Part 2 — lock `test-povratak` (a private window, no administrator session)**

16. Open a private window (`Ctrl+Shift+N`) and go to `https://localhost:5173`.
    Expected: the **Prijava** page. Note the time: Part 4 must start within 15 minutes of step 21.
17. Enter `test-povratak` and the wrong password `Pogresna1!`, and click `Prijavi se`.
    Expected: `Prijava nije uspela. Proverite korisničko ime i lozinku.`
18. Click `Prijavi se` again with the same values.
    Expected: the same message.
19. Click `Prijavi se` again.
    Expected: the same message.
20. Click `Prijavi se` again.
    Expected: the same message.
21. Click `Prijavi se` a fifth time.
    Expected: the same message; the account is now locked for 15 minutes.
22. Close the private window.
    Expected: only the normal window remains.

**Part 3 — deactivate both test accounts**

23. In the normal window, click `Odjavi se` (if the **Prijava** page is already shown, skip this step).
    Expected: the **Prijava** page.
23a. Sign in as the administrator.
    Expected: the home page `Dobro došli, …`.
23b. Click `Korisnici`.
    Expected: the **Korisnici** page; the `test-povratak` row shows `Zaključan` and `Čeka promenu lozinke`.
24. On the `test-povratak` row, click `Deaktiviraj`.
    Expected: the **Deaktivacija korisnika** dialog naming `test-povratak`.
25. Click `Deaktiviraj` in the dialog.
    Expected: the dialog closes; the row shows `Neaktivan`; in its `Radnje` column `Ponovo aktiviraj` stands where `Deaktiviraj` was, and there is no `Deaktiviraj`; the line shows `Aktivnih naloga: N+1`.
26. On the `test-drugi` row, click `Deaktiviraj`, then `Deaktiviraj` in the dialog.
    Expected: the row shows `Neaktivan` and `Ponovo aktiviraj`; the line shows `Aktivnih naloga: N`.
27. Set `Status` to `Neaktivni`.
    Expected: both test rows are listed, each with `Ponovo aktiviraj` and no `Deaktiviraj`; no active account is listed.

**Part 4 — reactivate `test-povratak`** (within 15 minutes of step 21)

28. Click `Odjavi se`.
    Expected: the **Prijava** page.
28a. Sign in as the administrator.
    Expected: the home page `Dobro došli, …`.
28b. Click `Korisnici`.
    Expected: the **Korisnici** page.
28c. Set `Status` to `Neaktivni`.
    Expected: both test rows; the `test-povratak` row still shows `Zaključan`.
29. Check the active-account count before reactivating.
    Expected: `Aktivnih naloga: N`, below 6.
30. Hover the mouse over `Ponovo aktiviraj` on the `test-povratak` row.
    Expected: a normal pointer cursor, no tooltip, the button is not dimmed.
31. Click `Ponovo aktiviraj`.
    Expected: the **Ponovna aktivacija korisnika** dialog with `Da li želite da ponovo aktivirate nalog test-povratak (Test Povratak)?`, the note about the new temporary password, and focus on `Otkaži`.
32. Click `Otkaži`.
    Expected: the dialog closes; the row still shows `Neaktivan`.
33. Click `Ponovo aktiviraj` on the same row again.
    Expected: the same dialog opens.
34. Click `Aktiviraj`.
    Expected: the dialog closes and the **Privremena lozinka** dialog opens with `Korisničko ime` `test-povratak` and a new password that differs from P1.
35. Press `Escape`.
    Expected: the **Privremena lozinka** dialog stays open.
36. Click outside the dialog.
    Expected: the dialog stays open.
37. Press `F5` (a reload).
    Expected: the browser asks whether to leave the page.
38. Choose to stay on the page (`Cancel` / `Otkaži` in the browser prompt).
    Expected: no reload; the dialog is still open with the same password.
39. Click `Kopiraj`.
    Expected: the button reads `Kopirano`.
40. Write down the password as P2, then click `Lozinka je kopirana, zatvori`.
    Expected: the dialog closes. The `test-povratak` row (still listed under `Neaktivni` until the list is read again) shows `Aktivan` and `Čeka promenu lozinke`, no `Zaključan`, and `Deaktiviraj` instead of `Ponovo aktiviraj`. The line shows `Aktivnih naloga: N+1`.
41. Set `Status` to `Aktivni`.
    Expected: `test-povratak` is listed among the active accounts.

**Part 5 — old and new password (a private window)**

42. Open a private window (`Ctrl+Shift+N`) and go to `https://localhost:5173`.
    Expected: the **Prijava** page.
43. Sign in as `test-povratak` with P1.
    Expected: `Prijava nije uspela. Proverite korisničko ime i lozinku.`
44. Sign in as `test-povratak` with P2.
    Expected: the page **Promena lozinke je obavezna**; no business page is reachable.
45. Close the private window.
    Expected: only the normal window remains.

**Part 6 — the limit of six active accounts**

46. In the normal window, click `Odjavi se`.
    Expected: the **Prijava** page.
46a. Sign in as the administrator.
    Expected: the home page `Dobro došli, …`.
46b. Click `Korisnici`.
    Expected: `Aktivnih naloga: N+1`.
47. Check the active-account count before creating an account. If it is 5, skip to step 50.
    Expected: a number below 5.
48. Click `Novi korisnik`, enter `test-popuna1`, `Test`, `Popuna`, choose `Posmatrač`, and click `Sačuvaj`.
    Expected: the **Privremena lozinka** dialog for `test-popuna1`.
49. Click `Lozinka je kopirana, zatvori`.
    Expected: the count rises by one. Go back to step 47 with the next name (`test-popuna2`, `test-popuna3`). If more than 6 minutes have passed since step 46a, first repeat steps 46, 46a, and 46b.
50. Set `Status` to `Neaktivni` and hover over `Ponovo aktiviraj` on the `test-drugi` row.
    Expected: `Aktivnih naloga: 5`; the button is not dimmed and shows no tooltip.
51. Check the active-account count before creating the last account.
    Expected: `Aktivnih naloga: 5`.
52. Set `Status` to `Aktivni`.
    Expected: the list shows active accounts only.
53. Click `Novi korisnik`, enter `test-popuna9`, `Test`, `Popuna`, choose `Posmatrač`, and click `Sačuvaj`.
    Expected: the **Privremena lozinka** dialog for `test-popuna9`.
54. Click `Lozinka je kopirana, zatvori`.
    Expected: `Aktivnih naloga: 6`.
55. Set `Status` to `Neaktivni`.
    Expected: the `test-drugi` row's `Ponovo aktiviraj` is dimmed.
56. Hover the mouse over that `Ponovo aktiviraj`.
    Expected: a not-allowed cursor and the tooltip `Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).`
57. Click that `Ponovo aktiviraj`.
    Expected: nothing opens.
58. Press `Tab` until focus reaches that button.
    Expected: the button has the focus ring and the same tooltip appears.
59. Press `Escape`.
    Expected: the tooltip hides; focus stays on the button.
60. Press `Enter`.
    Expected: nothing opens.
61. Press `Space`.
    Expected: nothing opens.
62. Hover over `Novi korisnik`.
    Expected: it is dimmed with its tooltip `Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).`

**Part 7 — restore the database**

63. In both terminals, press `Ctrl+C`.
    Expected: the backend and the frontend end. If the backend still runs, step 64 fails with "file in use" and the restore is incomplete.
64. In PowerShell, run:
    ```powershell
    $db = "C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api"
    $backup = "$env:USERPROFILE\tm-slice08-backup"
    Remove-Item "$db\transport-manager.db-wal", "$db\transport-manager.db-shm" -ErrorAction SilentlyContinue
    Copy-Item "$backup\*" $db -Force
    Get-ChildItem "$db\transport-manager.db*" | Select-Object Name, Length
    ```
    Expected: no error; the listed files and sizes match step 2.
65. Start the backend and frontend as in steps 3 and 4, sign in as the administrator, and click `Korisnici`.
    Expected: `Aktivnih naloga: N0` (the value from step 7).
66. Set `Status` to `Svi`.
    Expected: no account whose username starts with `test-`.
67. Press `Ctrl+C` in both terminals.
    Expected: both commands end.
68. Run `Remove-Item -Recurse "$env:USERPROFILE\tm-slice08-backup"`.
    Expected: the backup folder is removed.

Not covered manually: the unknown-outcome and `ACCOUNT_ALREADY_ACTIVE` hints need a dropped connection that no safe step can produce without a code change. Stopping the backend makes the Vite proxy answer with its own error, which is not the connectivity case. The automated tests cover all five unknown-outcome variants.

### Scope check

- **Inside the slice.**
  - The only change outside the reactivation code is the user's Decision 2. It replaces the blocked `Deaktiviraj` on deactivated rows (a Slice 07 behavior) with `Ponovo aktiviraj`; two Slice 07 tests were updated for it.
  - Two small extractions remove duplication that this slice would otherwise have added: `ActiveAccountLimitReached()` and `applyActiveChange`.
- **Left out, as the slice says:**
  - restoring the old password or profile;
  - changing the profile or role during reactivation;
  - automatic deactivation of other accounts;
  - `--recover-admin`;
  - password reset and unlock (Slices 09 and 10).

### Remaining issues

- The real-browser parts of criterion 9 are NOT VERIFIED until the manual script is run.
- The reactivation audit entry records unchanged values too (for example `LockedOut` false → false). That is the user's explicit choice (Decision 1), stated in its own DESIGN bullet. It differs from the general DESIGN bullet "Changes contains the previous and new values of the fields that changed".

### Git state

- Branch: `claude/user-management-reactivate-user`, created from `master` at `5f553b32d0396c7199fef3186e1c3597483a7b96`. HEAD is the same commit.
- The working tree contains only the slice changes listed above; nothing unrelated is present.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The real-browser parts of criterion 9 remain NOT VERIFIED until the user runs the manual script above; no known defect is hidden by that.

### Manual test result

Manual test script of Pass 1 (real browser), all steps (Parts 0–7, steps 1–68): **PASS** (user, 2026-11-17). This verifies the real-browser parts of criterion 9.
