# Implementation record — Slice 06: Enforce and communicate session lifetime

## Pass 1 - 2026-10-15 - initial

### Implemented

Slice 06, Enforce and communicate session lifetime.

The server enforces a 30-minute idle period that only an explicit activity signal renews, and a non-renewable 8-hour absolute lifetime fixed at sign-in. The frontend:
- warns 5 minutes before either deadline: an idle warning with `Nastavi sesiju`, and an absolute warning without it;
- renews after genuine interaction, at most once per 60 seconds, leading-edge;
- re-checks passively before warnings, at the local deadline, on visibility, on `online`, and after the computer wakes from sleep;
- hides private content (kept mounted) at the local deadline until the server answers;
- clears everything on a server-confirmed `401`;
- keeps state and input on connectivity failures, with an explicit retry that never resends a state-changing request.

Material decisions confirmed by the user in this session and recorded in `docs/DESIGN.md`:
- **D0:** Slice 02 is accepted as a satisfied dependency (it had no review record; Slice 04 has `ACCEPT`).
- **D1:** genuine activity is an explicit signal through one renewal endpoint; everything else is passive.
- **D2:** the contract. `CurrentSessionDto` gains `idleExpiresInSeconds`, `absoluteExpiresInSeconds` and `warningLeadSeconds`. `GET /api/auth/session` is passive. `POST /api/auth/session/activity` uses the `RecognizedSession` policy and CSRF, with no body, and returns `200` `SessionLifetimeDto`, `401` or `400`. Both endpoints send `no-store`. The server computes the values from the validated ticket, rounds down, never goes below 0, and never reports idle above absolute.
- **D3:** tabs re-check passively and are not synchronized with BroadcastChannel. At the local deadline with no server answer, an overlay hides the content while it stays mounted. Re-checks have no storm and run one at a time.
- **D4:** loss versus connectivity:
  - `401` while authenticated is a loss, with three exceptions in one list; `403` is not a loss.
  - Connectivity is no response, a timeout (30 s), `502`, `503` or `504`.
  - `500` is form-level only.
  - Retry repeats failed reads only; `refetchOnReconnect` is off through one shared factory.
- **D5:** framework E2E is not part of this slice. Development-only short durations are validated at startup, and a manual script is provided.
- **D6:** the server sends `warningLeadSeconds`.
- **D7:** any connectivity failure on either password form is an uncertain outcome, which replaces the Slice 05 "not changed" rule for network failures. A later session end shows `sessionEndedPasswordMaybeChanged`.
- **Approval additions (items 1–9):**
  - a test with a non-default warning lead;
  - a leading-edge throttle, and programmatic navigation not counting as activity;
  - sleep/wake detection;
  - one `confirmLoss(notice)` for every path;
  - the uncertain flag kept in `AuthContext`;
  - a separate `https-short-session` launch profile;
  - a cookie-handler `TimeProvider` probe;
  - `SlidingExpiration = false` set explicitly, the restricted route inside the monitor, and renewals logged at Debug;
  - three Serbian texts replaced.

Item 7 finding: the cookie handler itself uses the injected `TimeProvider`. In `Reading_the_session_is_passive_and_the_cookie_handler_expires_the_idle_ticket`, the request at +31 minutes is rejected while the absolute deadline is still 7 h 29 min away, so our validator cannot be the cause. The captured log contains the cookie handler's own `Ticket expired` failure. Our `OnValidatePrincipal` only runs for tickets the handler has already accepted as unexpired.

### Changed files

Backend:
- `TransportManager-be/TransportManager.Api/Services/Models/SessionLifetimeOptions.cs` (new): the idle, absolute and warning durations with defaults of 30 min / 8 h / 5 min and the `0 < warning < idle < absolute` rule.
- `TransportManager-be/TransportManager.Api/Services/SessionLifetime.cs` (new): the ticket rules, shared by the service and the cookie event:
  - sign-in properties, with the absolute deadline stored in the protected ticket;
  - the absolute-lifetime check, which rejects a ticket without a deadline;
  - capped idle renewal;
  - seconds remaining, rounded down, never below 0, idle never above absolute.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/SessionLifetimeDto.cs` (new): the activity response contract (D2).
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/CurrentSessionDto.cs`: three lifetime fields (D2).
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`:
  - Sign-in uses the lifetime properties and returns the lifetime.
  - `GetCurrentSessionAsync` reports the lifetime without renewing.
  - New `RenewSessionAsync` reissues the same principal with a capped idle deadline and logs `Session idle period renewed for user {UserId}` at Debug.
  - The clock is the cookie scheme's `TimeProvider`.
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`: `RenewSessionAsync`.
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`: `POST session/activity`, with `RecognizedSession`, `[ValidateAntiForgeryToken]`, `no-store` and 200/400/401; `no-store` on `GET session`.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`:
  - Options bound only in Development (resolved from DI, falling back to defaults without a host), validated at startup.
  - Cookie `ExpireTimeSpan` set from the options; `SlidingExpiration = false` kept explicit.
  - `OnValidatePrincipal` rejects tickets outside the absolute lifetime before stamp validation, and still never renews.
- `TransportManager-be/TransportManager.Api/Properties/launchSettings.json`: new `https-short-session` profile (3 min / 8 min / 1 min). The default `https` profile is unchanged.

Frontend (`TransportManager-fe/`):
- `src/utils/sessionClock.ts` (new): the monotonic and wall clock abstraction, replaceable in tests.
- `src/utils/sessionDeadlines.ts` (new): seconds-to-deadline conversion at receipt, phase rules (the absolute warning wins), the next phase moment, and countdown formatting.
- `src/api/requestFailure.ts` (new): `isConnectivityFailure` (no response, timeout, 502/503/504) and `isUnauthorized`.
- `src/api/queryClient.ts` (new): the shared `createQueryClient()` with no retries and `refetchOnReconnect: false`.
- `src/api/api.ts`:
  - a 30-second timeout;
  - the `confirmedLossExceptions` list;
  - a request interceptor that stamps the authenticated version;
  - a response interceptor that reports a `401` from that version as a confirmed loss;
  - `registerSessionHooks`.
- `src/api/authentication.ts`: the `AuthenticatedSession` type. `getCurrentSession` and `signIn` convert deadlines once when the response arrives. New `renewSessionActivity`.
- `src/utils/passwordChangeOutcome.ts` (new): the uncertain-outcome text and its classification, shared by both password forms.
- `src/context/AuthContextDefinition.ts`, `src/context/AuthContext.tsx`:
  - the `unreachable` bootstrap status and `retryBootstrap`;
  - one idempotent `confirmLoss(notice)`, which cancels and clears queries, clears the session and navigates in one transition, and clears again after the private tree unmounts;
  - a de-duplicated passive `recheckSession`, and a de-duplicated `renewSession`;
  - the connection-problem flag;
  - the password-outcome-uncertain flag. `clearRevokedSession` is replaced by `confirmLoss`.
- `src/components/SessionLifetimeMonitor.tsx` (new):
  - timers, the warnings and countdown, and the pre-warning and zero re-checks;
  - the interaction heartbeat (pointerdown, keydown, popstate);
  - visibility, `online` and wake-from-sleep detection;
  - the inert or `aria-hidden` content wrapper and the session-check overlay.
- `src/components/ConnectionNotice.tsx` (new): the global connection notice; Retry refetches only failed reads plus the session check.
- `src/routes/AuthRoutes.tsx`: the normal and restricted routes are wrapped in the monitor; a bootstrap connection failure shows Retry instead of "Provera sesije..." forever.
- `src/routes/loginNotices.ts`: `passwordChanged` (moved here from `LoginPage` with the same text), `sessionEndedPasswordMaybeChanged`, `sessionExpired`.
- `src/pages/LoginPage.tsx`: the separate `passwordChanged` state is replaced by the notice key.
- `src/pages/PasswordChangePage.tsx`, `src/pages/PasswordChangeRequiredPage.tsx`: `confirmLoss`; uncertain outcome on connectivity failure; on the mandatory page, a `401` is a confirmed loss.
- `src/pages/PrivateHomePage.tsx`: no "unavailable" alert for a `401` (handled as a loss).
- `src/components/SignOutButton.tsx`: comment only, describing the new clear-and-navigate behaviour.
- `src/main.tsx`, `src/test/renderApp.tsx`: use `createQueryClient()`.
- `src/styles/main.scss`: warning, connection-notice and session-check styles.
- `src/api/generated/api-schema.d.ts`: **generated** by `npm run generate:api`.

