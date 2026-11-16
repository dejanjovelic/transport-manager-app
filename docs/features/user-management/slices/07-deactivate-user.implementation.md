# Slice 07 — Deactivate a user: implementation record

## Pass 1 - 2026-11-16 - initial

### Implemented

Slice 07, "Deactivate a user" (`docs/features/user-management/slices/07-deactivate-user.md`).

- `POST /api/users/{id}/deactivate` with `X-CSRF-TOKEN`, no body, `200 UserDto`.
- The checks run in one transaction inside the SQLite busy retry policy (`UserDeactivationTransaction`), on freshly read data, in the order from DESIGN:
  1. Acting administrator re-check: `401`, or an empty `403`.
  2. `404 USER_NOT_FOUND`.
  3. `403 OWN_ACCOUNT_ACTION_FORBIDDEN`.
  4. `400 ACCOUNT_ALREADY_INACTIVE` — `Nalog je već neaktivan.`
  5. `400 LAST_ACTIVE_ADMINISTRATOR`, only when the target currently counts as an active administrator (`ActiveAdministrators.WouldDeactivationLeaveNone`).
- No version token is used.
- Success sets `IsActive = false` and rotates the security stamp with `UpdateSecurityStampAsync`, which saves both in one update. Every session of the user ends on its next request.
- Success adds one `UserDeactivated` audit entry, `Changes = {"IsActive":{"Old":true,"New":false},"SecurityStampRotated":true}`, with no reason. It logs `User {UserId} deactivated by administrator {ActorUserId}` and returns the updated user.
- Exhausted busy retries return `503 DATABASE_BUSY`.
- Frontend:
  - A `Deaktiviraj` action in the `Radnje` column on `/korisnici`, a `RuleBlockedButton`. It is blocked on the administrator's own row (`Vaš nalog može da deaktivira drugi administrator.`) and on a deactivated account (`Nalog je već neaktivan.`).
  - Edit and role on a deactivated account were already blocked in Slices 05 and 06. Slices 09 and 10 will add their own blocked states.
  - The **Deaktivacija korisnika** confirmation dialog. It shows the username and name from the row and has no input fields; focus starts on `Otkaži`.
  - The dialog uses the shared write-failure handling (`useUserWriteOutcome`, `issuesTemporaryPassword: false`), including the remembered-outcome hint on `ACCOUNT_ALREADY_INACTIVE`.
  - On success the row is replaced in place and stays in the current filtered view, as DESIGN requires. The cached detail is set. `activeAccountCount` on every cached list page is lowered by one (`applyDeactivation`), so the count, the `Novi korisnik` limit, and the over-limit warning stop including the account without a refetch.

### Decisions

1. **Audit operation name for a deactivation.**
   - Options: `UserDeactivated` (recommended, follows `UserCreated`/`UserProfileUpdated`/`UserRoleChanged`) or `UserDeactivation`.
   - The user chose `UserDeactivated`.
   - The `Changes` shape follows from the slice ("previous and new `IsActive` and the stamp rotation") and the existing `SecurityStampRotated` key.
   - Recorded in `docs/DESIGN.md` (audit bullets) with "(Confirmed by the user on 2026-11-16, user-management Slice 07.)".

