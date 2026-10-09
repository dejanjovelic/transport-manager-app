# Review record — Slice 03: Replace a temporary password

## Review 1 - 2026-10-08 - ACCEPT

- Base commit reviewed: `3125c2636c91309f46c8fa76899c894e1d2876ee` (`master`, as reported by the implementation record).
- HEAD reviewed: `07ec24da895a24e7ff226f0e02cc6e8beece3eb4` on `codex/auth-replace-temporary-password` (one documentation commit, `docs: require secret redaction in DTO string output`, on top of the base; it adds only the AGENTS.md DTO-redaction rule).
- Slice changes reviewed: uncommitted working tree (`git diff 3125c26` / `git diff HEAD` plus untracked files).
- Implementation-record pass reviewed: Pass 2 (implementation) together with Pass 3 (documentation only).

### Verdict

**ACCEPT.** Every acceptance criterion has adequate implementation and test evidence. Backend tests (52/52), the backend build, frontend lint, frontend tests (14/14) and the frontend build, including `check:api`, were reproduced independently in an isolated copy. Targeted mutations showed that the tests detect the loss of stamp validation, the loss of the no-renewal override, the loss of the test log routing and the loss of the DTO redaction. The remaining items are optional improvements and inaccuracies in the completion report. None of them is blocking. The HTTP `500` on exhausted `SQLITE_BUSY` retries is an intentional deferral, recorded in `docs/DESIGN.md`, and is not a finding.

### Findings

Required findings: **None.**

Review-state limitations (not implementation defects):

1. **P3 Review-state limitation: the working tree contains items that cannot be attributed to the slice.**
   - `AGENTS.md` has about 117 uncommitted added lines (SQLite contention rules, sections 36–41). It did not appear as modified in the session-start Git snapshot. `CLAUDE.md` is untracked. The implementation record does not list either file and they are not slice behavior. They are probably user documentation work. Keep them out of the slice commit unless the user says otherwise.
   - Branch HEAD is `07ec24d`, not `3125c26` as Passes 2 and 3 state. The extra commit is the user-approved decision-7 rule in `AGENTS.md`. It contains no slice code.

Optional improvements:

1. **Optional improvement: the in-transaction recheck does not re-read the user.** In `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`, `ReplaceTemporaryPasswordOnceAsync` calls `userManager.FindByIdAsync(userId)`. On the first attempt this returns the entity that the security-stamp validator and `GetUserAsync` already tracked (EF `FindAsync` serves tracked entities without a query), so the `MustChangePassword` recheck runs against pre-transaction state. Two concurrent submissions from restricted sessions of the same user are still safe: Identity's `ConcurrencyStamp` check makes the second `RemovePasswordAsync` fail, `EnsureSucceeded` throws, and that request returns `500` with nothing committed. It is not the intended `403`/clean outcome. The implementation record's description "reload user" is inaccurate for the first attempt. The smallest change, if wanted, is to clear tracking or reload the entity after `BeginTransactionAsync`.
2. **Optional improvement: the client policy check is broader than the server policy.** `satisfiesPasswordPolicy` in `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx` uses `\p{Lu}`/`\p{Ll}`. Identity's `PasswordValidator` accepts only ASCII `A–Z`/`a–z` for the upper- and lower-case requirements. A password whose only upper-case letter is, for example, `Š` passes the client check, and the server then rejects it with the correct `PASSWORD_POLICY_VIOLATION` message, which the form displays. The behavior stays correct because the server is authoritative. Only the client hint is inaccurate.
3. **Optional improvement: the Slice 02 log assertion has no positive control.** `AuthenticationControllerTests.All_external_failures_are_identical_and_logs_contain_no_submitted_credentials` asserts only absence. A mutation (below) showed that it passed vacuously before the factory change. It inspects real output now (it fails when redaction is removed), but if the log routing regresses, only the Slice 03 test, through its `Assert.Contains("replaced the temporary password", ...)`, would catch it.
4. **Optional improvement: stamp validation in tests depends on the wall clock.** `SecurityStampValidator` uses the system clock, while `IssuedUtc` comes from the factory's `MutableTimeProvider`, which is fixed at 2026-10-01 08:00 UTC. Validation runs only because the wall clock is later than that instant. The failure mode is loud (tests would fail, not pass), so this is fragility, not a false positive. Wiring the test `TimeProvider` into `SecurityStampValidatorOptions` would remove the coupling.
5. **Optional note for Slice 06:** on success, `SecurityStampValidator.SecurityStampVerified` rewrites `context.Properties.IssuedUtc` to "now" (non-sliding branch) before the override sets `ShouldRenew = false`. The cookie is not reissued, so the persisted ticket keeps its original issue and expiry times. Within the request, however, `AuthenticateResult.Properties.IssuedUtc` is the validation time while `ExpiresUtc` is unchanged. No current code reads either value. Slice 06 should derive remaining lifetime from `ExpiresUtc`, not `IssuedUtc`.