Documentation:
- `docs/DESIGN.md` (confirmed design record): the interim Slice 02 cookie bullet replaced; the Slice 05 network-failure wording rule narrowed to `500`; the `500`-stays-form-level rule; a new "Session lifecycle implementation" block (D1–D7).
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.implementation.md`: this record.

### Tests added or changed

Backend:
- `Tests/TransportManager.Api.Tests/Controllers/SessionLifetimeTests.cs` (new, 17 cases), using controllable time:
  - sign-in lifetime for normal and restricted sessions;
  - passive GET (no ticket change, `no-store`) and handler expiry at +31 min (`Ticket expired` log);
  - activity renewal at +20 min for normal and restricted sessions (`no-store`, a new cookie, the Debug log), survival at +49 and `401` at +51;
  - the renewal cap: renewing every 25 minutes ends with idle = absolute = 300 s, `401` at 8 h, and a late renewal gives `401` with no cookie;
  - continuation after expiry gives `401` with no ticket; a revoked session gives `401`;
  - a missing or invalid CSRF token gives `400` without renewal; anonymous gives `401`;
  - Development override applied (180/480/60 and expiry); Production and Staging ignore overrides;
  - invalid durations make startup fail, and the cause is `OptionsValidationException`.
- `Tests/TransportManager.Api.Tests/Services/SessionLifetimeRulesTests.cs` (new, 6): rounding down, never below 0, idle capped by absolute, renewal cap, no renewal of an expired ticket, and rejection of a ticket past or without an absolute deadline.
- `Tests/TransportManager.Api.Tests/Controllers/AuthenticationControllerTests.cs`: the exact-shape assertion is extended with the three approved fields. It is still an exact match.
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`: an optional `configurationOverrides` parameter.

Frontend:
- `src/components/SessionLifetimeMonitor.test.tsx` (new, 20):
  - **Warnings:**
    - the idle warning at exactly 5 minutes, with the countdown moving;
    - a non-default 60 s lead for both the idle and the absolute warning (fails with a hard-coded 300);
    - only the absolute warning when idle is capped;
    - the countdown continuing across navigation;
    - the restricted route guarded.
  - **Continuation:**
    - Continue renews and the warning disappears;
    - interaction during the warning does not renew;
    - Continue `401` leads to a confirmed loss;
    - a Continue network failure keeps the warning and is not resent.
  - **Other tabs:**
    - a pre-warning re-check finds a renewal elsewhere and shows no warning;
    - visibility removes the warning;
    - a failed pre-check still warns.
  - **Local zero:**
    - offline: the overlay appears, inert and `aria-hidden`, the input is preserved, and after a valid Retry the overlay disappears and the input is still there;
    - no busy loop once every deadline has passed (a clock that moves on each read);
    - zero then `401` clears everything;
    - re-checks happen only on Retry, `online` and visibility, one in flight at a time.
  - **Activity:**
    - leading-edge 60 s throttle;
    - no renewal from an open tab, a refetch or a programmatic redirect;
    - a heartbeat connectivity failure is not a loss and is not retried.
  - **Sleep:**
    - a valid session after waking is re-checked;
    - waking past the deadline leads to a confirmed loss.
- `src/context/SessionLoss.test.tsx` (new, 26):
  - **Confirmed loss:**
    - two simultaneous `401`s cause one loss and one notice;
    - a late response does not refill the cache;
    - home access `401` leads to the loss notice, not the alert;
    - mandatory change `401` leads to the loss notice;
    - identity, cache and form are cleared and nothing carries over to the next sign-in.
  - **Exceptions:**
    - sign-in `401` shows the uniform message;
    - sign-out `401` shows no notice and clears everything;
    - voluntary `401` shows `sessionEndedPasswordUnchanged` and clears everything;
    - `204` shows `passwordChanged` and clears everything.
  - **Uncertain outcome:**
    - network error, timeout, 502, 503 and 504 each keep the input and send one request;
    - the mandatory form behaves the same;
    - a later `401` from another request shows MaybeChanged;
    - a resubmitted change getting `401` shows MaybeChanged;
    - the mandatory page plus the interceptor keep the MaybeChanged notice (idempotence).
  - **Connectivity:**
    - Retry refetches only the failed read and never the mutation (adapter call counts);
    - no automatic refetch on `online`;
    - the 30 s timeout path;
    - 502, 503 and 504 show the notice;
    - `500` shows no notice and is not retried;
    - bootstrap Retry.
- `src/utils/sessionDeadlines.test.ts` (new, 16): conversion (including numeric strings), cap, phases, scheduling, countdown format, failure classification.
- `src/test/sessionTestServer.ts`, `src/test/sessionFixtures.ts` (new): the controllable clock (fake timers, sleep, ticking) and a fake server that keeps deadlines and renews only on the activity endpoint.
- `src/App.test.tsx`:
  - fixtures gain the lifetime fields and deadlines;
  - `renewSessionActivity` is mocked;
  - the mandatory network test asserts the new uncertain text, the preserved input and one call (deliberate wording change, D7);
  - three "called exactly once/twice" assertions after the first render wait for the asynchronous query start and then confirm the count is unchanged. They were racy once the monitor wrapper was added; the requirement is not weakened.
- `src/pages/PasswordChangePage.test.tsx`:
  - the fixture gains the lifetime fields;
  - the adapter answers `POST /auth/session/activity`;
  - the network test asserts the uncertain text, the preserved input and exactly one change request (D7).
- `src/pages/PrivateHomePage.test.tsx`: the fixture gains the lifetime fields. The failure test finds the unavailable alert by its text, because a connectivity failure now also shows the global notice as a second alert.

### Verification performed

All checks ran in the repository working tree.
- `dotnet build TransportManager.sln` → PASS (0 warnings, 0 errors).
- `dotnet test TransportManager.sln` → PASS (109/109).
- `dotnet format TransportManager.sln --verify-no-changes` → PASS (exit 0).
- `npm run generate:api` → PASS. It regenerated `api-schema.d.ts` with the activity endpoint and `SessionLifetimeDto`. .NET 10 types `int32` as `number | string`, so the frontend converts with `Number()`.
- `npm run lint` → PASS.
- `npm test` → PASS (100/100), 10 consecutive full runs with 0 failures.
- Every frontend test in the five affected files run alone, 3 times each → PASS after two race fixes in tests:
  - **Sleep tests:** the wake interval's baseline was set after the simulated sleep.
  - **Throttle test:** the activity listeners were not yet attached.

  Both fixes add one `act` step before the action.
- `npm run build` (`check:api` + `tsc -b` + `vite build`) → PASS.
- **Mutation checks** (scratchpad script; each file backed up, mutated, tested, and restored, and checked identical afterwards). All 11 were caught in the final state:
  - **M1:** busy-loop guard removed. Caught after strengthening the test: the guard only matters once every deadline has passed, and a ticking clock is needed.
  - **M2:** warning lead hard-coded to 300 s.
  - **M3:** uncertain flag ignored.
  - **M4:** throttle not leading-edge.
  - **M5:** post-unmount clear removed.
  - **M6:** wake detection disabled.
  - **M7:** `refetchOnReconnect` restored to the default.
  - **M8:** Axios timeout removed.
  - **M9:** password-change exception removed.
  - **M10:** idempotent loss guard removed. Caught after adding the mandatory-page-plus-interceptor test.
  - **M11:** passive re-check renews.
