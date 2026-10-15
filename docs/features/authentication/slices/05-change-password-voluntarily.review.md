# Review record — Slice 05: Change a password voluntarily

## Review 1 - 2026-10-14 - CHANGES REQUIRED

- Base: `master` at `2136d5f241189fe65e8ad9c9d17e91bd3572706e`. HEAD: `2136d5f241189fe65e8ad9c9d17e91bd3572706e` (no commits; every change is uncommitted in the working tree).
- Reviewed: implementation record `05-change-password-voluntarily.implementation.md`, Pass 1 (2026-10-14, initial).
- Scope reviewed: Slice 05, plus the Slice 03 concurrency fix (`03-replace-temporary-password.review.md`, Optional improvement 1) and the `docs/DESIGN.md` update.

### Verdict

**CHANGES REQUIRED.**

The implementation is correct. Every acceptance criterion passes, and I reproduced the builds and tests independently. The Slice 03 fix is confirmed, including its root cause. 10 of 12 backend mutations and all 15 frontend mutations were caught.

Two small required findings remain:
- No test protects the confirmed rule that the new password is compared with the current one only after the current password is verified.
- The in-transaction `403` step is neither tested nor recorded in the `docs/DESIGN.md` order.

Both are contained, and neither changes runtime behavior.

### Findings

#### Required

**1. P3 — Verification gap — No test protects the D3 order (the unchanged-password comparison runs only after verification)**

- **Requirement:** `docs/DESIGN.md`, voluntary-change bullet: "The comparison with the current password happens only after the current password has been verified." This is decision D3.
- **Location:** `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`, `ChangePasswordOnceAsync`: the `PASSWORD_UNCHANGED` check comes after `CheckPasswordAsync`. The code is correct.
- **Evidence:** mutation M2 moved the `PASSWORD_UNCHANGED` check before `CheckPasswordAsync`, right after the lockout check. All 21 `PasswordChangeTests` still passed.
  - The comparison is between two submitted strings (`request.NewPassword` and `request.CurrentPassword`).
  - The only order test, `Wrong_current_password_is_reported_even_when_the_new_password_equals_the_real_current_one`, submits a wrong current password that differs from the new password, so it cannot detect a reordered string comparison.
  - It only guards against a different variant: comparing the new password with the stored hash.
- **Consequence if regressed:** a wrong current password submitted with an equal new password would get `PASSWORD_UNCHANGED` instead of `CURRENT_PASSWORD_INCORRECT`, and the failed attempt would not count toward the lockout. That contradicts D2, D3 and D4, and nothing would report it.
- **Smallest correction:** add one integration test that submits a wrong current password equal to the new password and its confirmation, for example `ChangePasswordAsync(client, WrongPassword, WrongPassword, WrongPassword)`. `WrongPassword` satisfies the policy. The test asserts `CURRENT_PASSWORD_INCORRECT` and a failed-access counter of 1. Confirm that it fails under M2.

**2. P3 — Defect (design record) and verification gap — The in-transaction `MustChangePassword` → `403` step is undocumented and untested**

- **Requirement:** `docs/DESIGN.md` must record the confirmed voluntary-change order exactly. Its in-transaction order is: `401` (missing or inactive user, or a different stamp) → `PASSWORD_CHANGE_LOCKED` → `CURRENT_PASSWORD_INCORRECT` → `PASSWORD_UNCHANGED`.
- **Location:** the implementation has an additional step between `401` and the lockout check: `if (user.MustChangePassword) → RollbackAsync → NotNormalSession`, which the controller maps to `Forbid()` (`403`). The confirmed order you gave for this review (point 3) includes the step; DESIGN.md does not.
- **Evidence:**
  - DESIGN.md mentions `403` only for a restricted session at the policy level ("restricted session `403`"). That is a different path, decided by the claim in the cookie.
  - Mutation M7 removed the in-transaction check. All 21 `PasswordChangeTests` still passed.
  - `Restricted_session_cannot_use_the_voluntary_change` is stopped by the `NormalSession` policy before the service runs, so it never reaches this branch.
  - The branch can be reached: a normal session whose user gets `MustChangePassword = true` without a stamp change. The deactivation test shows the same technique for `IsActive`.
- **Smallest correction:**
  - In DESIGN.md, add the `403` step to the in-transaction order after the `401` step. Use wording such as "a user who now must change the password returns `403`".
  - Add an integration test modeled on `User_deactivated_during_the_session_is_rejected_without_changes`. It writes `MustChangePassword = true` directly while the session stays valid, then asserts `403` with stamp, counter and password unchanged.

