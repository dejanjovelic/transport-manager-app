# Implementation record — Slice 05: Change a password voluntarily

## Pass 1 - 2026-10-14 - initial

### Implemented

Slice 05, Change a password voluntarily. A user in a normal session changes their password at `/lozinka` by entering the current password, the new password and its confirmation. The request is `POST /api/auth/password-change`. The current password is verified inside a serializable transaction against freshly read user data.
- A wrong current password counts toward the Identity lockout that sign-in uses.
- Success replaces the password, resets the failed-access counter and rotates the security stamp, which revokes every session including the initiating one. It also clears the cookie, and the frontend clears its auth state and private data and shows the login page.

The pass also fixes the known Slice 03 defect (review, optional improvement 1). The mandatory change now reads fresh user data inside its transaction, so a concurrent duplicate submission returns `403` instead of `500`.

Material decisions D1–D7, confirmed by the user in this session and recorded in `docs/DESIGN.md`:
- **D1:** the endpoint contract.
- **D2:** `CURRENT_PASSWORD_INCORRECT` and the order of rejections.
- **D3:** `PASSWORD_UNCHANGED`, checked only after the current password is verified.
- **D4:** shared lockout counter, sessions stay valid at lockout, and the separate `PASSWORD_CHANGE_LOCKED` code.
- **D5:** a concurrent loser gets `401` through an in-transaction stamp check.
- **D6:** `/lozinka`, the home-page link, error placement, and the new `401` login notice.
- **D7:** the `500` deferral for exhausted `SQLITE_BUSY` retries is extended to the new endpoint.

Pre-implementation finding: a probe in an isolated scratch project with the same provider versions (EF Core SQLite 10.0.10, SQLitePCLRaw 2.1.13) traced the SQL sent by `Database.BeginTransactionAsync(IsolationLevel.Serializable)` as `BEGIN IMMEDIATE;`. A second writer got `SQLITE_BUSY` (code 5), so the write lock is taken when the transaction begins.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`: `POST password-change` endpoint (`NormalSession` policy, `[ValidateAntiForgeryToken]`, 204/400/401/403); three new `ApiErrorDto` constants; mapping from result to status.
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`:
  - Slice 03 fix: `unitOfWork.DiscardFailedAttempt()` before `BeginTransactionAsync` in `ReplaceTemporaryPasswordOnceAsync`, with a comment.
  - New `ChangePasswordAsync` and `ChangePasswordOnceAsync`. The lockout result is decided before `CommitAsync`, and nothing follows a commit inside an attempt.
  - New `RejectVoluntaryPasswordChange` Warning log (`Password change rejected for user {UserId} with reason {Reason}`).
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`: `ChangePasswordAsync`.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/PasswordChangeRequestDto.cs` (new): three `[Required]` fields; `PrintMembers` hides all three.
- `TransportManager-be/TransportManager.Api/Services/Models/PasswordChangeResult.cs` (new): result enum.

