# Review record — Slice 04: Log out securely

## Review 1 - 2026-10-09 - ACCEPT

- Base commit reviewed: `84160353f0326eacc9aa34c5f77fc7e45c3668ea` (`master`; independently confirmed that `master` resolves to this SHA).
- HEAD reviewed: `84160353f0326eacc9aa34c5f77fc7e45c3668ea` on `claude/auth-log-out` (no commits on the branch).
- Slice changes reviewed: uncommitted working tree (`git diff 8416035` plus untracked files).
- Implementation-record pass reviewed: Pass 1 (`04-log-out-securely.implementation.md`).

### Verdict

**ACCEPT.** Every acceptance criterion has adequate implementation and test evidence. The checks were reproduced independently in an isolated copy:

- backend build: 0 warnings, 0 errors;
- backend tests: 62/62;
- `dotnet format --verify-no-changes`;
- frontend lint;
- frontend tests: 22/22;
- frontend build, including `check:api`.

Mutation M1 (clearing before the request) was re-run and caught by three tests. An additional mutation, M4 (clearing on every error), was caught by two tests.

Concurrent sign-outs of the same user can produce a `500` on the losing request. This was confirmed experimentally. The failure is fail-safe: the session is revoked anyway, and a retry gets `401`, which the frontend treats as signed out. It is recorded as a non-blocking follow-up decision, not as a defect.

### Findings

Required findings: **None.**

Optional improvements and follow-up decisions:

1. **Optional improvement / follow-up decision (P3 consequence): a concurrent sign-out of the same user can return `500` although the user is signed out.**
   - **Mechanism.** Two sessions of one user can both pass security-stamp validation before either rotation commits. In `AuthenticationService.RotateSecurityStampOnceAsync`, `UserManager.UpdateSecurityStampAsync` then saves with a stale `ConcurrencyStamp` (`TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`). Identity returns `IdentityResult.Failed(ConcurrencyFailure)`. `EnsureSucceeded` throws `InvalidOperationException`, which is not a busy error, so it is not retried and it propagates as an unhandled `500`.
   - **Evidence.** A throwaway experiment in the isolated copy (deleted afterwards):
     - A deterministic interleaving of two `UserManager` scopes gave `first=True; second=False ConcurrencyFailure`.
     - 25 rounds of two concurrent HTTP sign-outs from two sessions of the same user gave `204=25; 401=21; 500=4`.
   - **Consequence.**
     - Security is fail-closed: the stamp was rotated by the winning request, so the losing session is revoked anyway, and its next request gets `401`.
     - The losing tab shows "Odjava nije uspela…" and keeps its already-rendered private page until the user clicks again. That click returns `401`, which is treated as signed out, and the state is cleared.
     - The host logs an unhandled exception.
     - `docs/DESIGN.md` specifies `500` only for exhausted `SQLITE_BUSY` retries, so it does not cover this case.
     - A double click in the same tab cannot cause it: the client guards against it, verified by test.
   - **Assessment.** Acceptable for this slice because it is rare, self-healing and safe. Whether a `ConcurrencyFailure` during sign-out should be reported as success (the stamp has already changed) is a small behavior decision for the user. If wanted, the correction is limited to sign-out's rotation helper: treat `ConcurrencyFailure` as "already revoked", or re-read and retry once. It should be recorded in `docs/DESIGN.md`.
2. **Optional note (pre-existing, outside slice scope): there is no `ExceptionHandlingMiddleware`.** `AGENTS.md` §12 requires one, but `Controllers/Middleware/` does not exist and was absent before this slice too. Every `500`, including the deliberate exhausted-retry `500` of this slice, therefore comes from the host default. In the Development environment that is the developer exception page. Address it in a separate change.
3. **Optional note: an unknown-user `401` path does not clear the cookie.** When `FindByIdAsync` returns `null`, `SignOutAsync` returns `false` and the action answers `401` without calling `SignInManager.SignOutAsync()`. This is practically unreachable, because per-request stamp validation rejects a principal whose user no longer exists before the action runs. No change needed.