- **The first mutation-run attempt** never executed. A stray `cat > "$TMPDIR/mutate.py"` waited for input until the job was killed. The empty file it created in `%TEMP%` was deleted. No source file was changed by that attempt.
- **Framework end-to-end session tests** (Playwright or similar) → NOT RUN. By user decision D5, this slice adds no E2E dependency. The full-app frontend tests are not end-to-end tests.
- **Manual browser verification** (the script below) → NOT RUN. It is for the user to run against the running app.

Artifacts written or overwritten:
- `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json` (ignored, by build);
- `TransportManager-be/TransportManager.Api/wwwroot/` (ignored, by `vite build`);
- `bin/` and `obj/`;
- temporary SQLite test databases (deleted by the factory);
- scratchpad files: the mutation script, file backups and a failed-run log.

### Manual test script

Run the backend with the short Development profile and the frontend dev server:

```bash
dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session
# in TransportManager-fe/
npm run dev        # open https://localhost:5173
```

Durations in this profile: idle 3 min, absolute 8 min, warning 1 min. In DevTools, keep **Network** open (filter `api/`) and **Application → Cookies → https://localhost:5173**, watching `__Host-TransportManager.Auth`.

0. **Defaults stay defaults.**
   - Start once with the default `https` profile (or F5) and sign in.
   - Network, `POST /api/auth/sign-in` response: `idleExpiresInSeconds: 1800`, `absoluteExpiresInSeconds: 28800`, `warningLeadSeconds: 300`.
   - Stop, then restart with `https-short-session`.
   - Sign in again: the response now shows `180`, `480`, `60`.
   - The cookie has no Expires value (session cookie).
1. **Activity renews.**
   - Click anywhere on the home page.
   - Network: `GET /api/auth/antiforgery` followed by `POST /api/auth/session/activity` → `200`, with `idleExpiresInSeconds: 180`, `Cache-Control: no-store` and a `Set-Cookie` for `__Host-TransportManager.Auth`. Application: the cookie value changes.
   - Click again within 60 s: no new `POST`.
   - Wait more than 60 s and click: a `POST` is sent immediately.
2. **A refetch alone does not renew.**
   - Don't touch the page. Switch to another window and back.
   - Network: `GET /api/auth/session` (visibility re-check) and possibly `GET /api/application/access` (focus refetch).
   - Neither has a `Set-Cookie`. `GET /api/auth/session` has `no-store`, and its `idleExpiresInSeconds` is lower than in step 1.
   - There is no `POST /api/auth/session/activity`.
3. **Idle warning and Continue.**
   - After the last click, wait 2 minutes without touching the page.
   - Network: one `GET /api/auth/session` (the check before the warning).
   - A dialog appears, titled **Sesija uskoro ističe zbog neaktivnosti**, with the text *„Sesija će isteći za 01:00. Da biste nastavili rad, kliknite na dugme Nastavi sesiju.“* The countdown decreases.
   - Click elsewhere on the page: no `POST`.
   - Click **Nastavi sesiju**: `POST /api/auth/session/activity` → `200` and the dialog disappears.
4. **Idle expiry.**
   - Don't touch anything for 3 minutes. The warning appears at 2:00.
   - At 3:00, the **Provera sesije** screen appears briefly, followed by `GET /api/auth/session` → `401`.
   - The login page shows *„Sesija je istekla ili više nije važeća. Izmene koje niste sačuvali su izgubljene. Prijavite se ponovo.“*
5. **Absolute warning without Continue.**
   - Sign in and note the time. Click on the page about once a minute (each click after more than 60 s sends a `POST`).
   - The last renewals before 8:00 show `idleExpiresInSeconds` equal to `absoluteExpiresInSeconds` (capped).
   - About 7:00 after sign-in, a dialog titled **Sesija uskoro ističe** appears, with *„Najduže dozvoljeno trajanje sesije ističe za 01:00. Sačuvajte svoj rad. Sesiju nije moguće produžiti; nakon isteka biće potrebno da se ponovo prijavite.“* There is no button.
   - Clicks send no `POST`.
   - At 8:00, the login page shows the `sessionExpired` notice from step 4.
6. **Two tabs, no false warning.**
   - Sign in in tab A. Open the same address in tab B (same session) and put the two windows side by side, so both are visible.
   - Work only in A: click about once a minute.
   - About 2 minutes after B's last request, B sends `GET /api/auth/session` (the pre-warning check). Because A renewed, B shows **no** warning.
   - When tab B comes to the front, it also sends `GET /api/auth/session` without showing a warning.
7. **Sign-out in another tab.**
   - In A, click **Odjavi se**: A shows the login page without a notice.
   - Bring B to the front: `GET /api/auth/session` → `401`. B shows the login page with the `sessionExpired` notice.
8. **Server stopped: notice, overlay, input preserved.**
   - Sign in and open **Promeni lozinku**. Type something in **Trenutna lozinka** without submitting.
   - Stop the backend (Ctrl+C).
   - Click on the page. `POST /api/auth/session/activity` (or the antiforgery GET) fails with a proxy error or 502/504. A banner appears: *„Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.“* with **Pokušaj ponovo**. The typed value is still there.
   - Wait until the local deadline passes (up to 3 minutes after the last successful renewal). The warning appears 1 minute before.
   - At the deadline, the **Provera sesije** screen appears with *„Veza sa serverom nije dostupna, pa nije moguće proveriti da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.“* and **Pokušaj ponovo**.
   - In Elements, `.session-content` has `inert` and `aria-hidden="true"`, and the password input is still in the DOM with the typed value.
9. **Server restarted: Retry.**
   - **(a) Restore before the deadline.** Repeat step 8 up to the banner, then restart the backend with the same profile within about 1 minute. Development data-protection keys persist, so the cookie stays valid. Click **Pokušaj ponovo** on the banner: `GET /api/auth/session` → `200`, the banner disappears, and the page and input are unchanged.
   - **(b) After the local deadline.** The server's idle period has also ended, so **Pokušaj ponovo** on the **Provera sesije** screen gives `GET /api/auth/session` → `401` and the login page with the `sessionExpired` notice. This is expected: only a server answer clears data. While the server stays down, Retry keeps the screen and the input.
10. **A mutation during an outage is not resent.**
    - On **Promeni lozinku**, fill in all three fields, stop the backend, and click **Promeni lozinku**.
    - The form shows *„Server nije dostupan ili nije odgovorio, pa nije poznato da li je lozinka promenjena. Ako vas aplikacija zatim obavesti da je sesija završena, prijavite se novom lozinkom.“*, and every field keeps its value.
    - Network: at most one failed request for this submit (the antiforgery GET, and the `POST /api/auth/password-change` only if it was reached).
    - Restart the backend and click **Pokušaj ponovo** on the connection banner, if shown: only GET requests are sent, and **no** `POST /api/auth/password-change`. Do not resubmit the form.
    - Optional: in another tab, click **Odjavi se**, then bring this tab to the front. The login notice is *„Sesija više nije važeća. Lozinka je možda promenjena — prvo pokušajte da se prijavite novom lozinkom, a ako to ne uspe, dosadašnjom.“*

### Acceptance criteria status