### Acceptance criteria

1. **A user in a restricted session is directed to the mandatory password-change experience — PASS.**
   - Implementation: unchanged `NormalSessionRoute` redirects a restricted session to `/promena-lozinke`. `PasswordChangeRequiredPage` now renders the form.
   - Tests: the existing Slice 02 routing test, plus the new "asks only for the new password…" render test.
2. **The restricted user cannot access business data or any other function except the change and logout — PASS.**
   - Implementation: the fallback policy (normal session) is unchanged. The new endpoint uses the explicit `RestrictedSession` policy, and the claim is re-derived from the DB on every request by the restored stamp validator.
   - Tests: `403` on `/api/application/access` for restricted sessions (Slice 02 test, `Successful_change…`, `AssertUnchangedAsync`).
   - Limitation: logout itself belongs to Slice 04 and does not exist yet. The criterion is a restriction, and the restriction is satisfied.
3. **New password + confirmation only, no temporary password — PASS.**
   - Implementation: the DTO has exactly `NewPassword` and `ConfirmNewPassword`. The form has exactly two inputs.
   - Tests: the component test checks for two inputs and no temporary/current field. The API test checks that the request body has only the two fields.
4. **Same password policy as temporary passwords — PASS.**
   - Implementation: the service runs `userManager.PasswordValidators`, which use the same `IdentityOptions.Password` configuration used by bootstrap. `AddPasswordAsync` validates again.
   - Tests: policy theory cases `slaba` and `bezcifre!A` return `PASSWORD_POLICY_VIOLATION`.
5. **Invalid or mismatched values leave the password and restriction unchanged — PASS.**
   - Implementation: all validation happens before the transaction.
   - Tests: the rejection theory (mismatch, two policy cases, reuse), the missing-field test and the missing-anti-forgery test each assert an unchanged `SecurityStamp`, `MustChangePassword = true`, a still-restricted session, and that the temporary password still signs in from a fresh client.
6. **Success removes the requirement — PASS.**
   - Implementation: `MustChangePassword = false` is committed in the same transaction as the password replacement.
   - Tests: `Successful_change…` asserts the persisted flag is false and the new session has `requiresPasswordChange = false`.
7. **Success revokes every session, including the submitting one — PASS.**
   - Implementation: `RemovePasswordAsync` and `AddPasswordAsync` rotate the security stamp. `OnValidatePrincipal` now calls `SecurityStampValidator.ValidatePrincipalAsync`, and `ValidationInterval = TimeSpan.Zero`. The service also calls `SignOutAsync`, which clears the cookie on the `204` response.
   - Tests: `Successful_change_revokes_every_existing_session_including_a_replayed_initiating_cookie` covers a second independent session, the initiating client, and a raw replay of the initiating cookie through a client that does not handle cookies. All three return `401`.
   - Mutation M2: without the validator call, only this test fails. The success test alone would not catch the regression because the initiating client's cookie is already cleared.
8. **The user must sign in again and gets a normal session with the new password — PASS.**
   - Tests: the backend success test returns `401` on `/api/auth/session` after the change, then the new sign-in returns `200`, `requiresPasswordChange = false`, and private access `204`. The frontend success test shows navigation to `Prijava` with the success notice, and `clearRevokedSession` clears auth state and query data.