#### Optional improvements

1. **The barrier's sync path does not fail on timeout.** In `SerializableTransactionBarrier.TransactionStarting`, the result of `Arrive(...)?.Wait(WaitTimeout)` is ignored. On timeout, the transaction goes ahead instead of failing, which contradicts the class comment. Today only the async path runs, because `UnitOfWork.BeginTransactionAsync` is async, so there is no current impact. Fix: throw `TimeoutException` when `Wait` returns `false`.
2. **Retry path not covered.** Exhausted or retried `SQLITE_BUSY` in `ChangePasswordOnceAsync` has no dedicated test, including a retry after the failed-attempt counter was written but before it was committed. The implementer disclosed this (Remaining issue 3). Code inspection shows the pattern matches the established one: the whole attempt is retried, the tracked state is discarded, and nothing runs after a commit.

### Acceptance criteria

| # | Criterion | Status | Evidence | Limitation |
|---|---|---|---|---|
| 1 | A normal session can open and submit the form | PASS | `/lozinka` sits under `NormalSessionRoute` in `App.tsx`, and the home page links to it. Page tests render the real `App` with routing and auth context and fake only the axios adapter. The backend endpoint uses the `NormalSession` policy, and `Successful_change_requires_new_sign_in_with_new_password` returns `204`. | No manual browser check (not run by the implementer or by me). |
| 2 | Current password, new password and matching confirmation are required | PASS | The DTO has three `[Required]` fields. `Missing_field_is_rejected_without_changes` (3 cases) checks the backend. The page test covers required, policy and mismatch without a request being sent, and mutations F13 and F14 were caught. The mismatch case in `Invalid_new_password_is_rejected_without_changes` checks the server. | — |
| 3 | The current password is verified before the change | PASS | `CheckPasswordAsync` runs inside the transaction before any password write. Removing the counter write (M9) was caught by 6 tests. | Order relative to `PASSWORD_UNCHANGED` is untested (Finding 1). |
| 4 | The new password satisfies the policy | PASS | Identity `PasswordValidators` run before the transaction. Two policy cases return `PASSWORD_POLICY_VIOLATION` with the Serbian message. `AddPasswordAsync` validates again. | — |
| 5 | A wrong current password, policy violation or mismatch leaves the password unchanged | PASS | `AssertNothingWrittenAsync` checks that the stamp, counter and `LockoutEnd` are unchanged, the session still works and the old password still signs in. Only a wrong current password commits, and it writes the counter only (D4). Mutation M4, which made `PASSWORD_UNCHANGED` write, was caught. | — |
| 6 | Success revokes every session, including the initiating one | PASS | `RemovePasswordAsync` and `AddPasswordAsync` rotate the stamp. `Successful_change_revokes_every_existing_session_including_a_replayed_initiating_cookie` checks the other session, the initiating client and a raw replay of the initiating cookie. | — |
| 7 | After success, protected content needs a new sign-in | PASS | Backend: `/api/auth/session` and `/api/application/access` return `401` after the change. Removing the cookie clearing (M12) was caught. Frontend: the `204` test shows the login page, clears query data, and caught mutations F8 and F12. | — |
| 8 | The previous password no longer authenticates | PASS | The success test and both concurrency tests: the old password returns `401`, the new one `200`. | — |
| 9 | The request uses the established anti-forgery protection | PASS | `[ValidateAntiForgeryToken]` is on the endpoint, and `Change_requires_antiforgery_token` returns `400` with nothing written. Frontend: the header and token order are asserted in `authentication.test.ts`, and the page test asserts the header, catching mutation F9. | — |

Additional conditions you asked me to check:

1. **Slice 03 fix — PASS (independently confirmed).** In the copy, I removed only `unitOfWork.DiscardFailedAttempt()` from `ReplaceTemporaryPasswordOnceAsync`.
   - `MandatoryPasswordChangeTests.Concurrent_changes_of_the_same_user_succeed_once_and_forbid_the_other` failed with `Expected: [NoContent, Forbidden]` / `Actual: [NoContent, InternalServerError]`.
   - The loser's response body was `System.InvalidOperationException: Temporary password replacement failed with Identity error codes: ConcurrencyFailure`, thrown by `EnsureSucceeded` from `RemovePasswordAsync` (line 165).
   - Logs showed the underlying `DbUpdateConcurrencyException: The database operation was expected to affect 1 row(s), but actually affected 0 row(s)`, and exactly one "replaced the temporary password" success.
   - The cause is therefore an Identity `ConcurrencyFailure` on a stale tracked entity, as the implementer inferred.
   - The file was restored and is byte-identical to the working tree (`cmp`).