Derived, not decided:
- **Contract:** route, method, and no body (DESIGN "User-management API"); `200 UserDto` (same); error codes and messages (DESIGN "User-management rejections"); `503 DATABASE_BUSY` (AGENTS.md §13, DESIGN); actor re-check `401` and empty `403` (DESIGN); antiforgery `400` (existing writes).
- **Lowering the cached active count locally rather than refetching the list:** DESIGN requires the row to stay in place until the list is read again, and AC 3 requires the count to stop including the account. Local adjustment is the only way to satisfy both.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Controllers/UsersController.cs`: the `POST {id}/deactivate` action with its response types.
- `TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs`: `DeactivateUserAsync`.
- `TransportManager-be/TransportManager.Api/Services/UserManagementService.cs`:
  - Adds `DeactivateUserAsync` and `DeactivateOnceAsync`.
  - Extracts the other-active-administrators loop from the role change into `CountOtherActiveAdministratorsAsync`, and the rejection into `LastActiveAdministrator()`. This avoids duplicating them, and the role change behavior is unchanged (`UserRoleChangeTests` pass).
- `TransportManager-be/TransportManager.Api/Domain/ActiveAdministrators.cs`: `WouldDeactivationLeaveNone`.
- `TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs`: `AuditOperations.UserDeactivated`.

Frontend:
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (**generated** by `npm run generate:api`): the new endpoint.
- `TransportManager-fe/src/api/users.ts`: `deactivateUser(id)`.
- `TransportManager-fe/src/utils/userCache.ts`: `applyDeactivation`.
- `TransportManager-fe/src/components/DeactivateUserDialog.tsx` (new): the confirmation dialog.
- `TransportManager-fe/src/pages/UsersPage.tsx`: the row action, its blocked reasons, and the dialog state.

Tests:
- `Tests/TransportManager.Api.Tests/Controllers/UserDeactivationTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Domain/ActiveAdministratorsTests.cs`.
- `TransportManager-fe/src/components/DeactivateUserDialog.test.tsx` (new).
- `TransportManager-fe/src/pages/UsersPage.test.tsx`.

Design record: `docs/DESIGN.md`, the `UserDeactivated` audit bullet.

Implementation record: `docs/features/user-management/slices/07-deactivate-user.implementation.md` (this file).

### Tests added or changed

**`UserDeactivationTests` (17 test methods, 21 cases):**
- Success: `200`, the body, stored `IsActive = false`, a rotated stamp, nothing else changed, and the exact audit entry (fields, keys `IsActive` and `SecurityStampRotated` only, no secrets). Also the info log and `no-store`.
- Sessions on two devices get `401`. Sign-in with the correct password returns the same status and the same raw body as a wrong password (`SIGN_IN_FAILED`) and creates no session. The acting administrator's session is unaffected.
- Reads: the active count drops by one; the account is absent from `active` and present in `inactive` and `all`; `GET {id}` returns it with `isActive: false`.
- `ACCOUNT_ALREADY_INACTIVE` for a seeded inactive account and for a second deactivation (one audit entry in total). `OWN_ACCOUNT_ACTION_FORBIDDEN`, which also leaves the admin session alive. `USER_NOT_FOUND`.
- Another active administrator can be deactivated, and their session ends.
- An account with no role or several roles is deactivated with its roles unchanged.
- Mutual deactivation through `TransactionBarrier` produces one `200` and one `401`, leaving exactly one active administrator and one audit entry.
- An unexpected JSON body (`reason`) is ignored and never stored.
- Antiforgery missing or invalid gives `400`. The policy gives anonymous `401`, and a restricted administrator or an operator an empty `403`.
- A deactivated actor, a re-stamped actor, or a demoted actor each get `401` or an empty `403`.
- Busy retries exhausted give `503 DATABASE_BUSY`, and the target's session stays alive.
- Every rejection asserts that nothing was written (`IsActive`, both stamps) and that no audit entry exists.

**`ActiveAdministratorsTests`:** the deactivation rule fires only for a counting target with no other active administrator, and never for an operator, a viewer, or an account with no role or several roles.

**`DeactivateUserDialog.test.tsx` (16 tests):**
- Content: no input fields, focus on `Otkaži`, and `Otkaži` sends nothing.
- Success: no body plus the anti-forgery header. The row is updated in place and shows `Neaktivan`. `Aktivnih naloga` drops 2 → 1 without a list read. The detail is cached, and the row's actions are blocked at once.
- Rejections: four codes shown as form errors.
- Generic failure for an empty `403` or `500`.
- `DATABASE_BUSY`: the request is resent only by hand.
- Five unknown-outcome cases: lists marked stale, the count unchanged, nothing resent, no password note.
- The remembered-outcome hint without the password note on `ACCOUNT_ALREADY_INACTIVE`.
- The dialog cannot be closed while the request is in flight.

**`UsersPage.test.tsx`:**
- A new block, "deactivate action on the user list": enabled for other accounts of any role; blocked on the own row (matched by username, not by name); all three actions blocked, each with its reason, on a deactivated account; opens the confirmation for the row.
- The Slice 02/06 column-content test was updated for the new button and its own-row tooltip text. This is an expected consequence: the test pins the text of the `Radnje` cell.

### Verification performed

All checks ran in the working tree on the final code. Only this record changed after the last check.

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `dotnet test` (filter `UserDeactivationTests`, `ActiveAdministratorsTests`, `UserRoleChangeTests`) | PASS, 80/80 |
| Full backend suite, 10 runs on one build (`--no-build`, the final build after the last backend change and the verified mutation restores), per-run trx | PASS, 10/10 runs, 583/583 each, 0 failures. Durations: 1 m 11 s – 1 m 18 s for runs 1–6, 2 m 26 s – 2 m 39 s for runs 7–10, all green |
| `npm run generate:api` | PASS; the regenerated file matches the committed-to-be version (`check:api` passes) |
| `npm run build` (check:api + tsc -b + vite build) | PASS |
| `npm run lint` | PASS |
| `npm test` | PASS, 16 files, 336 tests |

Mutation runs. Each file was backed up, mutated, tested with only the targeted tests, restored, and the restore verified by `cmp` (backend) or a SHA-256 hash (frontend).

| # | Mutation | Result |
|---|---|---|
| M1 | Own-account check removed | Caught by `The_administrators_own_account_returns_403_...` |
| M2 | `ACCOUNT_ALREADY_INACTIVE` check removed | Caught by 2 tests |
| M3 | `UpdateAsync` instead of `UpdateSecurityStampAsync` (no rotation) | Caught by 3 tests, including session revocation |
| M4 | Domain rule never fires | Caught by `Deactivating_the_only_active_administrator_would_leave_none` |
| M5 | Domain rule ignores `targetCounts` | Caught by 4 cases (operator, viewer, no role, several roles) |
| M6 | Service skips `throw LastActiveAdministrator()` | **Survived**; see Remaining issues |
| M7 | Audit `Changes` gains a `Reason` key | Caught by 5 tests |
| F1 | Cached active count not lowered | Caught |
| F2 | Own-row deactivate reason removed | Caught by 2 tests |
| F3 | Deactivated-row deactivate reason removed | Caught |
| F4 | `issuesTemporaryPassword: true` | Caught by 6 tests |
| F5 | Row not updated after success | Caught |

Artifacts:
- The backend tests create temporary SQLite databases that `AuthenticationWebApplicationFactory` deletes on dispose.
- `dotnet build` writes `openapi/TransportManager.Api.json` (ignored).
- `npm run build` overwrites `TransportManager-be/TransportManager.Api/wwwroot/` (ignored).
- The trx files and logs from the repeated runs are in the session temp folder, outside the repository.

Environment note: in this session `npx vitest` fails under Git Bash with "Vitest failed to find the current suite" for every test file, including existing ones. Git Bash passes the path as `C:/...`, which loads vitest twice. Every frontend command was run from PowerShell (`c:\...`), where all files pass.

### Acceptance criteria status

1. `200`, `IsActive = false`, rotated stamp, one audit entry without a reason: **PASS**. Evidence: `Deactivating_an_active_account_returns_200_...`.
2. Next request `401`; later sign-in fails with uniform `SIGN_IN_FAILED`: **PASS**. Evidence: `The_deactivated_users_next_request_gets_401_...`.
3. Leaves the active count, listed under `Neaktivni` and `Svi`, still returned by `GET {id}`: **PASS**. Evidence: `The_deactivated_account_leaves_the_active_count_...`; the frontend count update is in the dialog success test.
4. `ACCOUNT_ALREADY_INACTIVE`, `OWN_ACCOUNT_ACTION_FORBIDDEN`, `USER_NOT_FOUND`: **PASS**. Evidence: one test each, plus the double-deactivation test.
5. Only active administrator gives `LAST_ACTIVE_ADMINISTRATOR`; mutual race lets at most one succeed: **PASS**. Evidence: domain tests (M4, M5) and `Two_administrators_deactivating_each_other_...`. Over HTTP the rejection itself cannot be reached (see Remaining issues); the race guarantee holds and is tested.
6. Operator and `Neispravna uloga` never trigger the check: **PASS**. Evidence: domain tests (M5) and the no-role and multi-role deactivation tests.
7. Any rejection writes nothing, adds no audit entry, ends no session: **PASS**. Evidence: `AssertNothingWrittenAsync` in every rejection test; session checks in the own-account and busy tests.
8. No reason field; blocked on the own row; a deactivated account's other actions blocked: **PASS**. Evidence: jsdom tests, and the manual script below, steps 1–11, which the user ran and reported as PASS on 2026-11-16 (tooltip placement, the layout of three buttons, focus in a real browser).

Manual test script (Edge or Chrome, desktop):

1. From the repository root run `dotnet run --project TransportManager-be/TransportManager.Api`. In `TransportManager-fe/` run `npm run dev`. Open `https://localhost:5173` and sign in as an administrator.
2. On the home page click `Korisnici`. Expected: the page with heading **Korisnici**.
3. On your own row, hover `Deaktiviraj`. Expected: the button is dimmed with a not-allowed cursor, and the tooltip reads `Vaš nalog može da deaktivira drugi administrator.` Clicking it opens nothing.
4. Click `Promeni ulogu` on your own row, then press Tab. Expected: focus moves to `Deaktiviraj` and the tooltip appears. Press Escape: the tooltip hides and focus stays on the button.
5. Click `Novi korisnik`. Create username `test-deakt`, Ime `Test`, Prezime `Deaktivacija`, Uloga `Operater`, and save. Note the temporary password from the one-time dialog, then close it with its button.
6. Open a private window at `https://localhost:5173`. Sign in as `test-deakt` with the temporary password, set a new password on the required password-change screen, and note it. Expected: the normal home page. Leave this window open and do not reload it.
7. Back in the administrator window, on the `test-deakt` row click `Deaktiviraj`. Expected: the **Deaktivacija korisnika** dialog shows `test-deakt (Test Deaktivacija)` and has no input field; `Otkaži` has focus. Click `Otkaži`. Expected: the dialog closes and the row is unchanged.
8. Click `Deaktiviraj` on the row again, then `Deaktiviraj` in the dialog. Expected:
   - The dialog closes.
   - The row stays in the list (filter still `Aktivni`) with status `Neaktivan`.
   - `Aktivnih naloga` is one lower.
   - All three row buttons are dimmed. Their tooltips read `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.` (`Izmeni podatke`, `Promeni ulogu`) and `Nalog je već neaktivan.` (`Deaktiviraj`).