9. **The former temporary password no longer authenticates — PASS.**
   - Tests: the success test signs in with the temporary password after the change and gets `401`. Reuse of the temporary password as the new password is rejected (`PASSWORD_REUSED`).
10. **The established anti-forgery protection is used — PASS.**
    - Implementation: `[ValidateAntiForgeryToken]` with the `X-CSRF-TOKEN` header. The frontend fetches a fresh token before posting.
    - Tests: `Change_requires_antiforgery_token` returns `400` with no state change. The frontend API test checks that the header carries the fetched token.

### Tests and verification

What the tests prove:
- The full backend flow runs against real SQLite and the real auth and cookie pipeline: restriction, rejection without side effects, persisted flag, stamp rotation through revocation, cookie clearing, the old password failing, and the new normal session.
- Revocation of independent sessions and of a replayed cookie.
- No cookie reissue on a valid stamp check. `Ticket_expires_after_thirty_minutes_without_sliding_renewal` asserts that no auth `Set-Cookie` header is sent at T+20 min and that the session is rejected at T+31 min.
- Credentials are absent from captured logs at Trace level, now with a positive control in the Slice 03 test.

Mutation checks (independently run, isolated copy only):

| Mutation | Result |
|---|---|
| M1 — remove `context.ShouldRenew = false` | 13 tests fail, including `Ticket_expires_after_thirty_minutes_without_sliding_renewal` and both `Sign_in_establishes_restricted_or_normal_session` cases. The no-reissue rule is enforced by tests. |
| M2 — remove the `SecurityStampValidator.ValidatePrincipalAsync` call | Only the revocation/replay test fails. That test is the sole guard for revocation. |
| M3 — remove the test logger-factory replacement | Only `Logs_do_not_contain_submitted_passwords` fails, through its positive control. The Slice 02 log test still passes, which confirms it was vacuous before this slice and that log capture now receives entries. |
| M4 — disable `PrintMembers` redaction in both DTOs | The Slice 02 and Slice 03 log tests both fail. With redaction disabled, Trace-level framework logging records submitted credentials, so the redaction is necessary and the assertions are effective. |

What the tests do not prove:
- Concurrent duplicate submissions (see optional improvement 1).
- The production Serilog pipeline. The factory replaces it, as the implementation record discloses. Production runs at `Information` level, so the Trace-level argument logging seen in tests would not reach production logs anyway.
- `SQLITE_BUSY` behavior for this operation (it uses the existing retry policy, and the `503` mapping is deferred).
- Real-browser behavior.