2. **Test barrier — PASS for the async path that is used.**
   - One-shot: `Arrive` returns `null` once `release.Task.IsCompleted`, so a retried transaction never waits.
   - It cannot release without N arrivals: an attempt that arrives waits until release, so it cannot retry and arrive a second time.
   - The test asserts `Released`, which is true only when the arrival count reached the armed count.
   - Timeout: arming for 3 participants with 2 requests failed the voluntary concurrency test after about 10 s (`Assert.True() Failure`, 16 s total) instead of hanging. The async `WaitAsync` throws `TimeoutException`, which is not treated as busy, so there is no retry.
   - The sync path is weaker (Optional improvement 1).
3. **Order in the transaction — PASS, with Finding 1 and Finding 2.** The code order is user/active/stamp `401` → `MustChangePassword` `403` → `IsLockedOutAsync` `PASSWORD_CHANGE_LOCKED` (rollback, no password check, no counter write) → `CheckPasswordAsync` → `PASSWORD_UNCHANGED`. The new-versus-current comparison is reached only after `CheckPasswordAsync` succeeds. Tests catch removing the lockout pre-check (M3), the `IsActive` check (M5) and the stamp check (M6). Reordering D3 (M2) and removing the `403` step (M7) were not caught.
4. **Writes — PASS.**
   - Only the wrong-password branch commits (`AccessFailedAsync` + `CommitAsync`). Every other in-transaction rejection rolls back, and pre-transaction rejections run no write.
   - `failure` is computed from `IsLockedOutAsync` before `CommitAsync`.
   - Nothing runs after a commit inside an attempt: the commit is followed directly by `return`, and `SignOutAsync` and logging run outside the retry policy.
5. **Lockout — PASS.** Lockout uses the same `UserManager` and the same global Identity lockout options (5 attempts, 15 minutes) as `CheckPasswordSignInAsync(lockoutOnFailure: true)`.
   - `Failed_sign_ins_and_failed_changes_share_one_lockout_counter`: 4 sign-in failures plus 1 change failure lock the account.
   - In the lockout test, both a correct and a wrong current password get `PASSWORD_CHANGE_LOCKED`, and the counter, `LockoutEnd` and stamp stay unchanged.
   - While locked, the session and the access check still work, and sign-in returns `SIGN_IN_FAILED`.
   - Treating the attempt that reaches the lockout as `CURRENT_PASSWORD_INCORRECT` (M3b) was caught by 2 tests.
6. **Concurrent voluntary changes — PASS.** The result is {`204`, `401`}, `Released` is true, there is one success log, `SessionNotRecognized` is logged, the counter is 0, the old password returns `401` and the new one `200`.
   - Mutation M6 removed the stored-versus-session stamp comparison. The test then failed, because the loser re-verified against the new hash, got `400` and was counted.
   - So the `401` comes from the in-transaction stamp check, not from the cookie validator.
   - Removing the voluntary fresh read (M8) was also caught.
7. **DTO redaction and logs — PASS.**
   - `PasswordChangeRequestDto.PrintMembers` prints `***` for all three fields.
   - `Logs_record_outcomes_without_submitted_passwords` has positive controls for the success, `CurrentPasswordIncorrect` and `ConfirmationMismatch` log lines. It checks Trace-level logs for every submitted value: `Trenutna1!`, `Pogresna9?`, `Odbijena5$`, `Odbijena6$` and `NovaLozinka7#`.
   - Removing `PrintMembers` (M11) failed the test, which shows that the framework really writes the DTO into the captured logs and that the redaction is what keeps the values out.
8. **Frontend tests — PASS.**
   - The page tests replace `api.defaults.adapter`. They do not mock `changePassword`, the auth context or the routes.
   - All 15 mutations were caught:
     - **F1–F3:** 401 branch removed, wrong notice, no session clearing.
     - **F4–F6:** the `CURRENT_PASSWORD_INCORRECT` and `PASSWORD_UNCHANGED` field mapping swapped, and the incorrect password shown as an alert.
     - **F7:** submit button not disabled.
     - **F8:** success without clearing.
     - **F9:** CSRF header renamed.
     - **F10:** server message ignored.
     - **F11:** login notice not read.
     - **F12:** clearing moved outside the transition.
     - **F13–F14:** confirmation and policy checks removed.
     - **F15:** current password dropped from the body.