### Acceptance criteria

1. **A user can log out from a normal session: PASS.**
   - Implementation: `POST api/auth/sign-out` (`AuthenticationController.SignOutCurrentUser`, `RecognizedSession`). `SignOutButton` is rendered on `PrivateHomePage`.
   - Evidence: `Sign_out_ends_the_session_and_a_replayed_cookie_is_rejected(false, "/api/application/access")` and the frontend test "clears private query data and shows login after the server confirms sign-out". Both were reproduced.
2. **A user can log out from a restricted session: PASS.**
   - Implementation: the `RecognizedSession` policy (not the fallback policy, which would return `403`) admits restricted sessions. `SignOutButton` is rendered on `PasswordChangeRequiredPage`, outside the `<form>`.
   - Evidence: the theory case `(true, "/api/auth/session")` asserts `RequiresPasswordChange == true` before sign-out, and the frontend restricted-draft test. Both were reproduced.
3. **Logout invalidates the session for protected API behavior: PASS.**
   - Implementation: the stamp is rotated through `UserManager` inside `SqliteBusyRetryPolicy`. Per-request stamp validation (`ValidationInterval = TimeSpan.Zero`, from Slice 03) rejects the old ticket.
   - Evidence:
     - A replay of the pre-logout cookie through a cookieless client returns `401`, with a positive `200` control before logout.
     - Another session of the same user returns `401`.
     - Persistent contention returns `500`, with no auth `Set-Cookie`, the stamp unchanged, the session still usable, the "exhausted its retry budget" log entry present, and no "signed out" log entry.
   - Code order: `SignInManager.SignOutAsync()` runs strictly after the retry policy returns `true`.
4. **The frontend removes identity, all query data, other in-memory data and drafts: PASS.**
   - Implementation: `AuthContext.signOut` calls the existing `clearRevokedSession()` (auth version increment, `queryClient.clear()`, session `null`, status `anonymous`) only after `204` or `401`. Drafts live in React Hook Form state inside the unmounted page.
   - Evidence: `getQueryCache().getAll()` has length 0 after logout, and the restricted draft is absent. A grep found no `localStorage`, `sessionStorage`, `indexedDB` or interceptors in `src/`.
   - Limitation: "other private in-memory data" is limited to the context and the query cache, because no other store exists.
5. **Private content is hidden immediately and the login page is shown: PASS.**
   - Evidence: the pending test asserts that the private page and data remain until the response, then that the `Prijava` heading appears. The M1 and M4 mutations were re-run and caught.
   - Limitation: manual browser verification was not run. Component tests with the real router and guards provide adequate evidence.
6. **A later login does not restore the previous user's data or drafts: PASS.**
   - Frontend evidence:
     - Normal: the new user's name is shown, "Petar" is absent, the seeded key is `undefined`, and `verifyNormalAccess` was called exactly twice. This proves no refetch fired during sign-out and no cache reuse for the new user.
     - Restricted: both fields are empty and the name of user B is shown.
   - Backend evidence: `Same_client_can_sign_in_again_after_sign_out_with_a_fresh_token`.
7. **Logout uses the established anti-forgery protection: PASS.**
   - Implementation: `[ValidateAntiForgeryToken]` and the `X-CSRF-TOKEN` header. The frontend fetches a fresh token before posting.
   - Evidence:
     - Missing and invalid token cases return `400`, with no auth `Set-Cookie`, the stamp unchanged, and the session still returning `200`/`204`.
     - A revoked session with its own pre-revocation token returns `401`, not `400`, with no redirect. Authorization runs in `UseAuthorization` before the MVC anti-forgery filter, which explains this order.
     - An anonymous request with a valid token returns `401`.
     - The frontend API test asserts that the token GET happens before the POST.

### Answers to the requested focus points

