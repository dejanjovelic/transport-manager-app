# Implementation record — Slice 04: Log out securely

## Pass 1 - 2026-10-09 - initial

### Implemented

Slice 04, Log out securely. A user in a normal or a restricted (mandatory-password-change) session can log out with `POST /api/auth/sign-out`. Logout rotates the user's security stamp, so every session of that user on every device is revoked. The stamp change is committed before the authentication cookie is cleared. The frontend clears the authenticated identity, all TanStack Query data and the auth context state only after the server answers `204` or `401`. The existing route guards then show the login page. Unsaved form drafts are discarded with the unmounted page.

Decisions confirmed by the user during this pass (recorded in `docs/DESIGN.md`):

1. Revocation mechanism:
   - `UserManager.UpdateSecurityStampAsync` runs inside `SqliteBusyRetryPolicy`, followed by `SignOutAsync`.
   - Every session of the user ends on every device.
   - If the stamp update still fails after the retries, the endpoint returns `500`, the cookie is not cleared, and no successful logout is reported.
2. Contract: `POST /api/auth/sign-out`.
   - Uses the `RecognizedSession` policy (no `[AllowAnonymous]`) and the `X-CSRF-TOKEN` anti-forgery header; no request body.
   - `204` on success.
   - `401` without a valid session, including a revoked session that sends a previously valid token.
   - `400` for a missing or invalid token on a valid session, with the stamp unchanged.
3. Frontend:
   - State is cleared and login shown only after a `204` or `401` response. `401` means "already signed out" and is not shown as an error.
   - On `500` or a network failure, nothing is cleared and there is no navigation; an error is shown.
   - The button is disabled while the request is pending, and a double click sends one request.
   - A fresh anti-forgery token is fetched before the next sign-in.

Note on the user's wording "stays under default authorization": the fallback policy requires a *normal* session and would answer `403` to restricted users. The condition that restricted users must be able to log out takes precedence, so the endpoint uses the existing `RecognizedSession` policy, as stated in the approved contract. Anonymous requests still receive `401`.

Deviation from the preview (behavior-equivalent): the preview planned an explicit `navigate("/login")` together with the state clearing in a transition. Instead, `signOut` in the context clears state once, and the existing `NormalSessionRoute` and `RestrictedSessionRoute` guards render `/login`. This keeps a single navigation path, which satisfies the user's condition about no double navigation. No login-page notice is needed, unlike the Slice 03 password-change notice.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`: adds `SignOutAsync(ClaimsPrincipal, CancellationToken)`.
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`:
  - `SignOutAsync` resolves the user id. It rotates the stamp inside `SqliteBusyRetryPolicy` (`"SignOutStampRotation"`, reset hook `IUnitOfWork.DiscardFailedAttempt`; each attempt re-reads the user). Only then does it call `SignInManager.SignOutAsync()` and log `User {UserId} signed out`.
  - `EnsureSucceeded` takes an operation name so the exception message is accurate. The default keeps the Slice 03 text.
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`: adds the `SignOutCurrentUser` action (`POST api/auth/sign-out`, `RecognizedSession`, `[ValidateAntiForgeryToken]`, `204`/`401`). The method is named `SignOutCurrentUser` to avoid hiding `ControllerBase.SignOut`. The anti-forgery `400` is deliberately not declared in OpenAPI, consistent with the existing anti-forgery-protected endpoints, because its body is empty rather than `ProblemDetails`.

Frontend:
- `TransportManager-fe/src/api/authentication.ts`: `signOut()` fetches a fresh anti-forgery token and then posts `/auth/sign-out` with no body.
- `TransportManager-fe/src/context/AuthContextDefinition.ts`: adds `signOut` to the context contract.
- `TransportManager-fe/src/context/AuthContext.tsx`: `signOut` awaits the request, treats `401` as success, rethrows every other error, and only then calls the existing `clearRevokedSession()`, which increments the auth version, runs `queryClient.clear()` and resets the session and status.
- `TransportManager-fe/src/components/SignOutButton.tsx` (new):
  - "Odjavi se" / "Odjavljivanje..." button, disabled while pending, with an in-flight ref guard against double clicks.
  - On failure it shows `role="alert"` with "Odjava nije uspela. Proverite vezu sa serverom i pokušajte ponovo."
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`: renders `SignOutButton`, giving logout from a normal session.
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`: renders `SignOutButton` outside the `<form>`, giving logout from a restricted session.
- `TransportManager-fe/src/styles/main.scss`: `.sign-out` layout and the `button.secondary` style.
- `TransportManager-fe/src/api/generated/api-schema.d.ts` (generated with `npm run generate:api`): adds only `/api/auth/sign-out` (`204`, `401`).