- A normal or restricted session expires after 30 minutes without genuine authenticated user activity → PASS. Evidence: backend `Reading_the_session_is_passive_…` and `Activity_renews_…` (restricted case); frontend "clears everything when the server confirms expiry", "also guards the restricted session".
- Genuine authenticated user activity renews the idle period while the session remains within its absolute lifetime → PASS. Evidence: backend `Activity_renews_…`, `Renewal_is_capped_…`; frontend "renews on the first interaction…".
- Merely leaving a tab open and passive background refresh do not renew the idle period → PASS. Evidence: backend passive-GET test; frontend "does not renew on an open tab, passive refetch or programmatic navigation"; mutation M11.
- Every session expires no later than eight hours after login regardless of activity or prior idle continuation → PASS. Evidence: backend `Renewal_is_capped_at_the_absolute_deadline_which_ends_every_session`, `SessionLifetimeRulesTests`.
- Five minutes before idle expiry, the user sees a countdown and can explicitly choose `Continue session` while the server still considers the session valid → PASS. Evidence: frontend "shows the idle warning…", "renews only through the explicit Continue action…", non-default lead test.
- Continuing an idle session renews only the idle period and never moves the eight-hour absolute deadline → PASS. Evidence: backend `Activity_renews_…` (absolute value keeps decreasing) and the cap test.
- Five minutes before absolute expiry, the user sees a countdown and a prompt to save work, with no option to extend the absolute deadline → PASS. Evidence: frontend non-default lead test (absolute part), "never offers continuation when the idle deadline is capped".
- If continuation reaches the server after the session has expired, no new authenticated session is silently created and the confirmed-loss behavior applies → PASS. Evidence: backend `Continuation_after_idle_expiry_creates_no_new_session`, revoked and late-renewal cases; frontend "applies confirmed loss when continuation reaches the server after the session ended".
- When the server confirms that authentication is invalid, the frontend immediately hides private content, clears authenticated identity, all private TanStack Query data, other private in-memory data, and unsaved private forms → PASS. Evidence: `SessionLoss.test.tsx` confirmed-loss group; mutations M5 and M10.
- Confirmed authentication loss returns the user to login with a clear message that the session expired or became invalid and that unsaved changes were not saved → PASS. Evidence: `loginNotices.sessionExpired` assertions across both new test files.
- Private data and drafts are not carried through the next login because another user may authenticate → PASS. Evidence: "removes identity, private data and unsaved forms and carries nothing into the next sign-in"; the existing sign-out tests still pass.
- A temporary network interruption or unavailable server preserves the current authenticated state and unsaved form in memory, displays a connection problem, and permits an explicit retry → PASS. Evidence: local-zero overlay test, connectivity group, uncertain-password group, bootstrap retry.
- Retrying after a connectivity failure does not automatically duplicate a state-changing request → PASS. Evidence: "retries only failed reads" (adapter counts: password-change POST stays at 1), the Continue failure test, the heartbeat failure test, the `online` test; mutation M7.
- The complete idle, absolute-expiry, continuation, confirmed-loss, and connectivity behavior is independently verifiable as one session-lifecycle slice → PASS for automated backend integration and full-app frontend verification. NOT VERIFIED for framework E2E (not run, D5) and for the manual script, which the user has not run yet.

### Scope check

The change stayed inside Slice 06.

Approved deviations, all confirmed by the user:
- the Slice 05 wording for network failures on password forms is replaced by the uncertain outcome (D7);
- a bootstrap connection failure now offers Retry instead of waiting forever (part of connectivity behaviour).

Intentionally left out:
- extending the absolute limit and Remember me;
- persisting drafts; offline use or replay;
- administrator session revocation;
- mapping `SQLITE_BUSY` to `503`;
- idempotency keys;
- BroadcastChannel;
- Playwright / E2E infrastructure.

### Remaining issues

- **Follow-up: E2E infrastructure (Playwright).** It is deliberately not added (D5). Framework E2E session tests are NOT RUN.
- **The manual browser script** above has not been run yet.
- **Sessions issued before this deploy** have no absolute deadline in their ticket, so they are rejected once and users must sign in again.
- **Sign-out after an uncertain password change.** A successful sign-out also shows the "password may have changed" notice, consistent with the DESIGN rule "any later session end, except a confirmed password change".
- **Overlay text when the re-check gets `500`.** If the re-check at the local deadline receives `500`, the screen shows the connection-problem text. The server could not confirm the session in that case either.

### Git state

- Working branch: `claude/auth-session-lifetime`.
- Base: `master` at `fb9c911717a19d6e53cd6d2502c0c977c981990e`.
- HEAD: `fb9c911717a19d6e53cd6d2502c0c977c981990e`, with no commits on the branch.
- The working tree contains only the slice changes listed above. No unrelated changes were present or preserved.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The only open items are the environmental and procedural limitations listed under Remaining issues: framework E2E is not part of this slice by user decision, and the manual script is for the user to run.

## Pass 2 - 2026-10-15 - correction

### Input

This pass corrects a defect the user found during manual browser testing, with the short-session profile (3 min / 8 min / 1 min). Review 1 had verdict `ACCEPT`; the user explicitly requested this pass.

The user observed `GET /api/auth/session` in the Network panel:
1. **At the idle warning point:** about 15 requests in quick succession. The first ones returned `idleExpiresInSeconds: 60`, equal to `warningLeadSeconds`, and then one returned `59`. The warning dialog flickered on and off.
2. **At local idle zero:** about 26 requests. All but the last returned `200` with `idleExpiresInSeconds: 0`, and the last one returned `401`. The check screen and the warning flickered before the login page appeared.
3. **At the absolute deadline:** 17 requests in the last second, and the 18th returned `401`. The same flicker.
4. **Two tabs:** in tab B, the idle warning flashed at the pre-warning point although tab A had renewed the session.

Also in scope, explicitly approved by the user: Review 1 **F1** (assert that interaction on the session-check screen does not renew) and **F2** (wait for concrete conditions instead of fixed 1 s advances).

Additions approved with the preview:
- a cap on the pre-warning check;
- a defined end state after the follow-up limit at local zero;
- a test that a visibility or `online` re-check showing renewal elsewhere removes an open warning.

### Root cause

All four symptoms come from `SessionLifetimeMonitor` in `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`.

**Defects 1–3: a re-check loop at rounded-down boundaries.** The pre-warning effect and the local-zero effect each guarded against repeating a check by comparing the time the previous check *started* with a moment derived from the *new* answer:
- `warningVerifiedAt.current >= warningStartsAt(phase, deadlines)`;
- `expiryCheckedAt.current >= expiry`.

The answer is converted into deadlines when the response is *received* (`toSessionDeadlines`, called from `src/api/authentication.ts`), which is after the check started. The server rounds down (a confirmed rule). So:
- an answer of exactly `warningLeadSeconds` places the new warning point at the receipt time;
- a `200` with `0` places the new deadline at the receipt time.

In both cases that moment is later than the stored start time, so the guard failed. The new `deadlines` object re-ran the effect, and it re-checked immediately. This repeated until the server's rounded value dropped (within at most about one second plus latency) or the server returned `401`.

The user's hypothesis is confirmed for 1–3. The tests below reproduce it: with 50 ms latency and real deadlines 500 ms past the reported whole seconds, the old code sent 10–11 checks at the warning point and 10 at zero.

There were three sources of flicker:
- `verifyingWarning` toggled on every pass, so the dialog appeared and disappeared.
- `checkingSession` toggled between passes, so the check screen alternated between „Provera sesije...“ and the connection-failure text.
- On the commit where the phase became `expired`, the zero check had not started yet: it starts in an effect after that commit. The check screen therefore rendered its Retry branch, with the connection-failure text, for one commit.

**Defect 4: the warning was shown before its check.** This has a different cause. The dialog was hidden only by `verifyingWarning`, and that was set inside the effect, which runs after the commit in which `isWarning` became true. The warning was therefore committed (and, in a browser, painted) before the check started, and removed once the check answered with the renewal. The tests reproduce the insertion (a MutationObserver records it). The roughly one-second duration the user saw was not reproduced in jsdom; there, the mechanism shows as one inserted and removed dialog.

### Implemented

The fix is in `SessionLifetimeMonitor` only. The rounding rule, the API contract and `docs/DESIGN.md` are unchanged; the fix implements D3 ("re-check before either warning and when the local deadline passes; at most one re-check at a time").

**Pre-warning check:**
- One check per warning approach.
- The monitor stores which warning's check has completed (`checkedWarning`). The dialog renders only for that warning, so it is never rendered while its check is in flight.
- An answer that still places the session within the warning shows the warning. It is not checked again, even though the rounded-down answer moves the warning point to the receipt time.
- The stored warning resets only when the phase leaves the warnings (renewal elsewhere, Continue, or expiry).
- A visibility or `online` re-check while the warning is open therefore no longer hides it again. One that shows renewal elsewhere still removes it.