Independently reproduced (isolated copy of the working tree in the session scratchpad, `review03`):
- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet test TransportManager.sln`: PASS, 52/52.
- `npm run lint`: PASS (exit 0).
- `npm test`: PASS, 14/14.
- `npm run build` (including `check:api`): PASS. The committed generated schema matches the OpenAPI document rebuilt from the reviewed backend.
- Mutations M1–M4 (above).

Implementer-reported, not independently confirmed:
- `npm run generate:api` was run. Freshness was indirectly confirmed by `check:api`.
- The repeated runs (tests run twice and three times).

Not run:
- Manual browser verification. Component tests and HTTP integration tests give sufficient evidence for this slice's criteria.

Artifacts:
- The checks ran only in the scratchpad copy. They created `bin/`, `obj/`, the `openapi/` JSON, the backend `wwwroot/`, and Serilog `Logs/` under the copy's `bin` folders, plus vitest/vite caches in the copy's `node_modules`. They also created temporary SQLite databases in the system temp directory, which the factory deletes on dispose.
- The mutations edited files only inside the copy.
- The repository working tree was not modified, apart from this review record. `git status` was the same before and after.
- The scratchpad copy is deleted after the review.

### Scope assessment

The implementation stays within Slice 03. Supporting changes outside the obvious slice files were each approved by the user during implementation and are necessary:
- `ServiceCollectionExtensions.cs`:
  - Restores stamp validation that Slice 02 had silently disabled by replacing the `CookieAuthenticationEvents` object. Without this change, AC 7 cannot be met.
  - Sets `ValidationInterval = Zero`, which DESIGN requires for immediate revocation.
  - Adds the no-renewal override, which preserves the Slice 02 cookie lifetime.
  - Adds the `RestrictedSession` policy.
  - The `401`/`403` redirect handlers are unchanged.
- `SignInRequestDto.cs`: adds `PrintMembers` redaction. This became necessary once the logs were actually inspected at Trace level (mutation M4), and AGENTS.md now requires it. The JSON and OpenAPI shape are unchanged: `check:api` passes and the generated diff touches only the new endpoint and DTO.
- `AuthenticationWebApplicationFactory.cs`: test-only. Makes `ListLoggerProvider` receive application logs, which fixes the previously vacuous log assertions.

Slices 04, 05 and 06, administrator reset, and the `503` mapping were correctly left out. `AGENTS.md` (uncommitted part) and `CLAUDE.md` are not slice work (review-state limitation 1).

### Completion-report assessment

Accurate:
- Changed-file list for the slice.
- Reasons for each change.
- Decisions 1–7.
- Test descriptions.
- Verification results, which reproduced identically.
- Disclosure of the `500` deferral and of the Serilog pipeline not being exercised.
- Scope statement.

Inaccurate or incomplete:
- "HEAD: `3125c26…` (no commits)" (Passes 2 and 3; Pass 3 says "HEAD unchanged"). Actual HEAD is `07ec24d`, a documentation commit on the slice branch.
- "Working tree contains only the slice changes listed above". It is currently contradicted by the uncommitted `AGENTS.md` changes and the untracked `CLAUDE.md`, which may have appeared after the report. Attribution cannot be established.
- "rechecks… then one serializable transaction… (reload user, …)". The first attempt does not reload (optional improvement 1).
- The report does not mention that the Slice 02 log test still lacks a positive control.

### Handoff

**Ready to accept and proceed.** The optional improvements may be handled in a later pass at the user's discretion.

Commit proposal. Include:
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/MandatoryPasswordChangeRequestDto.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/SignInRequestDto.cs`
- `TransportManager-be/TransportManager.Api/Services/Models/MandatoryPasswordChangeResult.cs`
- `TransportManager-be/TransportManager.Api/Startup/AuthenticationPolicies.cs`
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`
- `Tests/TransportManager.Api.Tests/Controllers/MandatoryPasswordChangeTests.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`
- `TransportManager-fe/src/App.test.tsx`
- `TransportManager-fe/src/api/authentication.test.ts`
- `TransportManager-fe/src/api/authentication.ts`
- `TransportManager-fe/src/api/generated/api-schema.d.ts`
- `TransportManager-fe/src/context/AuthContext.tsx`
- `TransportManager-fe/src/context/AuthContextDefinition.ts`
- `TransportManager-fe/src/pages/LoginPage.tsx`
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`
- `TransportManager-fe/src/styles/main.scss`
- `docs/DESIGN.md`
- `docs/features/authentication/slices/03-replace-temporary-password.implementation.md`
- `docs/features/authentication/slices/03-replace-temporary-password.review.md`

Exclude:
- `AGENTS.md` (uncommitted changes) and `CLAUDE.md`: unknown origin and not slice behavior. Commit them separately if intended.
- Ignored artifacts: `bin/`, `obj/`, `.vs/`, `TransportManager-be/TransportManager.Api/openapi/`, `TransportManager-be/TransportManager.Api/wwwroot/`, `TransportManager-fe/node_modules/`, `docs/conversations/`, and Serilog `Logs/` under `bin`.

Suggested commit message:

```
feat(auth): replace temporary password and revoke sessions

Add POST /api/auth/mandatory-password-change for restricted sessions:
new password + confirmation, established policy, reuse rejection,
anti-forgery protected. Success clears MustChangePassword, rotates the
security stamp and signs out; per-request stamp validation (without
cookie renewal) rejects every existing session immediately.

Route test logs to ListLoggerProvider and redact credentials in request
DTO string output so log assertions inspect real output.
```

Do not stage, commit, merge, or push. The user performs those actions.