1. **Frontend ordering: confirmed.**
   - Clearing happens only after `requestSignOut()` resolves or rejects with an Axios `401`. Every other error is rethrown and nothing is cleared.
   - **M1 was re-run independently** in an isolated copy, with `clearRevokedSession()` moved before the request. 3 tests failed:
     - "keeps the private page and its data while sign-out is pending…";
     - both "keeps the session, data and page and reports failure on a server error / a network error".
   - The additional mutation M4 (swallow every error and clear) was caught by both failure tests.
2. **Single `401` path: confirmed.**
   - `src/` has no Axios interceptor (`api.ts` is a plain `axios.create`).
   - `SignOutButton` does not navigate. `clearRevokedSession()` runs once, and the `NormalSessionRoute` and `RestrictedSessionRoute` guards render `<Navigate to="/login" replace>` in the same render that unmounts the private page.
   - This is safe:
     - The unmounted `PrivateHomePage` does not refetch (`verifyNormalAccess` was called exactly twice across two sign-ins).
     - `LoginPage` ignores the `from` state, and `passwordChanged` is absent, so no stale notice appears.
     - `SignOutButton`'s `finally` sets state after unmount, which is harmless in React 18 and later.
     - The Slice 03 restricted-page path (`clearRevokedSession` plus `navigate`) is separate and unchanged.
3. **Backend ordering and contention: confirmed.** The cookie is cleared only after the stamp rotation succeeds. Persistent `SQLITE_BUSY` returns `500`, with the stamp unchanged and no "signed out" log entry; the test was reproduced. **Concurrent sign-outs:** the loser returns `500` in about 16% of the races in the experiment (Identity `ConcurrencyFailure`, not retried). This is acceptable as a fail-safe, rare, self-healing outcome. See Optional improvement 1.
4. **Anti-forgery: confirmed** (see AC 7).
5. **Line endings: confirmed.**
   - The diff is 363 insertions and 9 deletions, both with and without `--ignore-cr-at-eol`.
   - `core.autocrlf=true`, there is no `.gitattributes`, and the index holds LF for every changed file.
   - `App.test.tsx` and `api-schema.d.ts` are LF in the working tree; Git only warns that they will be converted to CRLF on checkout.
   - The new files (`SignOutTests.cs`, `SignOutButton.tsx`, the implementation record) are LF.
   - Staging everything in the disposable copy gave the same per-file counts for the 15 tracked files, plus the 3 new files (858 insertions and 9 deletions in total). **Committing will not rewrite whole files.**
6. **Seeded query data does not hide a Slice 04 defect: confirmed.**
   - Seeding is additive. The cache-empty assertion `getQueryCache().getAll()` covers the real `["application-access"]` query as well as the seeded key.
   - The `verifyNormalAccess` mock resolves `undefined`, exactly as in production, so the tests run under the same pre-existing error state as real use rather than masking it.
   - The only thing not exercised is the hiding of a *successfully rendered* real private query result, and no such query renders data today. The pre-existing issue remains out of scope.

### Tests and verification

- **What the tests prove.**
  - Real HTTP integration over SQLite: session end, cookie clearing, replay rejection, cross-session revocation, anti-forgery outcomes and their order, rollback-free failure under a real `BEGIN IMMEDIATE` lock, and log content.
  - Frontend: behavior with the real router, guards, context and query client, plus the API-module call sequence.
- **What they do not prove.**
  - Real browser cookie handling, and the Vite proxy against a running backend. Manual browser verification was not run, by the implementer or by this review.
  - The concurrent-sign-out outcome; this review measured it only by experiment.
- **Independently reproduced** in an isolated copy at `%TEMP%\claude\…\scratchpad\review-copy`, a file copy of the working tree without `node_modules`, `bin` or `obj`, with `node_modules` linked by a junction to the real folder:
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors;
  - `dotnet test TransportManager.sln`: 62/62;
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 0;
  - `npm run lint`: clean;
  - `npx vitest run`: 22/22;
  - `npm run build` (`check:api`, `tsc -b`, `vite build`): exit 0;
  - mutations M1 and M4;
  - the concurrency experiment;
  - a staged-diff check of line endings.