9. Check the `Radnje` column at full width and in DevTools device mode at 375 px width. Expected: the three buttons wrap readably and the tooltips are not cut off.
10. Reload the page with F5. Expected: `test-deakt` is no longer listed under `Aktivni`. Choose Status `Neaktivni`, then `Svi`. Expected: it is listed in both.
11. In the private window, click any link or reload. Expected: the session ends and the sign-in page appears. Sign in as `test-deakt` with the new password from step 6. Expected: `Prijava nije uspela. Proverite korisničko ime i lozinku.` Close the private window.
12. Cleanup (optional; accounts cannot be deleted in the app, and reactivation is Slice 08):
    - Stop the backend (Ctrl+C). If it is still running, it holds the database open.
    - Back up `TransportManager-be/TransportManager.Api/transport-manager.db`.
    - Run the following. The sqlite3 CLI does not enforce foreign keys by default, so every table is cleared explicitly:

      ```
      sqlite3 TransportManager-be/TransportManager.Api/transport-manager.db
      BEGIN;
      DELETE FROM AuditEntries WHERE EntityId = (SELECT Id FROM AspNetUsers WHERE NormalizedUserName = 'TEST-DEAKT');
      DELETE FROM AspNetUserRoles WHERE UserId = (SELECT Id FROM AspNetUsers WHERE NormalizedUserName = 'TEST-DEAKT');
      DELETE FROM AspNetUserClaims WHERE UserId = (SELECT Id FROM AspNetUsers WHERE NormalizedUserName = 'TEST-DEAKT');
      DELETE FROM AspNetUserLogins WHERE UserId = (SELECT Id FROM AspNetUsers WHERE NormalizedUserName = 'TEST-DEAKT');
      DELETE FROM AspNetUserTokens WHERE UserId = (SELECT Id FROM AspNetUsers WHERE NormalizedUserName = 'TEST-DEAKT');
      DELETE FROM AspNetUsers WHERE NormalizedUserName = 'TEST-DEAKT';
      COMMIT;
      .quit
      ```

    - Removing these audit rows breaks the append-only rule, which is acceptable only for this local test database.
    - If `.quit` is skipped and the tool stays open, the next backend start can hit `SQLITE_BUSY`.