Tests and test infrastructure:
- `Tests/TransportManager.Api.Tests/Controllers/SignOutTests.cs` (new): see below.
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`: adds an optional `busyTimeoutSeconds` constructor parameter, default `5` (unchanged for existing callers), and a read-only `DatabasePath` property for the contention test.
- `TransportManager-fe/src/api/authentication.test.ts`: `signOut` API test.
- `TransportManager-fe/src/App.test.tsx`: `sign-out` describe block (7 tests).
- `TransportManager-fe/src/test/renderApp.tsx`: also returns the `queryClient` so tests can assert cache contents.

Documentation:
- `docs/DESIGN.md`: three bullets recording decisions 1–3 as confirmed by the user in Slice 04, including the requested sentence "Logout rotates the security stamp and ends all sessions of that user on all devices."
- `docs/features/authentication/slices/04-log-out-securely.implementation.md`: this record.

### Tests added or changed

Backend, `SignOutTests` (10 test cases):
- `Sign_out_ends_the_session_and_a_replayed_cookie_is_rejected` (theory: normal and restricted):
  - `204` and the cookie is cleared.
  - `/api/auth/session` and `/api/application/access` return `401` for the client.
  - The pre-logout cookie, replayed through a cookieless client, returns `401` on a protected endpoint. A positive control confirms that the same replay returned `200` before logout.
  - The restricted case covers `requiresPasswordChange = true`. AC 1, 2, 3.
- `Sign_out_also_ends_other_sessions_of_the_same_user`: a separate client of the same user gets `401` after the other client logs out (intended side effect, asserted explicitly).
- `Same_client_can_sign_in_again_after_sign_out_with_a_fresh_token`: sign in, sign out, then sign in again in the same client returns `200`, a usable session and a second successful sign-out.
- `Revoked_session_with_a_previously_valid_token_is_unauthorized_not_bad_request`: client A fetches a token, the same user logs out from client B, and A's post with its own cookies and pre-revocation token returns `401`, not `400`, with no redirect.
- `Anonymous_request_with_a_valid_token_is_unauthorized`: `401`.
- `Missing_or_invalid_token_is_rejected_without_ending_the_session` (theory: missing and invalid): `400`, no auth `Set-Cookie`, stamp unchanged, and the session still answers `200`/`204`.
- `Persistent_database_contention_fails_without_signing_out`:
  - A real `BEGIN IMMEDIATE` lock with a 1-second busy timeout makes the request return `500`.
  - No auth `Set-Cookie`, stamp unchanged, and the session still works after the lock is released.
  - The log shows `SignOutStampRotation exhausted its retry budget` and no `signed out`.
- `Sign_out_is_logged_without_credentials`: positive log control, with no password in the logs.

Frontend:
- `authentication.test.ts`: `signOut` gets a token before posting `/auth/sign-out` with no body and the `X-CSRF-TOKEN` header (call order asserted).
- `App.test.tsx`, `sign-out`:
  - Confirmed sign-out clears the seeded private query data (cache empty), hides private content and shows login with no alert.
  - Another user signing in afterwards does not see the previous user's name or seeded data; the private query runs again.
  - A restricted-session password draft is discarded. After a different restricted user signs in, both fields are empty and the previous name is absent.
  - `401` is treated as already signed out: login is shown with no alert and the cache is empty.
  - While pending: the button is disabled and shows "Odjavljivanje...". A double click plus another click sends one request. The private page and seeded data remain until the response, and login appears only after it.
  - `500` and network errors (each): the alert is shown, the private page and seeded data remain, there is no login, and the button is re-enabled.

### Verification performed

All checks ran in the repository working tree on `claude/auth-log-out`.

- `dotnet test Tests/TransportManager.Api.Tests --filter "FullyQualifiedName~SignOutTests"`: PASS, 10/10.
- Backend mutation (temporarily replaced `UpdateSecurityStampAsync` with `IdentityResult.Success`, then restored): 5 tests FAIL as expected (both replay cases, other-session, revoked-token 401, contention). The file was restored and the restoration verified by diff.
- Frontend mutations (each temporarily applied, then restored):
  - M1, clearing before the request: the pending test and both failure tests fail.
  - M2, `401` treated as an error: the `401` test fails.
  - M3, double-click guards removed: the pending/double-click test fails.
- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet test TransportManager.sln`: PASS, 62/62 (52 existing + 10 new).
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `npm run generate:api`: PASS. The diff adds only `/api/auth/sign-out`.
- `npm run lint`: PASS.
- `npm test`: PASS, 22/22 (2 files).
- `npm run build` (includes `check:api`, `tsc -b`, `vite build`): PASS.
- Browser storage check (grep, final tree): `grep -rnE 'localStorage|sessionStorage|indexedDB|document\.cookie|interceptors' TransportManager-fe/src` gives no matches. No auth or draft data is stored in browser storage, and there is no Axios interceptor.
- Manual browser verification: NOT RUN. HTTP integration tests and component tests cover every criterion.