**Cap:**
- If the pre-warning check has not answered within **5 s** (`warningCheckCapMs`), the warning is shown from the local deadline, the same as for a failed check.
- A late answer that shows a renewal still removes it.

**Local zero:**
- The first check runs at once.
- A `200` that still leaves the session at zero is checked again no sooner than **1000 ms after that answer was received**, using the new `SessionDeadlines.receivedAt`.
- There are at most **4 automatic checks** per zero episode: the first and up to three follow-ups.
- A connectivity failure adds no automatic check (unchanged behaviour). It waits for Retry, `online` or visibility.
- Because the server rounds down, the true remaining time at local zero is less than one second, so two checks are expected in practice: `200`/`0`, then `401`.

**End state after the limit:**
- If all four automatic checks answer `200`/`0`, private content stays hidden and inert behind the **Provera sesije** screen with **Pokušaj ponovo**.
- Only Retry, `online` and visibility re-check from then on.
- The connection-failure paragraph is shown only when there really was a connection problem. The server answered every time, so it is omitted. No new text was added.

**Check-screen text:**
- The screen shows „Provera sesije...“ unless a connection problem occurred or the automatic checks are used up. This covers the commit before the first check at zero and the wait between follow-ups.
- Retry also refreshes the evaluation time after its answer, like the other re-check paths.

### Changed files

Changed in this pass:
- `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`:
  - `warningVerifiedAt`, `expiryCheckedAt`, `verifyingWarning` and `warningStartsAt` are replaced by:
    - `checkedWarning` with the 5 s cap;
    - bounded, spaced zero checks (`expiryChecks`, `expiryCheckedFor`, `expiryChecksUsedUp`);
    - one shared passive `recheck` (visibility, `online`, wake, zero checks and Retry).
  - The check screen's text condition is changed as described above.
- `TransportManager-fe/src/utils/sessionDeadlines.ts`: `SessionDeadlines.receivedAt`, a local field and not part of the contract, set by `toSessionDeadlines`.
- `TransportManager-fe/src/utils/sessionDeadlines.test.ts`: the expected and literal deadline objects gain `receivedAt`. No assertion is changed or removed.
- `TransportManager-fe/src/test/sessionTestServer.ts`:
  - a request log with send time and reply (`requests`);
  - optional answer latency (`state.latencyMs`, default 0, so existing tests are unchanged);
  - `roundAway(ms)`, which places the real deadlines `ms` past the last reported whole seconds;
  - `handle`, the default reply that ignores overrides, used to release a held request;
  - `off(key)`.
- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`: the new tests, F1 and F2 (below).

Implementation record:
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.implementation.md`: this entry. Earlier entries are unchanged.

No backend file, `docs/DESIGN.md`, generated file or slice document changed in this pass. The Pass 1 slice changes are preserved as they were.

### Tests added or changed

In `src/components/SessionLifetimeMonitor.test.tsx`, a new group, "rounded-down boundaries" (9 tests). The fake server answers after 50 ms, and its real deadlines lie 500 ms past the whole seconds it last reported, so boundary values come from the server itself. Time advances in 50 ms steps, so the monitor reacts close to each moment, as in a browser; a single long advance is one `act` scope and commits only at its end.
- **(a) Idle warning point:** the server answers exactly `idleExpiresInSeconds: 60` (= lead). Exactly 1 GET; the dialog is inserted once and never removed.
- **(a) Absolute warning point:** the same, with `absoluteExpiresInSeconds: 300` (= lead) and idle capped.
- **(b) Idle zero:**
  - exactly 2 GETs: `200` with `idleExpiresInSeconds: 0`, then `401`, at least 1000 ms apart;
  - then the login page with `sessionExpired`;
  - neither the connection-failure text nor the Retry button is ever inserted.
- **(c) Absolute deadline:** as (b), with `200` `0`/`0`, then `401`.
- **Limit and end state:**
  - every check answers `200`/`0`; exactly 4 automatic GETs, each at least 1000 ms after the previous one;
  - then the check screen with Pokušaj ponovo and no connection-failure text; content inert and `aria-hidden`;
  - no GET in the next 5 minutes;
  - `online`, visibility and Retry each send exactly one more; no further automatic GET; no renewal.
- **(d) Second tab, renewed:** the check is held for under 2 s, which is shorter than the cap. No dialog is inserted while it is held; a renewal elsewhere happens and the check is released; no dialog is ever inserted; 1 GET.
- **(d) Second tab, not renewed:** held, then released within the cap. The dialog is inserted exactly once and never removed; 1 GET.
- **Cap:** the check is held. No warning at 4.9 s after it was sent; the warning appears at 5.1 s, well before the 30 s request timeout. A late answer showing renewal elsewhere removes it; 1 GET.
- **Open warning (item 3):** a visibility re-check without renewal keeps the dialog (not removed). An `online` re-check after a renewal elsewhere removes it. No renewal.

Review findings:
- **F1:** in "hides but keeps private content…", a click on the check screen and a key press send no `GET /auth/antiforgery` or `POST /auth/session/activity`, and the Retry click does not either.
- **F2:**
  - the throttle test waits until the monitor has registered its capturing `pointerdown` listener;
  - both sleep tests wait until it has registered its `visibilitychange` listener, which happens in the same effect, after the wake-check baseline is taken.

  These replace the fixed `clock.advance(1000)` steps.

No existing assertion was removed or loosened.

**RED evidence.** The new tests were run against the code before the fix. The log is in the scratchpad (`red-run.log`).
- **(a) idle:** 10 checks instead of 1. **(a) absolute:** 11 checks instead of 1.
- **(b) idle zero, (c) absolute zero:** 10 checks instead of 2 each.
- **Limit:** 51 checks; the old monitor reached the test's bound of 50 `200` answers and got `401`.
- **(d) renewed, (d) not renewed:** the dialog was inserted while the check was held (1 instead of 0).
- **Cap:** no warning, because the dialog stayed hidden for as long as the check was held.
- **Item 3:** passed on the old code. It is a regression guard, not a defect reproduction.

The first attempt did not count as RED: one long `clock.advance` let the server's 500 ms margin pass before React committed, so the server answered `59`. The 50 ms steps fixed the harness, and the failures then matched the observed defect.

After the first fix, mutation M20 exposed the one-commit Retry branch on entering zero. A Retry-button assertion was added to (b) and (c). It failed (1 insertion instead of 0) before the check-screen condition was changed, and passes after it.

### Verification performed

All checks ran in the repository working tree.
- `dotnet build TransportManager.sln` → PASS (0 errors). No backend code changed; this is the build required by AGENTS.md.
- `dotnet test TransportManager.sln` → PASS (109/109).
- `dotnet format TransportManager.sln --verify-no-changes` → PASS (exit 0).
- `npm run generate:api` → NOT RUN. There is no controller or DTO change; `check:api` inside `npm run build` confirms the generated file is current.
- `npx tsc -b` → PASS; `npm run lint` → PASS.
- `npm test` (`vitest run`) → PASS (109/109; 100 before this pass plus 9 new), 10 consecutive full runs after the final change, 0 failures.
- The two affected test files run alone, 3 times → PASS (45/45 each time).
- `npm run build` (`check:api` + `tsc -b` + `vite build`) → PASS (exit 0).
- **Mutation checks:** scratchpad `mutate.py`; each file was backed up, mutated, run against the full frontend suite, restored and verified byte-identical (SHA-256). All 15 were caught on the final code, and the suite passed 109/109 afterwards.
  - **Re-run from Pass 1:**
    - **M1:** busy-loop guard removed, caught by "waits without a busy loop…".
    - **M2:** warning lead hard-coded to 300 s.
    - **M4:** throttle not leading-edge.
    - **M6:** wake detection disabled.
    - **M11:** passive re-check renews.
  - **From Review 1:**
    - **M12:** heartbeat pause limited to the warnings, so it renews on the check screen. It survived in Review 1 and is now caught by F1 and the end-state test.
    - **M13:** heartbeat not paused during warnings.
  - **New in this pass:**
    - **M14:** pre-warning check repeated after every answer.
    - **M15:** follow-up spacing removed.
    - **M16:** follow-up limit removed.
    - **M17:** no follow-ups at zero.
    - **M18:** warning rendered before its check.
    - **M19:** cap raised to 30 s.
    - **M20:** connection text shown without a connection problem.
    - **M21:** check screen offers Retry whenever no request is in flight.
  - **Not repeated:** Pass 1 mutations M3, M5, M7, M8, M9 and M10 cover `AuthContext`, the query client, the Axios timeout and the password-change exception. This pass did not change any of them, and their tests passed unchanged in all 10 runs.