9. **`PasswordChangeRequiredPage` — PASS.** The diff only replaces the local `policyMessage` and `satisfiesPasswordPolicy` with an import from `utils/passwordPolicy.ts`. The text and regexes are identical and aliased to the same name. The 401 handling and everything else are unchanged. The `passwordChanged` notice in `LoginPage.tsx` is unchanged; the new `notice` block is added next to it.
10. **`docs/DESIGN.md` — PASS except Finding 2.**
    - Codes and Serbian messages match the controller constants character for character: `PASSWORD_CHANGE_LOCKED`, `CURRENT_PASSWORD_INCORRECT` and `PASSWORD_UNCHANGED`, plus the reused `PASSWORD_CONFIRMATION_MISMATCH` and `PASSWORD_POLICY_VIOLATION`.
    - The pre-transaction order and the lockout rule match. That rule covers the reaching attempt, a correct password while locked, no counter increase, sessions staying valid, and the uniform `SIGN_IN_FAILED`.
    - The concurrency rule and the frontend bullet, with both login notices, match.
    - Line 69 extends the `500` deferral to `POST /api/auth/password-change`.
    - Missing: the in-transaction `403` step.

### Tests and verification

**What the tests prove:** through real HTTP against a real SQLite database, the tests prove the endpoint contract (status, code and message), the persisted state after each rejection (stamp, counter, `LockoutEnd`, password), revocation of every session including a cookie replay, the shared lockout counter, the concurrency outcome under a barrier that forces both requests past the pre-transaction checks, and log redaction. The frontend tests prove the real page, API module, auth context and routing against a fake transport. The mutation results above show which assertions actually protect the behavior.

**What they do not prove:**
- The D3 order for the string comparison (Finding 1).
- The in-transaction `403` (Finding 2).
- `SQLITE_BUSY` retries and exhaustion on the new endpoint (Optional improvement 2).
- Behavior in a real browser.