Artifacts created or overwritten (ignored): `bin/`, `obj/`, `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json`, `TransportManager-be/TransportManager.Api/wwwroot/` (frontend build output), Serilog `Logs/` under `bin`, and vitest/vite caches. Temporary SQLite test databases in the system temp directory are deleted on factory dispose. The mutation backups went to `%TEMP%` (`svc.bak`, `ctx.bak`, `btn.bak`).

### Acceptance criteria status

1. A user can log out from a normal session: PASS. Evidence: `Sign_out_ends_the_session…(false, …)`, and FE "clears private query data and shows login…".
2. A user can log out from a restricted session: PASS. Evidence: `Sign_out_ends_the_session…(true, …)`, and FE "discards an unsaved restricted-session draft…".
3. Logout invalidates the session for protected API behavior: PASS.
   - Replayed pre-logout cookie returns `401` on `/api/application/access` and `/api/auth/session`.
   - Other session of the same user returns `401`.
   - Backend mutation confirms the tests depend on the stamp rotation.
4. FE removes identity, all query data, other in-memory data and drafts: PASS. Evidence: cache empty after logout, session/status reset through `clearRevokedSession`, draft absent, and no browser storage in use (grep).
5. Private content hidden and login shown: PASS. Evidence: the FE tests assert private text absent and the `Prijava` heading present, only after the server response (pending test, M1).
6. A later login does not restore data or drafts: PASS. Evidence: FE re-login tests (normal and restricted) and the backend same-client re-sign-in.
7. Logout uses the established anti-forgery protection: PASS.
   - Missing or invalid token returns `400` without side effects.
   - Revoked or anonymous with a token returns `401`.
   - FE API test checks that a fresh token is sent.

### Scope check

The change stays inside Slice 04. Supporting changes outside the obvious files: the optional factory parameter and the `DatabasePath` property (test-only, required for the user-requested contention test), `renderApp` returning `queryClient` (test-only), and the `EnsureSucceeded` operation-name parameter (keeps exception messages accurate for the reused helper).

Intentionally left out:
- Session expiry, warnings and the confirmed-loss message (Slice 06).
- Voluntary password change (Slice 05).
- Administrator deactivation or reset.
- The deferred `503` mapping. Exhausted retries return `500`, as the user required.
- A logged-out notice on the login page.
- Fixing the pre-existing private-home query issue (see Remaining issues).

### Remaining issues

1. **Pre-existing, unrelated to this slice:** `PrivateHomePage`'s `["application-access"]` query uses `verifyNormalAccess`, which resolves to `undefined`.
   - TanStack Query v5 rejects `undefined` query data ("Query data cannot be undefined"), so the query always ends in an error state. The page then shows "Privatni sadržaj trenutno nije dostupan." even for a valid normal session.
   - Introduced in Slice 02 and not changed here. The Slice 04 FE tests therefore seed explicit private query data instead of relying on this query, and target the sign-out alert by its text, because that pre-existing alert is also present.
   - Recommend a separate fix, for example returning a value from the query function.
2. Logout of an account that has been deactivated in the meantime still rotates its stamp and signs out. This is harmless, but deactivation behavior belongs to a later slice.
3. Manual browser verification not run.

### Git state

- Working branch: `claude/auth-log-out`.
- Base: `master` at `84160353f0326eacc9aa34c5f77fc7e45c3668ea`. Before branching it was verified that this commit is the Slice 03 commit, integrated into `master` by fast-forward: `codex/auth-replace-temporary-password` points to the same SHA, and no separate merge commit exists.
- HEAD: `84160353f0326eacc9aa34c5f77fc7e45c3668ea` (no commits made).
- Working tree: only the slice changes listed above; no unrelated changes were present or preserved.
- No commit, push or merge was performed.

### Handoff

Ready for review-slice. Implementation record: `docs/features/authentication/slices/04-log-out-securely.implementation.md`.