- **Manual browser verification** with the updated script below → NOT RUN. It is for the user to run.

Artifacts written or overwritten:
- `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json`, `bin/`, `obj/` (build);
- `TransportManager-be/TransportManager.Api/wwwroot/` (ignored, by `vite build`);
- temporary SQLite test databases (deleted by the factory);
- scratchpad files: `mutate.py`, `red-run.log`, `mutation-run.log`, `mutation-run-2.log`, `build.log`, `pass2.md`.

### Manual test script (changes to the Pass 1 script)

Steps 0–2 and 7–10 are unchanged. Replace steps 3–6 with the following.

Expected `GET /api/auth/session` counts: **warning point: exactly 1. Local zero (idle or absolute): normally 2 (`200` with 0 seconds, then `401`), at most 4, each at least 1 s after the previous answer.**

3. **Idle warning and Continue.**
   - After the last click, wait 2 minutes without touching the page.
   - Network: exactly **one** `GET /api/auth/session` (the check before the warning). It typically shows `idleExpiresInSeconds: 60` (equal to `warningLeadSeconds`), or `59`.
   - The dialog appears once and does not flicker. It is titled **Sesija uskoro ističe zbog neaktivnosti**, with *„Sesija će isteći za 01:00. Da biste nastavili rad, kliknite na dugme Nastavi sesiju.“* (or 00:59), and the countdown decreases.
   - Click elsewhere on the page: no `POST`.
   - Click **Nastavi sesiju**: `POST /api/auth/session/activity` → `200` and the dialog disappears.
4. **Idle expiry.**
   - Don't touch anything for 3 minutes. At 2:00, exactly one GET, and the warning appears once.
   - At 3:00, the **Provera sesije** screen appears, showing only „Provera sesije...“, with no **Pokušaj ponovo** button and no connection-failure text.
   - Network: normally **two** GETs: `200` with `idleExpiresInSeconds: 0`, then, at least 1 s later, `401`. At most 4.
   - The login page shows *„Sesija je istekla ili više nije važeća. Izmene koje niste sačuvali su izgubljene. Prijavite se ponovo.“*
5. **Absolute warning without Continue.** As in Pass 1, plus:
   - About 7:00 after sign-in: exactly one GET (`absoluteExpiresInSeconds: 60` or `59`), and the absolute warning appears once without flickering.
   - At 8:00: the check screen with „Provera sesije...“, normally two GETs (`200` with 0, then `401` at least 1 s later; at most 4), then the login page with the `sessionExpired` notice.
6. **Two tabs, no false warning.**
   - Same setup as in Pass 1. About 2 minutes after B's last request, B sends one `GET /api/auth/session`.
   - Because A renewed, B shows **no** warning, not even briefly.
   - If the server takes longer than 5 s to answer, B shows the warning from its local deadline and removes it when the answer shows the renewal.
   - When tab B comes to the front, it sends `GET /api/auth/session` without showing a warning.

### Acceptance criteria status

- A normal or restricted session expires after 30 minutes without genuine authenticated user activity → PASS. Evidence: Pass 1 backend tests (re-run, 109/109); frontend "clears everything when the server confirms expiry"; the new idle-zero test ends in confirmed loss.
- Genuine authenticated user activity renews the idle period while the session remains within its absolute lifetime → PASS. Evidence: backend renewal and cap tests; "renews on the first interaction…" (now waiting for its listener, F2); M4 caught.
- Merely leaving a tab open and passive background refresh do not renew the idle period → PASS. Evidence: the passive-GET backend test; "does not renew on an open tab…"; M11 caught; the new tests assert no renewal from re-checks.
- Every session expires no later than eight hours after login regardless of activity or prior idle continuation → PASS. Evidence: backend cap tests; new absolute-deadline test.
- Five minutes before idle expiry, the user sees a countdown and can explicitly choose `Continue session` while the server still considers the session valid → PASS. Evidence: the warning and continuation tests; new idle-boundary test (one check, shown once, not flickering); cap test.
- Continuing an idle session renews only the idle period and never moves the eight-hour absolute deadline → PASS. Evidence: backend `Activity_renews_…` and cap test (re-run).
- Five minutes before absolute expiry, the user sees a countdown and a prompt to save work, with no option to extend the absolute deadline → PASS. Evidence: non-default lead test; new absolute-boundary test.
- If continuation reaches the server after the session has expired, no new authenticated session is silently created and the confirmed-loss behavior applies → PASS. Evidence: backend continuation tests; "applies confirmed loss when continuation reaches the server after the session ended".
- When the server confirms that authentication is invalid, the frontend immediately hides private content, clears authenticated identity, all private TanStack Query data, other private in-memory data and unsaved private forms → PASS. Evidence: `SessionLoss.test.tsx` (unchanged, passing); the new zero tests end in confirmed loss.
- Confirmed authentication loss returns the user to login with a clear message that the session expired or became invalid and that unsaved changes were not saved → PASS. Evidence: `sessionExpired` assertions, including in the new zero tests.
- Private data and drafts are not carried through the next login → PASS. Evidence: `SessionLoss.test.tsx` confirmed-loss group (unchanged, passing).
- A temporary network interruption or unavailable server preserves the current authenticated state and unsaved form in memory, displays a connection problem, and permits an explicit retry → PASS. Evidence: the local-zero offline test (connection text still shown when there really is a connection problem); connectivity group; the new end-state test (content kept, Retry offered).
- Retrying after a connectivity failure does not automatically duplicate a state-changing request → PASS. Evidence: "retries only failed reads"; the Continue and heartbeat failure tests; F1 (no renewal from the check screen or Retry); M12 caught.
- The complete idle, absolute-expiry, continuation, confirmed-loss and connectivity behavior is independently verifiable as one session-lifecycle slice → PASS for backend integration and full-app frontend verification. NOT VERIFIED for framework E2E (not part of this slice, D5) and for the manual script, which the user has not yet re-run after this correction.

### Status of addressed findings

- **Defect 1 (re-check loop at the warning point):** FIXED. Tests: (a) idle and absolute. Mutation M14 caught.
- **Defect 2 (loop at idle zero):** FIXED. Tests: (b), and limit and end state. Mutations M15, M16, M17 caught.
- **Defect 3 (loop at the absolute deadline):** FIXED. Test: (c).
- **Flicker on the check screen:** FIXED. (b) and (c) assert that no connection text and no Retry button appear. Mutations M20 and M21 caught.
- **Defect 4 (warning shown before its check):** FIXED. Tests: (d) renewed and (d) not renewed. Mutation M18 caught.
- **Addition 1 (5 s cap):** DONE. Cap test; mutation M19 caught. This is not a change to a confirmed decision: the design shows the warning from the local deadline when the check fails, and a renewal elsewhere still removes it.
- **Addition 2 (end state after the limit):** DONE. Limit and end-state test.
- **Addition 3 (renewal elsewhere removes an open warning):** DONE. Open-warning test (`online`), plus the existing visibility test.
- **F1:** FIXED. Assertions added; M12 is now caught (it survived in Review 1).
- **F2:** FIXED. The fixed advances are replaced by waits for listener registration.

### Scope check

The change stayed inside Slice 06 and the user-approved correction contract. Nothing in the backend, the API contract, the rounding rule or `docs/DESIGN.md` changed.