Backend tests:
- `Tests/TransportManager.Api.Tests/Infrastructure/SerializableTransactionBarrier.cs` (new): one-shot `DbTransactionInterceptor` barrier.
  - Holds serializable transactions in `TransactionStarting`, before `BEGIN`, until N have arrived.
  - Waits 10 s at most, then throws.
  - Once released, every later transaction passes, including retries.
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`: registers the barrier (inactive unless switched on) and exposes it.
- `Tests/TransportManager.Api.Tests/Controllers/MandatoryPasswordChangeTests.cs`: added `Concurrent_changes_of_the_same_user_succeed_once_and_forbid_the_other`; existing tests unchanged.
- `Tests/TransportManager.Api.Tests/Controllers/PasswordChangeTests.cs` (new): voluntary-change integration tests.

Frontend:
- `TransportManager-fe/src/utils/passwordPolicy.ts` (new): `satisfiesPasswordPolicy` and `passwordPolicyMessage`, moved unchanged (`\p{Lu}`/`\p{Ll}` kept, as approved).
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`: imports the moved helper; behaviour unchanged.
- `TransportManager-fe/src/pages/PasswordChangePage.tsx` (new): the voluntary form.
- `TransportManager-fe/src/routes/loginNotices.ts` (new): typed key → Serbian text table for sign-in notices (`state.notice`), designed so Slice 06 can add keys.
- `TransportManager-fe/src/pages/LoginPage.tsx`: also shows `state.notice`; the `passwordChanged` notice is unchanged.
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`: `Promeni lozinku` link.
- `TransportManager-fe/src/App.tsx`: `/lozinka` route under `NormalSessionRoute`.
- `TransportManager-fe/src/api/authentication.ts`: `PasswordChangeRequest` type and `changePassword()`.
- `TransportManager-fe/src/api/generated/api-schema.d.ts`: **generated** by `npm run generate:api`.
- `TransportManager-fe/src/styles/main.scss`: `.page-link` style.

Frontend tests:
- `TransportManager-fe/src/pages/PasswordChangePage.test.tsx` (new).
- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`: added a link test.
- `TransportManager-fe/src/api/authentication.test.ts`: added a `changePassword` test.

Documentation (listed separately):
- `docs/DESIGN.md`:
  - Line 69 deferral extended to `POST /api/auth/password-change` (D7).
  - Four new bullets after the mandatory-change bullet (D1–D6), each marked "Confirmed by the user in Slice 05".
- `docs/features/authentication/slices/05-change-password-voluntarily.implementation.md`: this record.

### Tests added or changed

`MandatoryPasswordChangeTests`:
- Concurrent mandatory changes through the barrier → {`204`, `403`}. Checks that the barrier released, `MustChangePassword = false`, exactly one success log, the temporary password `401`, and the new password `200`.

`PasswordChangeTests` (21 cases):

| Test | What it verifies |
|---|---|
| `Successful_change_requires_new_sign_in_with_new_password` | `204`, cookie cleared, `401` afterwards, old password `401`, new password normal session |
| `Successful_change_revokes_every_existing_session_including_a_replayed_initiating_cookie` | Other session, initiating client and raw cookie replay all `401` |
| `Invalid_new_password_is_rejected_without_changes` (3 cases) | Mismatch and two policy cases: code and message; nothing written |
| `Missing_field_is_rejected_without_changes` (3 cases) | Framework `400`; nothing written |
| `Wrong_current_password_is_rejected_and_counts_a_failed_attempt` | `CURRENT_PASSWORD_INCORRECT`, counter 1, Warning log line with user id and reason; session valid |
| `Confirmation_mismatch_is_reported_before_a_wrong_current_password_and_writes_nothing` | D2 order; counter 0 |
| `Wrong_current_password_is_reported_even_when_the_new_password_equals_the_real_current_one` | D2 condition 1 |
| `Unchanged_password_is_rejected_after_verification_and_writes_nothing` | `PASSWORD_UNCHANGED`; an earlier failure stays counted (no reset written) |
| `Fifth_failure_locks_the_change_and_sign_in_without_ending_the_session` | 5th failure → `PASSWORD_CHANGE_LOCKED` with `LockoutEnd` set; then correct and wrong current password both `PASSWORD_CHANGE_LOCKED`; counter, `LockoutEnd` and stamp unchanged; session and access still work; sign-in `401 SIGN_IN_FAILED`; Warning log `ChangeLocked` |
| `Failed_sign_ins_and_failed_changes_share_one_lockout_counter` | 4 sign-in failures + 1 change failure → locked |
| `Successful_change_resets_the_failed_attempt_counter` | Counter 2 → 0 |
| `Change_requires_antiforgery_token` | `400`; nothing written |
| `Anonymous_request_is_unauthorized` | `401`, no redirect |
| `Restricted_session_cannot_use_the_voluntary_change` | `403`; nothing written |
| `User_deactivated_during_the_session_is_rejected_without_changes` | `IsActive = false` written directly in the database → `401`; stamp, counter and password unchanged |
| `Concurrent_changes_of_the_same_user_succeed_once_and_reject_the_revoked_session` | {`204`, `401`} through the barrier; one success log; `SessionNotRecognized` logged; counter 0; old password `401`, new password `200` |
| `Logs_record_outcomes_without_submitted_passwords` | Positive control for the success and rejection logs; no submitted password in Trace-level logs |