### Scope check

The change stayed inside the slice. The only change outside the new behavior is the extraction of `CountOtherActiveAdministratorsAsync` and `LastActiveAdministrator()` from the role change, which removes duplication the slice would otherwise have introduced.

Left out: reactivation (Slice 08), a deactivation reason, deletion, and the reset and unlock blocked states (Slices 09 and 10). No SCSS change was needed; the third button uses the existing `RuleBlockedButton` styles.

### Remaining issues

- Mutation M6 survived. Over HTTP, `LAST_ACTIVE_ADMINISTRATOR` cannot be returned for a deactivation:
  - The acting administrator must pass the in-transaction re-check as an active administrator who is not the target, so at least one other administrator always remains.
  - In the mutual race, the losing request is stopped first by the actor re-check (`401`).
  - The rule is defense in depth. Its logic is covered by the domain tests (M4 and M5 caught), and the race guarantee by the integration test.
  - The Slice 06 record notes the same limitation for role changes.
- `UpdateSecurityStampAsync` saves with the loaded `ConcurrencyStamp`. If a write slipped in between, Identity would report `ConcurrencyFailure`, and the service would turn it into an unexpected failure (`500`). Under SQLite WAL snapshot isolation, a write that commits after this transaction's read makes the upgrade fail with `SQLITE_BUSY` instead, which the retry policy handles, so the path is not expected to be reachable. It is the same handling as an unexpected Identity failure in the other writes.
- Environment: vitest fails under Git Bash (path casing); run frontend tests from PowerShell or cmd.