User-visible changes beyond removing the loops and flicker:
- **End state after the automatic checks are used up** (four `200`/`0` answers, which a correct server should not produce): the check screen shows Pokušaj ponovo without the connection-failure paragraph, because there was no connection problem. The user approved defining this end state (addition 2).
- **The 5 s cap** (addition 1).

No new text was introduced.

Left out: Review 1 optional items O1–O5.

### Remaining issues

- **The manual browser script** (updated above) has not been re-run after this correction.
- **The one-second flash duration in defect 4** was not reproduced in jsdom. The mechanism (a commit before the check) is reproduced and fixed, and the new rule never renders the warning before its check answers or the 5 s cap passes. If the user still sees a flash in the browser, it has a different cause.
- **Idle-to-absolute warning switch:** if the pre-warning check reveals a different warning kind than the one it started for (for example, idle capped by the absolute deadline), a second check runs for the new kind. This is bounded at two checks and is not covered by a dedicated test.
- **A real connection problem before zero:** if a connection problem was already reported before local zero (for example, a failed heartbeat), the commit that enters zero shows the connection text and Retry until the zero check starts. That reflects a real connection problem and is the Pass 1 behaviour.
- **Carried over from Pass 1:** framework E2E is NOT RUN (D5); sessions issued before deploy are rejected once; the sign-out notice after an uncertain password change; and connection text when the zero check gets `500`. The last one is unchanged: `500` still sets the connection problem.

### Git state

- Working branch: `claude/auth-session-lifetime`.
- Base: `master` at `fb9c911717a19d6e53cd6d2502c0c977c981990e`.
- HEAD: `fb9c911717a19d6e53cd6d2502c0c977c981990e`, with no commits on the branch.
- The working tree contains only Slice 06 changes (Pass 1 plus this pass). No unrelated changes are present.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The open items are the user's manual re-run of the updated script and E2E, which is not part of this slice (D5).

## Pass 3 - 2026-10-19 - correction

### Input

The user re-ran the manual script after Pass 2. Steps 4, 6 and 10 were confirmed. In step 6, the activity `POST` came from the user's click inside window B, which is correct.

Step 5 showed a UX defect. Near the absolute deadline, the idle warning with **Nastavi sesiju** appeared for one to several seconds. It then disappeared and the absolute warning appeared.

The user asked for a correction pass with:
- a rule;
- boundary RED tests;
- a confirmed `docs/DESIGN.md` refinement;
- an updated step 5;
- re-verification, including a mutation that restores the old condition.

The preview was approved as proposed, including the DESIGN wording and the deviation described below. The user accepted the ±1 s known limit and asked that the warning kind not be locked.

### Root cause

The cause is in `sessionPhase` in `TransportManager-fe/src/utils/sessionDeadlines.ts`, as the user suspected:
- The absolute warning won only when `absoluteExpiresAt - now <= warningLead`.
- The idle warning started at `idleExpiresAt - warningLead`.

When the last renewal came shortly before the cap, the idle deadline was a gap `g` before the absolute one, with `0 < g < warningLead`. Then:
- the idle warning started first and lasted `g`;
- at `absoluteExpiresAt - warningLead` the kind changed to the absolute warning.

`SessionLifetimeMonitor` keeps one pre-warning check per warning kind (`checkedWarning`). The new kind therefore started a second check, and the dialog was hidden until that check answered: the gap, then the switch.

In production, with a 5-minute lead, this could offer Continue for up to 5 minutes although continuing could gain at most `g`.

The RED tests confirmed it: at gaps of 1 s and 59 s, the unit tests found `idle-warning` at the warning start, and the monitor tests saw 2 pre-warning checks instead of 1 (the switch).

### Implemented

New rule in `sessionPhase`:
- A warning applies from `min(idle, absolute) - warningLead`. The countdown runs to the earlier deadline, as before.
- Its kind is **absolute** when `absoluteExpiresAt - idleExpiresAt < warningLead`, otherwise **idle**.
  - Equal deadlines (gap 0) keep the absolute warning, as before.
  - A gap of exactly `warningLead` keeps the idle warning. That warning runs until idle expiry, and the absolute warning point is never reached first.
- The kind no longer changes within a warning. The Pass 2 rule of one check per warning therefore gives exactly one check, with no gap and no dialog switch.
- `SessionLifetimeMonitor` is unchanged. `nextPhaseChangeIn` is unchanged: its `absoluteExpiresAt - warningLead` moment may cause one re-evaluation that changes nothing.

### Changed files

Changed in this pass:
- `TransportManager-fe/src/utils/sessionDeadlines.ts`: `sessionPhase` uses the new kind rule.
- `TransportManager-fe/src/utils/sessionDeadlines.test.ts`: a new table test (5 gaps).
- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`: a new table test (5 gaps) in "rounded-down boundaries".

Confirmed design record:
- `docs/DESIGN.md`: one bullet in "Session lifecycle implementation (confirmed by the user in Slice 06)", after the deadline-conversion bullet, marked "Confirmed by the user on 2026-10-19":

  > The warning starts one warning lead before the earlier deadline. It is the absolute warning, without `Continue session`, when the absolute deadline is less than one warning lead after the idle deadline, including when they are equal. Otherwise it is the idle warning. The countdown runs to the earlier deadline.

  **Approved deviation.** The user asked for the bullet to be placed next to an existing "absolute warning wins when idle is capped" rule. `docs/DESIGN.md` had no such bullet; that rule existed only in code and in the Pass 1 record. The new bullet states both the equal-deadline behaviour and the refinement.

Implementation record:
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.implementation.md`: this entry. Earlier entries are unchanged.

Nothing else changed in this pass: no backend file, no generated file, no slice document, and no monitor code. The Pass 1 and Pass 2 changes are preserved.

### Tests added or changed

- **`sessionDeadlines.test.ts`**, "starts one … a lead before the earlier deadline …". Idle deadline 600 s, lead 60 s, absolute deadline 0 / 1000 / 59 999 / 60 000 / 61 000 ms later. Each case asserts:
  - `active` at 1 ms before the warning start;
  - the expected kind with `remainingMs` = lead at the warning start;
  - the same kind at every 500 ms to the end;
  - `remainingMs` 1 at 1 ms before expiry;
  - `expired` at the earlier deadline.
- **`SessionLifetimeMonitor.test.tsx`**, "shows one … warning, checked once and never switched …", gaps 0 / 1 / 59 / 60 / 61 s.
  - **Setup:** the short profile (lead 60 s) with the Pass 2 boundary server (50 ms latency, real deadlines 500 ms past the whole seconds it reports). The server's idle deadline is set the gap before its absolute one. A passive check brings the rounded-down values to the tab, and the test asserts that the reported gap is exact.
  - **Walk:** from 2 s before the warning to 1 s before expiry, in 100 ms steps.
  - **Assertions:** MutationObservers keyed on the exact dialog title prove that the expected dialog is inserted exactly once and never removed, and that the other dialog is never inserted. There is exactly one pre-warning GET. **Nastavi sesiju** is present only for the idle kind.
  - **Then:** the walk continues to the login page after expiry, and the counts are unchanged.

**RED evidence.** The new tests were run before the fix (scratchpad `red-run-3.log`):
- The unit tests for gaps of 1 s and 59 s failed: `idle-warning` at the warning start instead of `absolute-warning`.
- The monitor tests for gaps of 1 s and 59 s failed: 2 pre-warning checks instead of 1.
- Gaps of 0, 60 and 61 s passed on the old code. They guard behaviour that was correct and stays the same.
- The first attempt at this run stopped before running any test, with Vitest's "failed to find the current suite" in `src/test/setup.ts`, after 41 s of environment setup. An identical re-run was clean. It was a transient environment failure; no file changed in between.

No existing assertion was removed or loosened. The existing "prefers the absolute warning once the absolute deadline is within the lead" case (gap 10 s) still holds under the new rule.

### Verification performed