Frontend:
- `PasswordChangePage.test.tsx` (10 tests; HTTP faked through the axios adapter, the page's API function is not mocked):
  1. Normal render with the correct `autoComplete` values, a `Nazad` link and no alert.
  2. Required, policy and mismatch messages without a request being sent.
  3. `204` → `Prijava` with the success notice; query data cleared; `X-CSRF-TOKEN` header and exact three-field body.
  4. `401` → `Prijava` with the new notice; query data cleared; no alert.
  5. `CURRENT_PASSWORD_INCORRECT` at the current-password field, no alert.
  6. `PASSWORD_UNCHANGED` at the new-password field, no alert.
  7. `PASSWORD_CHANGE_LOCKED` as an alert, no sign-out request.
  8. Network error keeps all three inputs and shows the connection message.
  9. Submit disabled while the request is pending.
  10. A restricted session is redirected to `/promena-lozinke`.
- `PrivateHomePage.test.tsx`: the `Promeni lozinku` link points to `/lozinka`.
- `authentication.test.ts`: `changePassword` fetches the token first, then posts the three fields with `X-CSRF-TOKEN`.

### Verification performed

All checks ran in the repository working tree on branch `claude/auth-change-password-voluntarily`.

| Check | Result |
|---|---|
| Red run, `dotnet test Tests/TransportManager.Api.Tests --filter "FullyQualifiedName~MandatoryPasswordChangeTests.Concurrent"`, before the fix | **FAIL as expected**. `Expected: [NoContent, Forbidden]` / `Actual: [NoContent, InternalServerError]`. The barrier-released assertion, which comes before the status check, passed. |
| Same filter on all of `MandatoryPasswordChangeTests`, after the fix | PASS 12/12 |
| `PasswordChangeTests` + `MandatoryPasswordChangeTests` (filter `~PasswordChangeTests`) | PASS 33/33 |
| Mutation: `DiscardFailedAttempt()` removed from `ChangePasswordOnceAsync` | Voluntary concurrency test FAILED (`[NoContent, InternalServerError]`). File restored and checked byte-identical. |
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln` | PASS 84/84 |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS (exit 0) |
| Both concurrency tests, 3 runs in a row (`--no-build`) | PASS 2/2 each time |
| `npm run generate:api` | Run; the generated diff adds only the new endpoint and DTO |
| `npm run lint` | PASS (exit 0) |
| `npm test` | PASS 38/38 in 4 files |
| `npm run build` (includes `check:api`) | PASS |
| Manual browser check | NOT RUN: component tests and HTTP integration tests cover the criteria |

Artifacts created or overwritten:
- `bin/` and `obj/`.
- `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json` (ignored).
- The backend `wwwroot/` from `npm run build` (ignored).
- Temporary SQLite test databases in the system temp directory, deleted by the factory.
- The BEGIN-mode probe (scratchpad project) left its temp database in the system temp directory because its own cleanup failed; it was deleted by hand.

### Acceptance criteria status

1. A normal session can open and submit the form — **PASS**. Route and link tests (frontend); `Successful_change_requires_new_sign_in_with_new_password` (backend).
2. Current password, new password and matching confirmation required — **PASS**. `Missing_field_is_rejected_without_changes`; the frontend required and mismatch test; the mismatch case in `Invalid_new_password_is_rejected_without_changes`.
3. The current password is verified before the change — **PASS**. `Wrong_current_password_is_rejected_and_counts_a_failed_attempt`; `Wrong_current_password_is_reported_even_when_the_new_password_equals_the_real_current_one`.
4. The new password satisfies the policy — **PASS**. Policy cases in `Invalid_new_password_is_rejected_without_changes`; the frontend policy test.
5. Wrong current password, policy violation or mismatch leaves the password unchanged — **PASS**. Every rejection test checks that the stamp is unchanged and the old password still signs in. Only the lockout counter is written for a wrong current password, which is D4.
6. Success revokes every session, including the initiating one — **PASS**. `Successful_change_revokes_every_existing_session_including_a_replayed_initiating_cookie`.
7. After success, protected content needs a new sign-in with the new password — **PASS**. Backend: `/api/application/access` returns `401` after the change. Frontend: the `204` test (login page, private data cleared).
8. The previous password no longer authenticates — **PASS**. The success test and both concurrency tests: old password `401`.
9. Established anti-forgery protection — **PASS**. `Change_requires_antiforgery_token`; the frontend header assertions.

Additional conditions:
- **Slice 03 defect fixed — PASS.** Red-then-green run above.
- **Voluntary concurrency — PASS.** Test plus mutation check.
- **Deactivated user → `401` — PASS.**
- **Barrier is one-shot with a timeout — PASS.** By construction; it was not exercised by a separate test.

### Scope check

The change stays within Slice 05 plus the approved Slice 03 fix and the DESIGN.md record. Intentionally left out:
- The `503` mapping (deferred, D7).
- Changing the `\p{Lu}`/`\p{Ll}` client check.
- Session lifetime and the general session-ended message (Slice 06).
- Admin reset and recovery.
- A navigation bar or account area.

No deviations from the approved review.

### Remaining issues

1. **For Slice 06:** `PasswordChangeRequiredPage` still treats a `401` from the mandatory change as a connection error ("Lozinka nije promenjena. Proverite vezu..."), as decided (not changed in this slice). Slice 06 can use `routes/loginNotices.ts` for its session-ended handling.
2. **Client policy check:** `satisfiesPasswordPolicy` still accepts non-ASCII upper/lower-case letters that the server rejects. The server is authoritative, and the form shows its `PASSWORD_POLICY_VIOLATION` message. Unchanged, as approved.
3. **Busy retries:** exhausted `SQLITE_BUSY` retries on the new endpoint return `500` (deferral recorded in DESIGN.md, D7). The retry path of `ChangePasswordOnceAsync`, including retrying a committed-counter attempt, is not covered by a dedicated contention test.
4. **Red run cause:** the run showed the expected loser status (`500`). The underlying Identity `ConcurrencyFailure` was not separately read from the response body or logs; it is inferred from the Slice 03 review analysis and from the fix turning the test green.
5. **Frontend mutation checks:** not performed for the new page tests.

### Git state

- Working branch: `claude/auth-change-password-voluntarily`.
- Base: `master` at `2136d5f241189fe65e8ad9c9d17e91bd3572706e`.
- HEAD: `2136d5f241189fe65e8ad9c9d17e91bd3572706e` (no commits).
- The working tree contains only the changes listed above. There were no unrelated changes before or during the work.
- No automatic commit, push or merge was performed.

### Handoff

Ready for review-slice.

## Pass 2 - 2026-10-14 - correction

### Implemented

Correction pass for Slice 05 after Review 1 (`05-change-password-voluntarily.review.md`, CHANGES REQUIRED). Production behaviour is unchanged; this pass adds the missing test protection and the design record entry.
- **Finding 1 (D3 order):** a test now proves that the unchanged-password comparison runs only after the current password is verified.
- **Finding 2 (in-transaction `403`):** a test now reaches and proves the in-transaction `MustChangePassword` step, and `docs/DESIGN.md` lists it in the voluntary-change order.
- **Optional improvement 1 (approved by the user):** the barrier's sync path now throws `TimeoutException` on timeout.
- **Optional improvement 2 (retry-path test):** not implemented, as instructed.

**Deviation from the test shape suggested in the review (approved by the user in the correction preview).** For Finding 2, writing `MustChangePassword = true` before sending the request would not reach the service branch.
- The security stamp validator rebuilds the principal from the database on every request, so the `requiresPasswordChange` claim is read fresh and the `NormalSession` policy returns `403` first.
- Such a test would pass even under M7.
- The new test therefore holds the SQLite write lock, waits until the request has passed authorization and reached the barrier (armed for one participant), and only then writes and commits the flag. The transaction's fresh read then sees it.

### Changed files

Changed in this pass:
- `Tests/TransportManager.Api.Tests/Controllers/PasswordChangeTests.cs`:
  - Added `Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect` (Finding 1).
  - Added `User_required_to_change_password_during_the_request_is_forbidden_without_changes` (Finding 2).
  - Added private helpers `ExecuteAsync` (raw SQL on the locking connection) and `WaitUntilAsync` (5 s bounded polling); `using Microsoft.Data.Sqlite`.
- `Tests/TransportManager.Api.Tests/Infrastructure/SerializableTransactionBarrier.cs`: `TransactionStarting` (sync) throws `TimeoutException` when `Wait` returns `false`. The async path rethrows its timeout with the same message, so both paths fail alike. Its timing is unchanged.
- `docs/DESIGN.md`: in the voluntary-change bullet, after the `401` clause, added "a user who now must change the password returns `403`;" before `PASSWORD_CHANGE_LOCKED` (Finding 2).
- `docs/features/authentication/slices/05-change-password-voluntarily.implementation.md`: this Pass 2 entry.

Unchanged in this pass, and still part of the slice (see Pass 1 for details):
- All production backend and frontend files.
- The generated API schema and the other test files.
- `docs/features/authentication/slices/05-change-password-voluntarily.review.md`: the reviewer's record, untracked and preserved.

### Tests added or changed

- `Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect`
  - Request: `currentPassword = newPassword = confirmNewPassword = "Pogresna9?"`, which is wrong but meets the policy.
  - Expected: `400 CURRENT_PASSWORD_INCORRECT` with its message.
  - `AssertNothingWrittenAsync(..., expectedFailedCount: 1)`: stamp unchanged, `AccessFailedCount` 1, no `LockoutEnd`, `/api/auth/session` `200`, `/api/application/access` `204`, the old password still signs in.
- `User_required_to_change_password_during_the_request_is_forbidden_without_changes`
  1. Normal session.
  2. The test takes the write lock with an external `BEGIN IMMEDIATE` connection and arms the barrier for 1.
  3. Sends the request and waits for `Released` (max 5 s).
  4. Runs `UPDATE AspNetUsers SET MustChangePassword = 1 …; COMMIT;`.
  5. Expected: `403`. `MustChangePassword` true (the test's own write), stamp unchanged, `AccessFailedCount` 0, no `LockoutEnd`, the current password still valid and the new one not (checked from a fresh scope).

### Verification performed

All checks ran in the repository working tree.

| Check | Result |
|---|---|
| The two new tests on the code before any mutation | PASS 2/2 |
| **M2**: `PASSWORD_UNCHANGED` comparison moved to just before `CheckPasswordAsync`; test `Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect` | **FAIL as intended**: `Expected: "CURRENT_PASSWORD_INCORRECT"` / `Actual: "PASSWORD_UNCHANGED"` |
| After restoring M2 | Byte-identical (checked byte-for-byte by the mutation script) |
| **M7**: in-transaction `MustChangePassword` check removed; test `User_required_to_change_password_during_the_request_is_forbidden_without_changes` | **FAIL as intended**: `Expected: Forbidden` / `Actual: NoContent` |
| After restoring M7 | Byte-identical. SHA-256 of `AuthenticationService.cs` before the mutations and after both restores: `468A639D8EDC2B3A01DB1C840248EE15DFD4802584E0D5B6B4CC3FEB8940581B` |
| The two new tests after the restores | PASS 2/2 |
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln` | PASS 86/86 (84 earlier + 2 new) |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS (exit 0) |
| `npm run lint` | PASS (exit 0) |
| `npm test` | PASS 38/38 in 4 files |
| `npm run build` (includes `check:api`) | PASS; the output bundle hash is identical to Pass 1 (`index-D6W-cMju.js`), consistent with no frontend change |

The mutations were applied by a helper script in the session scratchpad (`mutate.ps1`). It writes the mutated text, runs one test, then restores the original bytes and compares them.

Not repeated in this pass:
- **`npm run generate:api`:** no controller or DTO changed, and `check:api` passed.
- **The 3 consecutive concurrency runs:** the code they exercise is unchanged. Both concurrency tests ran again inside the full `dotnet test`. The barrier change affects only the sync path, which isn't used.
- **The BEGIN-mode probe:** unchanged provider.

Not run:
- **A direct test of the barrier's sync timeout path:** the sync path isn't used, because `UnitOfWork` begins transactions asynchronously.
- **Manual browser check:** not needed for this pass's changes.

Artifacts created or overwritten: `bin/` and `obj/`, the `openapi/` JSON, the backend `wwwroot/` (rebuilt with an identical bundle), temporary SQLite test databases in the system temp directory (deleted by the factory), and the scratchpad script `mutate.ps1`.

### Acceptance criteria status

1. A normal session can open and submit the form — **PASS**. Unchanged; Pass 1 evidence, re-run in 86/86 and 38/38.
2. Current password, new password and matching confirmation required — **PASS**. Unchanged; Pass 1 evidence.
3. The current password is verified before the change — **PASS**. Pass 1 evidence, plus `Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect`, which now protects the ordering (fails under M2).
4. The new password satisfies the policy — **PASS**. Unchanged; Pass 1 evidence.
5. A wrong current password, policy violation or mismatch leaves the password unchanged — **PASS**. Pass 1 evidence, plus the new Finding 1 test (stamp unchanged, only the counter written).
6. Success revokes every session, including the initiating one — **PASS**. Unchanged; Pass 1 evidence.
7. After success, protected content needs a new sign-in — **PASS**. Unchanged; Pass 1 evidence.
8. The previous password no longer authenticates — **PASS**. Unchanged; Pass 1 evidence.
9. The request uses the established anti-forgery protection — **PASS**. Unchanged; Pass 1 evidence.

Review findings:
- **Finding 1 — FIXED.** New test; proven by M2.
- **Finding 2 — FIXED.** New test, proven by M7, and the DESIGN.md order updated.
- **Optional improvement 1 — FIXED.** The sync path throws on timeout. By construction only; no direct test, because the path isn't used.
- **Optional improvement 2 — NOT IMPLEMENTED**, as instructed.

### Scope check

The changes are limited to the review's required findings and the approved Optional improvement 1. No production code was changed. The only deviation is the Finding 2 test mechanism described above, which the user approved in the correction preview.

### Remaining issues

1. Exhausted or retried `SQLITE_BUSY` in `ChangePasswordOnceAsync` has no dedicated test (Optional improvement 2, intentionally not implemented). The `500` on exhausted retries is the recorded deferral (D7).
2. No test exercises the barrier's sync timeout path, because that path isn't used.
3. Unchanged from Pass 1:
   - `PasswordChangeRequiredPage` shows the connection message on `401` (for Slice 06).
   - The client `\p{Lu}`/`\p{Ll}` policy check is unchanged, as approved.
   - No manual browser check.

Pass 1 remaining issues 4 and 5 were resolved by Review 1: the cause was confirmed as `ConcurrencyFailure`, and the reviewer ran frontend mutations.

### Git state

- Working branch: `claude/auth-change-password-voluntarily`.
- Base: `master` at `2136d5f241189fe65e8ad9c9d17e91bd3572706e`.
- HEAD: `2136d5f241189fe65e8ad9c9d17e91bd3572706e` (no commits).
- The working tree contains only the Slice 05 changes (Pass 1 and Pass 2) and the untracked review record. There are no unrelated changes.
- No automatic commit, push or merge was performed.

### Handoff

Ready for review-slice.