- **Reported by the implementer, not independently confirmed:** the backend mutation (`UpdateSecurityStampAsync` replaced with `IdentityResult.Success`), M2 and M3. The test assertions inspected are consistent with those claims.
- **Not run:** manual browser verification.
- **Artifacts.**
  - In the copy: `bin/`, `obj/`, `openapi/`, the frontend build output in the copy's `wwwroot/`, Serilog logs, vitest and vite caches, and the throwaway experiment file. The whole copy and its junction were deleted after the review; the real `node_modules` was verified intact.
  - Temporary SQLite test databases were created in the system temp directory and deleted on factory dispose.
  - In the repository working tree, the only file written was this review record. `git status` showed the same 18 entries before the record was written.

### Scope assessment

The change stays within Slice 04. Supporting changes are necessary and contained:

- the test factory's optional `busyTimeoutSeconds` (default unchanged) and `DatabasePath`;
- `renderApp` returning `queryClient`;
- the `EnsureSucceeded` operation-name parameter (the default keeps the Slice 03 message);
- `.sign-out` and `button.secondary` styles;
- the regenerated OpenAPI types, which add only `/api/auth/sign-out`.

The `docs/DESIGN.md` additions record the decisions confirmed in this slice. There is no session-expiry, voluntary-password-change or administrator behavior, and no scope creep.

### Completion-report assessment

- **Accurate:**
  - the changed-file list, which is complete and matches the diff, including the untracked files;
  - the test inventory (10 backend cases, 7 frontend `sign-out` tests, 1 API test);
  - the verification counts, reproduced;
  - the M1 outcome, reproduced exactly;
  - the decision record and the explanation of the deviation from the explicit-navigation preview;
  - the Git state (base and HEAD `8416035`, no commits);
  - the artifact disclosure;
  - the pre-existing issue in Remaining issue 1.
- **Incomplete:** the report does not mention the concurrent same-user sign-out outcome (`500` for the losing request; Optional improvement 1).
- **Unsupported claims:** none found.
- **Contradicted claims:** none found.

### Handoff

**Ready to accept and proceed.** Optionally, decide whether to normalize the concurrent-sign-out `500` (Optional improvement 1) in a later change.

Commit proposal (the user stages and commits):

- Include:
  - `Tests/TransportManager.Api.Tests/Controllers/SignOutTests.cs`
  - `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`
  - `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`
  - `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`
  - `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`
  - `TransportManager-fe/src/App.test.tsx`
  - `TransportManager-fe/src/api/authentication.test.ts`
  - `TransportManager-fe/src/api/authentication.ts`
  - `TransportManager-fe/src/api/generated/api-schema.d.ts`
  - `TransportManager-fe/src/components/SignOutButton.tsx`
  - `TransportManager-fe/src/context/AuthContext.tsx`
  - `TransportManager-fe/src/context/AuthContextDefinition.ts`
  - `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`
  - `TransportManager-fe/src/pages/PrivateHomePage.tsx`
  - `TransportManager-fe/src/styles/main.scss`
  - `TransportManager-fe/src/test/renderApp.tsx`
  - `docs/DESIGN.md`
  - `docs/features/authentication/slices/04-log-out-securely.implementation.md`
  - `docs/features/authentication/slices/04-log-out-securely.review.md`
- Exclude: ignored build and runtime artifacts (`bin/`, `obj/`, `openapi/`, `wwwroot/` build output, `Logs/`). No unrelated or unattributed working-tree changes were found.
- Suggested commit message:

  ```
  feat(auth): log out securely and clear private client state

  POST /api/auth/sign-out rotates the security stamp (ending every session of
  the user) before clearing the cookie; the frontend clears identity and all
  query data only after a 204 or 401 response.
  ```