### Git state

- Branch `claude/user-management-deactivate-user`, based on `master` at `7537b787b424148c45c333687bd79646c936a2cc`. HEAD is the same commit; nothing has been committed.
- The working tree contains only the changes listed above.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice. The user ran manual script steps 1–11 and reported PASS on 2026-11-16. Step 12, the optional cleanup, was not reported.

## Decisions after Review 1 - 2026-11-16

Review 1 returned ACCEPT. The user recorded these decisions. Only documentation changed; no code changed.

1. **Review finding 1 (P3) accepted.** `LAST_ACTIVE_ADMINISTRATOR` cannot be reached through the API for a deactivation. The reason is the same as Slice 06 decision 4 for role changes:
   - the acting administrator is re-checked first, is an active administrator, and cannot be the target;
   - in the mutual race, the second transaction fails its actor re-check with `401`.

   AC 5's `400` stays verified at unit level (`ActiveAdministrators.WouldDeactivationLeaveNone`, mutations M4 and M5). The race guarantee is verified by the integration test. Mutation M6 surviving is expected. No test seam is added.
2. **A list refetch on window focus counts as reading the list again** (review open decision 1). The deactivated row may leave the current filtered view when the browser window regains focus. The same applies to the profile-edit and role-change rows from Slices 05 and 06. User-list queries keep the TanStack Query default `refetchOnWindowFocus`. Recorded in `docs/DESIGN.md` next to the row-stays-in-place rule, with "(Confirmed by the user on 2026-11-16, user-management Slice 07.)".