**Independently reproduced** (scratch copy of the working tree):

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln` | PASS 84/84 |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS (exit 0) |
| Slice 03 red run (fix removed) | FAIL as expected; cause confirmed as Identity `ConcurrencyFailure` |
| Backend mutations M2–M12 (12 runs, `PasswordChangeTests`) | 10 caught; M2 and M7 not caught |
| Barrier timeout probe (3 participants armed) | Fails in about 10 s, no hang |
| `npm run lint` | PASS (exit 0) |
| `npm test` | PASS 38/38 in 4 files |
| `npm run build` (includes `check:api` against the OpenAPI document from the copy's `dotnet build`) | PASS, so the committed generated schema is up to date |
| Frontend mutations F1–F15 (`PasswordChangePage.test.tsx`) | 15/15 caught |

**Implementer-reported, not reproduced:**
- `npm run generate:api`: not run, because it would overwrite the generated file. `check:api` passing makes it unnecessary.
- The 3 back-to-back repeat runs of the concurrency tests. Each concurrency test passed in my full run, and the voluntary one was run again in several mutation runs.
- The isolated BEGIN-mode probe.

**Required checks not run by anyone:** the manual browser check. The component tests and HTTP integration tests are enough evidence for the criteria.

**Where checks ran:**
- All builds, tests and mutations ran in a copy of the working tree under the session scratchpad (`…/scratchpad/tm`), made with `robocopy` without `.git`, `bin`, `obj`, `wwwroot`, `openapi` and `Logs`. `node_modules` was then copied in full.
- In the copy only, `ListLoggerProvider` was changed to append exception messages so the loser's cause could be read. It stayed changed for the later mutation runs. It only adds exception text and affects no assertion outcome; the 84/84 baseline ran before the change.
- Every mutated file was restored and compared (`cmp` and `diff -rq`) with the working tree.

**Artifacts created or overwritten:**
- In the copy: `bin/`, `obj/`, `openapi/TransportManager.Api.json`, backend `wwwroot/`, the vitest/vite cache in the copied `node_modules`, and `scratchpad/diag.txt`.
- Temporary SQLite test databases (`transport-manager-auth-tests-*.db`) in the system temp directory, deleted by the factory. None remain.
- The older `transport-manager-tests-*.db` files in the system temp directory date from 2026-09-30 and 2026-10-01 and are not from this review.
- In the real working tree, only read-only commands ran (`git status`, `git diff`, `git log`, `git branch`, file reads). `git status --porcelain` gave the same hash before and after verification. The only file written there is this review record.

**Cleanup:** the scratch copy and helper scripts are deleted after this record is written (see the handoff message).

### Scope assessment

The change stays within Slice 05, the approved Slice 03 fix and the DESIGN.md record.

Necessary supporting work:
- Moving the password-policy helper to `src/utils/` (now used by two pages, per AGENTS.md §23).
- `routes/loginNotices.ts` for the confirmed `401` notice (D6).
- The `.page-link` style.
- The test barrier and the factory hook.

Not scope creep: the generated schema diff contains only the new endpoint and DTO. There are no unrelated changes. The `503` mapping, the client-side `\p{Lu}`/`\p{Ll}` check, Slice 06 session handling, and admin reset or recovery are correctly left out.

### Completion-report assessment

**Accurate:**
- The changed-file list matches `git status` exactly: 15 modified files plus the untracked files, and `src/utils/` contains only `passwordPolicy.ts`.
- Test counts are accurate: 21 `PasswordChangeTests`, 84 backend tests, 10 page tests, 38 frontend tests.
- The red-run output, the build, test, lint and format results, the scope list and the Git state are accurate.
- The base is `master` at `2136d5f`, which matches the repository.

**Overstated:**
- "Waits 10 s at most, then throws" is true only for the async path; the sync path proceeds silently (Optional improvement 1).
- The acceptance-criteria and D2/D3 evidence present `Wrong_current_password_is_reported_even_when_the_new_password_equals_the_real_current_one` as covering the order. It does not protect the D3 order of the implemented string comparison (Finding 1).

**Incomplete:** the report does not mention that the in-transaction `403` branch is untested, and that it is missing from the DESIGN.md order (Finding 2).

**Resolved by this review:**
- Remaining issue 4: the loser's cause is now confirmed as `ConcurrencyFailure`.
- Remaining issue 5: the frontend mutations were run, and all 15 were caught.

### Handoff

**Return to implementation** with exactly these corrections:

1. Add a `PasswordChangeTests` case: wrong current password equal to the new password and its confirmation → `CURRENT_PASSWORD_INCORRECT`, counter 1. Show that it fails when the `PASSWORD_UNCHANGED` check is moved before `CheckPasswordAsync`.
2. Add a `PasswordChangeTests` case: `MustChangePassword = true` written directly while the normal session stays valid → `403`, with stamp, counter and password unchanged. Show that it fails when the in-transaction check is removed.
3. Add the in-transaction `403` step to the voluntary-change order in `docs/DESIGN.md`, between the `401` step and `PASSWORD_CHANGE_LOCKED`.

Optional improvement 1 (the barrier's sync-path timeout) can be fixed in the same pass. No other changes are required. Do not stage, commit, merge or push until a follow-up review accepts the slice.

## Review 2 - 2026-10-14 - ACCEPT

- Base: `master` at `2136d5f241189fe65e8ad9c9d17e91bd3572706e`. HEAD: `2136d5f241189fe65e8ad9c9d17e91bd3572706e` (no commits; every change is uncommitted in the working tree).
- Reviewed: implementation record `05-change-password-voluntarily.implementation.md`, Pass 2 (2026-10-14, correction), on top of the Pass 1 state that Review 1 assessed.
- Scope reviewed: the Review 1 corrections (Findings 1 and 2, Optional improvement 1), the `docs/DESIGN.md` change, and whether anything outside the correction scope changed after Review 1.

### Verdict

**ACCEPT.**

Both required findings from Review 1 are fixed and proven:
- I re-ran mutation M2 and mutation M7 independently. Each is now caught by exactly one new test, with the failure the implementer reported.
- The `docs/DESIGN.md` voluntary-change order now includes the in-transaction `403` step. The rest of the DESIGN.md change is the text Review 1 checked.
- The barrier's sync path throws on timeout, which I confirmed with a direct probe.
- No production code, frontend file or other test file changed after Review 1.

The full backend and frontend verification passes. No required findings remain.

### Findings

#### Required

None.

#### Optional improvements

1. **Retry path still not covered (carried over from Review 1, Optional improvement 2).** Exhausted or retried `SQLITE_BUSY` in `ChangePasswordOnceAsync` has no dedicated test. It was intentionally not implemented, and the implementer disclosed it (Pass 2, Remaining issue 1). My Review 1 assessment still applies: the code matches the established retry pattern. The `500` on exhausted retries is the recorded deferral (D7).

### Acceptance criteria

All criteria keep the Review 1 evidence. Production code is unchanged since Review 1 (see "Correction scope" below), and every criterion was re-run in the 86/86 and 38/38 runs.

| # | Criterion | Status | Evidence | Limitation |
|---|---|---|---|---|
| 1 | A normal session can open and submit the form | PASS | Review 1 evidence; re-run | No manual browser check |
| 2 | Current password, new password and matching confirmation are required | PASS | Review 1 evidence; re-run | — |
| 3 | The current password is verified before the change | PASS | Review 1 evidence. `Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect` also protects the D3 order: it fails under M2. | — (the Review 1 limitation is resolved) |
| 4 | The new password satisfies the policy | PASS | Review 1 evidence; re-run | — |
| 5 | A wrong current password, policy violation or mismatch leaves the password unchanged | PASS | Review 1 evidence, plus the new D3 test: stamp unchanged, counter 1 (D4), `LockoutEnd` null, session valid, old password signs in | — |
| 6 | Success revokes every session, including the initiating one | PASS | Review 1 evidence; re-run | — |
| 7 | After success, protected content needs a new sign-in | PASS | Review 1 evidence; re-run | — |
| 8 | The previous password no longer authenticates | PASS | Review 1 evidence; re-run | — |
| 9 | The request uses the established anti-forgery protection | PASS | Review 1 evidence; re-run | — |

Points you asked me to check:

1. **Findings 1 and 2 fixed — PASS (independently confirmed).** In the scratch copy, a script applied each mutation to `AuthenticationService.cs`, ran all 23 `PasswordChangeTests`, then restored the file.
   - **M2:** I moved the `PASSWORD_UNCHANGED` block from after `CheckPasswordAsync` to directly before it, which is after the lockout check, as in Review 1. Result: 1 of 23 failed, `Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect`, with `Expected: "CURRENT_PASSWORD_INCORRECT"` / `Actual: "PASSWORD_UNCHANGED"`.
   - **M7:** I removed the in-transaction `if (user.MustChangePassword) … NotNormalSession` block. Result: 1 of 23 failed, `User_required_to_change_password_during_the_request_is_forbidden_without_changes`, with `Expected: Forbidden` / `Actual: NoContent`. `Actual: NoContent` also proves that the request passed the `NormalSession` policy and reached the service branch. So the test exercises the in-transaction step, not the policy-level `403`.
   - After each run, the file was restored and `cmp` confirmed it is byte-identical to both the copy's original and the working tree.
   - **The Finding 2 test mechanism is sound, and it is not a timing race:**
     - The external connection takes the write lock with `BEGIN IMMEDIATE` (`Default Timeout=0`) before the request is sent.
     - The barrier (armed for 1) only signals that the request has reached `TransactionStartingAsync`, which is after authorization and after the pre-transaction checks.
     - The application's `BEGIN IMMEDIATE` cannot succeed until the test's `UPDATE … ; COMMIT;` releases the lock. So the fresh `FindByIdAsync` inside the transaction must see `MustChangePassword = 1`.
     - If the app's `BEGIN` gets `SQLITE_BUSY` before the commit, the whole attempt is retried, and the released one-shot barrier no longer waits.
     - The implementer was right that a flag written before the request would be stopped at the policy and could not catch M7. The approved deviation from the test shape that Review 1 suggested is justified.
   - Assertions after the response: `MustChangePassword` true (only the test's write), stamp unchanged, counter 0, `LockoutEnd` null, current password valid, new password invalid.
   - Stability: this test and both concurrency tests passed in 5 of 5 consecutive runs (`--no-build`), plus in the full run.
2. **DESIGN.md — PASS.**
   - The diff against the base touches only line 69 (the D7 deferral) and adds four bullets after the mandatory-change bullet. This is the shape Review 1 checked.
   - The voluntary-change bullet now reads: "… a stored security stamp that differs from the session's stamp returns `401`; a user who now must change the password returns `403`; `PASSWORD_CHANGE_LOCKED` — …". This matches the implementation order: user/active/stamp `401` → `MustChangePassword` `403` → `IsLockedOutAsync` → `CheckPasswordAsync` → `PASSWORD_UNCHANGED`.
   - The surrounding text, codes and Serbian messages are as Review 1 checked them: the controller is unchanged since Review 1, and the messages match the test constants.
   - Limitation: the Review 1 scratch copy no longer exists, so I could not diff the file byte for byte against the Review 1 version. This conclusion rests on reading the full base diff, which shows no edits beyond the bullets Review 1 described plus the `403` clause.
3. **Barrier sync path — PASS (independently confirmed).**
   - `TransactionStarting` now throws `TimeoutException(TimeoutMessage)` when `wait.Wait(WaitTimeout)` returns `false`.
   - The async path catches the `WaitAsync` timeout and rethrows it with the same message. Its timing and its one-shot and release semantics are unchanged.
   - Probe in the copy: a throwaway test armed the barrier for 2 and called the synchronous `db.Database.BeginTransaction(IsolationLevel.Serializable)`.
     - With the fix, the call threw `TimeoutException` with the expected message after 9–15 s, and `Released` stayed false. It passed in 11 s.
     - With the Pass 1 sync line restored (`wait?.Wait(WaitTimeout);`), the same probe failed with `Assert.Throws() Failure: No exception was thrown`. So the probe really distinguishes the fix.
   - The probe file was deleted and the barrier restored (`cmp`-identical to the working tree) before the remaining runs.
4. **Nothing outside the correction scope changed since Review 1 — PASS, with the limitation below.**
   - `git status` shows the same 15 modified and 10 untracked paths that Review 1 accepted. `git diff --stat` shows the same 15 modified files.
   - Modification times compared with the Review 1 record (20:23:03): only five paths are newer:
     - `PasswordChangeTests.cs` (20:33:49)
     - `SerializableTransactionBarrier.cs` (20:34:01)
     - `docs/DESIGN.md` (20:34:04)
     - `AuthenticationService.cs` (20:34:54)
     - the implementation record (20:37:06)
   - Every other backend, frontend and test file was last written between 17:59 and 18:54, before Review 1.
   - `AuthenticationService.cs` was rewritten by the implementer's mutation script. Its SHA-256 is `468A639D…8940581B`, which matches the before-mutation hash in the implementation record. Its full diff against the base matches the code Review 1 described: the Slice 03 `DiscardFailedAttempt()` fix, `ChangePasswordAsync` and `ChangePasswordOnceAsync` in the reviewed order, and `RejectVoluntaryPasswordChange`.
   - The frontend build bundle hash `index-D6W-cMju.js` is identical to the one reported for Pass 1 and Pass 2, which supports that the frontend is unchanged.
   - In `PasswordChangeTests.cs`, the only additions are the two tests, the helpers `ExecuteAsync` and `WaitUntilAsync`, and `using Microsoft.Data.Sqlite`. The test count went from 21 to 23, and the other 21 tests match the ones Review 1 assessed.
   - Limitation: no byte-level snapshot of the Review 1 tree survives. The conclusion rests on modification times, the hash match and content inspection, not on a direct diff.

### Tests and verification

**What the new tests prove:**
- A wrong current password is reported as `CURRENT_PASSWORD_INCORRECT` and counted even when it equals the new password, so the unchanged comparison cannot run before verification (D2, D3, D4).
- A user whose `MustChangePassword` flag is set after authorization but before the transaction reads the user gets `403`, and nothing is written.

**What the tests still do not prove:**
- `SQLITE_BUSY` retries and exhaustion on the new endpoint (Optional improvement 1).
- Behavior in a real browser.
- The barrier's sync path has no permanent test; this review's probe covered it once.

**Independently reproduced** (scratch copy of the working tree):

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln` | PASS 86/86 |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS (exit 0) |
| M2, all `PasswordChangeTests` | 1/23 failed, the new D3 test (caught) |
| M7, all `PasswordChangeTests` | 1/23 failed, the new `403` test (caught) |
| Barrier sync-timeout probe, with and without the fix | Throws `TimeoutException` after about 10 s with the fix; nothing thrown without it |
| New `403` test and both concurrency tests, 5 repeats | 5/5 PASS (3/3 each time) |
| `npm run lint` | PASS (exit 0) |
| `npm test` | PASS 38/38 in 4 files |
| `npm run build` (includes `check:api` against the copy's freshly built OpenAPI document) | PASS; bundle `index-D6W-cMju.js` |

**Implementer-reported, not reproduced:** the implementer's own mutation runs, which I re-ran myself as above. `npm run generate:api` was not repeated by anyone in Pass 2; `check:api` passing makes it unnecessary.

**Required checks not run by anyone:** the manual browser check. Review 1 already judged the component and HTTP integration tests sufficient, and Pass 2 changed no user-facing code.

**Where checks ran:**
- All builds, tests, mutations and probes ran in a copy of the working tree under this session's scratchpad (`…/scratchpad/tm`). It was made with `robocopy`, excluding `.git`, `bin`, `obj`, `node_modules`, `wwwroot`, `openapi`, `Logs` and `.vs`, and frontend `node_modules` was copied in afterwards.
- `diff -rq` showed the copy identical to the working tree. The one exception was `TransportManager-be/.claude/settings.local.json`, a local tool-permission file that is not part of the slice and not shown by `git status`.

**Artifacts created or overwritten:**
- In the copy: `bin/`, `obj/`, `openapi/TransportManager.Api.json`, backend `wwwroot/`, the vitest/vite cache in the copied `node_modules`, and the helper files `mut.py`, `orig.cs` and `barrier.orig` in the scratchpad.
- Temporary SQLite test databases in the system temp directory, deleted by the factory. A check afterwards found no `transport-manager-auth-tests-*` file left.
- In the real working tree, only read-only commands ran (`git status`, `git diff`, `git log`, `git rev-parse`, `Get-FileHash`, file reads). `git status --porcelain` lists the same 25 entries before and after verification. The only file written there is this review record.

**Cleanup:** the scratch copy and the helper files are deleted after this record is written (see the handoff message).

### Scope assessment

Pass 2 stayed within the correction scope Review 1 set:
- two tests and two private test helpers;
- the barrier sync-path fix (Optional improvement 1, approved by the user);
- the one-clause `docs/DESIGN.md` addition;
- the implementation record.

No production code changed, and Optional improvement 2 was correctly not implemented. The slice as a whole remains within Slice 05, the approved Slice 03 fix and the DESIGN.md record, as Review 1 assessed.

### Completion-report assessment

**Accurate:**
- The changed-file list and the "unchanged in this pass" list match the timestamps and the content.
- The M2 and M7 descriptions and failure messages match my reproduction exactly.
- The `AuthenticationService.cs` SHA-256, the 86/86, 38/38, build, lint and format results, and the bundle hash are all accurate.
- The explanation for the deviation in the Finding 2 test is correct, and the M7 result supports it.
- The Git state is accurate.

**Qualified:**
- "Optional improvement 1 — FIXED. By construction only; no direct test." This was accurate as reported, and this review's probe has now confirmed it at runtime.

**Contradicted or overstated:** none found.

### Handoff

**Ready to accept and proceed.**

Commit proposal (do not stage, commit, merge or push automatically; the user performs these actions). Paths are relative to the repository root `c:\Projekti\TransportManager`.

Include:
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/PasswordChangeRequestDto.cs`
- `TransportManager-be/TransportManager.Api/Services/Models/PasswordChangeResult.cs`
- `Tests/TransportManager.Api.Tests/Controllers/MandatoryPasswordChangeTests.cs`
- `Tests/TransportManager.Api.Tests/Controllers/PasswordChangeTests.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/SerializableTransactionBarrier.cs`
- `TransportManager-fe/src/App.tsx`
- `TransportManager-fe/src/api/authentication.ts`
- `TransportManager-fe/src/api/authentication.test.ts`
- `TransportManager-fe/src/api/generated/api-schema.d.ts`
- `TransportManager-fe/src/pages/LoginPage.tsx`
- `TransportManager-fe/src/pages/PasswordChangePage.tsx`
- `TransportManager-fe/src/pages/PasswordChangePage.test.tsx`
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`
- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`
- `TransportManager-fe/src/routes/loginNotices.ts`
- `TransportManager-fe/src/styles/main.scss`
- `TransportManager-fe/src/utils/passwordPolicy.ts`
- `docs/DESIGN.md`
- `docs/features/authentication/slices/05-change-password-voluntarily.implementation.md`
- `docs/features/authentication/slices/05-change-password-voluntarily.review.md`

Exclude:
- Ignored build and runtime artifacts: `bin/`, `obj/`, `TransportManager-be/TransportManager.Api/openapi/`, backend `wwwroot/`, `Logs/`.
- `TransportManager-be/.claude/settings.local.json`: a local tool-permission file, not part of the slice. `git status` does not show it, so it needs no action.
- No unrelated user changes or items of unknown origin are present.

Suggested commit message:

```
feat(auth): change password voluntarily and revoke all sessions

Add POST /api/auth/password-change for normal sessions and the /lozinka
form. The current password is verified inside a serializable transaction
on fresh user data; a wrong current password counts toward the shared
Identity lockout. Success rotates the security stamp, revoking every
session including the initiating one, and the client returns to sign-in.

Also fix the Slice 03 mandatory change so a concurrent duplicate
submission returns 403 instead of 500, and record the confirmed
decisions in docs/DESIGN.md.
```