All checks ran in the repository working tree on 2026-10-19.
- `dotnet build TransportManager.sln` → PASS (0 warnings, 0 errors).
- `dotnet test TransportManager.sln` → PASS (109/109).
- `dotnet format TransportManager.sln --verify-no-changes` → PASS (exit 0).
- `npm run generate:api` → NOT RUN. There is no contract change; `check:api` inside `npm run build` passed.
- `npx tsc -b` → PASS; `npm run lint` → PASS.
- `npm test` → PASS (119/119: 109 after Pass 2 plus 10 new), 10 consecutive full runs, 0 failures.
- The two affected test files run alone, 3 times → PASS (55/55 each).
- `npm run build` → PASS (exit 0).
- **Mutation checks:** scratchpad `mutate.py`, run against the full suite, each file restored and verified byte-identical (SHA-256). All 16 were caught, and the suite passed 119/119 afterwards:
  - the Pass 2 set: M1, M2, M4, M6, M11, M12, M13 and M14–M21;
  - **M22:** the old condition restored (absolute warning only within a lead of the absolute deadline). Caught by the unit and monitor cases for gaps of 1 s and 59 s.
  - **Not repeated:** M3, M5 and M7–M10 from Pass 1 (`AuthContext`, query client, timeout, password-change exception). This pass did not change any of them, and their tests passed in all 10 runs.
- **Manual browser verification** of the updated step 5 → NOT RUN. It is for the user.

Artifacts written or overwritten:
- `openapi/TransportManager.Api.json`, `bin/`, `obj/` (build);
- `wwwroot/` (ignored, by `vite build`);
- temporary SQLite test databases (deleted by the factory);
- scratchpad files: `red-run-3.log`, `build-3.log`, `mutation-run-3.log`, `pass3.md`, and `mutate.py` (M22 added).

### Manual test script (changes)

Steps 0–4 and 6–10 are as in Pass 2. Replace step 5 with the following.

5. **Absolute warning without Continue.**
   - Sign in and note the time. Click on the page about once a minute; each click more than 60 s after the previous renewal sends a `POST`.
   - The last renewals before 8:00 show `idleExpiresInSeconds` equal to `absoluteExpiresInSeconds` (capped), or within 60 of it.
   - Then stop clicking. **Whenever the idle deadline is less than 60 s before the absolute one** (including equal), the warning that appears is the **absolute** warning from the start:
     - exactly one `GET /api/auth/session` at the warning point;
     - the dialog is titled **Sesija uskoro ističe**, with *„Najduže dozvoljeno trajanje sesije ističe za 01:00. Sačuvajte svoj rad. Sesiju nije moguće produžiti; nakon isteka biće potrebno da se ponovo prijavite.“* (the countdown runs to the earlier deadline);
     - there is no **Nastavi sesiju** button;
     - the dialog does not disappear, flicker, or change into the idle warning.
   - Clicks during the warning send no `POST`.
   - At the earlier deadline:
     - the **Provera sesije** screen shows only „Provera sesije...“;
     - normally two GETs (`200` with 0, then `401` at least 1 s later), at most 4;
     - then the login page with the `sessionExpired` notice.
   - Optional contrast: if you stop clicking while the idle deadline is 60 s or more before the absolute one, the **idle** warning with **Nastavi sesiju** appears instead, and it stays the idle warning until idle expiry.

### Acceptance criteria status

- A normal or restricted session expires after 30 minutes without genuine authenticated user activity → PASS. Evidence: backend tests (109/109); Pass 2 idle-zero test; the idle-gap cases (60 s, 61 s) end in confirmed loss.
- Genuine authenticated user activity renews the idle period while the session remains within its absolute lifetime → PASS. Evidence: backend renewal and cap tests; the throttle test; M4.
- Merely leaving a tab open and passive background refresh do not renew the idle period → PASS. Evidence: backend passive-GET test; "does not renew on an open tab…"; M11.
- Every session expires no later than eight hours after login regardless of activity or prior idle continuation → PASS. Evidence: backend cap tests; the absolute-gap cases end in confirmed loss.
- Five minutes before idle expiry, the user sees a countdown and can explicitly choose `Continue session` while the server still considers the session valid → PASS. Evidence: warning and continuation tests; gap 60 s and 61 s cases (idle warning with Continue for the whole lead).

  Refinement confirmed by the user: when the absolute deadline is less than one lead after the idle one, Continue is not offered, because it cannot gain a full lead.
- Continuing an idle session renews only the idle period and never moves the eight-hour absolute deadline → PASS. Evidence: backend `Activity_renews_…` and cap test.
- Five minutes before absolute expiry, the user sees a countdown and a prompt to save work, with no option to extend the absolute deadline → PASS. Evidence: non-default lead test; Pass 2 absolute-boundary test; gap 0, 1 and 59 s cases (absolute warning from the start, no Continue, never switched).
- If continuation reaches the server after the session has expired, no new authenticated session is silently created and the confirmed-loss behavior applies → PASS. Evidence: backend continuation tests; "applies confirmed loss when continuation reaches the server after the session ended".
- When the server confirms that authentication is invalid, the frontend immediately hides private content, clears authenticated identity, all private TanStack Query data, other private in-memory data and unsaved private forms → PASS. Evidence: `SessionLoss.test.tsx` (unchanged, passing).
- Confirmed authentication loss returns the user to login with a clear message that the session expired or became invalid and that unsaved changes were not saved → PASS. Evidence: `sessionExpired` assertions.
- Private data and drafts are not carried through the next login → PASS. Evidence: `SessionLoss.test.tsx` confirmed-loss group.
- A temporary network interruption or unavailable server preserves the current authenticated state and unsaved form in memory, displays a connection problem, and permits an explicit retry → PASS. Evidence: local-zero offline test; connectivity group; Pass 2 end-state test.
- Retrying after a connectivity failure does not automatically duplicate a state-changing request → PASS. Evidence: "retries only failed reads"; the Continue and heartbeat failure tests; F1; M12.
- The complete idle, absolute-expiry, continuation, confirmed-loss and connectivity behavior is independently verifiable as one session-lifecycle slice → PASS for backend integration and full-app frontend verification. NOT VERIFIED for framework E2E (D5) and for the manual re-run of the updated step 5.

### Status of addressed findings

- **Step 5 defect** (idle warning with Continue shown first, then a gap, then the absolute warning): FIXED. Evidence: the unit and monitor gap tests; M22 caught.
- **Required test gaps** 0, 1 s, just under the lead (59 s; 59 999 ms in the unit test), exactly the lead, and above the lead: DONE.
- **DESIGN refinement:** DONE, with the approved deviation above.
- **Step 5 of the manual script:** UPDATED.

### Scope check

The change stayed inside Slice 06 and the approved correction. It is a confirmed refinement of user-visible warning behaviour, recorded in `docs/DESIGN.md`. The backend, the API contract and the rounding rule did not change.

### Known limits

- **A gap within ±1 s of the warning lead (accepted by the user on 2026-10-19).** The server rounds the idle and absolute remaining times down independently. The gap the tab computes can therefore differ from the true gap by less than one second. When the true gap is within about one second of the lead, the answer to the pre-warning check can move the computed gap across the boundary. The warning kind can then change once, with one more pre-warning check and one dialog switch. The user accepted this and asked that the warning kind not be locked. **A reviewer should not treat this as a new defect.** The test gaps are exact whole seconds and do not cover this window.

### Remaining issues

- **The updated step 5** has not been re-run in the browser.
- **Carried over:**
  - framework E2E is NOT RUN (D5);
  - the defect 4 flash duration from Pass 2 was not reproduced in jsdom (the user found step 6 fine in the retest);
  - sessions issued before deploy are rejected once;
  - the sign-out notice after an uncertain password change;
  - connection text when the zero check gets `500`.

### Git state

- Working branch: `claude/auth-session-lifetime`.
- Base: `master` at `fb9c911717a19d6e53cd6d2502c0c977c981990e`.
- HEAD: `fb9c911717a19d6e53cd6d2502c0c977c981990e`, with no commits on the branch.
- The working tree contains only Slice 06 changes (Passes 1–3). No unrelated changes are present.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The open items are the user's browser re-run of step 5, and E2E, which is not part of this slice (D5).
