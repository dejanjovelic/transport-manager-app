# Review record — Slice 06: Enforce and communicate session lifetime

## Review 1 - 2026-10-15 - ACCEPT

- Base commit: `fb9c911717a19d6e53cd6d2502c0c977c981990e` (`master`).
- HEAD reviewed: `fb9c911717a19d6e53cd6d2502c0c977c981990e`. The branch `claude/auth-session-lifetime` has no commits; the slice is entirely uncommitted.
- Implementation-record pass reviewed: Pass 1 - 2026-10-15 - initial.

### Verdict

**ACCEPT.**

No defects or authoritative violations were found. All 14 acceptance criteria are met, and each one is backed by tests that were re-run independently.

Mutation testing was re-run from scratch in an isolated copy: 30 mutations, covering every area the reviewer was asked to check (M1, M10, the renewal cap, the passive GET and the others). One mutation exposed a small test gap (F1, P3): nothing tests that the heartbeat is paused while the session-check screen is shown. The code does this correctly, and the confirmed rule is enforced in the code, so the gap does not block acceptance. It should be closed in a follow-up.

### Findings

#### Required findings

None blocking.

**F1 — P3 Verification gap — Pausing the heartbeat while the session-check screen is shown is untested.**
- **Requirement.** `docs/DESIGN.md` (Slice 06): "While a warning or the session check is displayed, interaction does not renew; only `Continue session` does."
- **Implementation.** Correct. [SessionLifetimeMonitor.tsx](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx), in `onActivity`, ignores any phase other than `active`, and that includes `expired`.
- **Evidence.** Mutation M12 limited the pause to the two warning phases, so the heartbeat could renew on the session-check screen. The mutation survived both `SessionLifetimeMonitor.test.tsx` and `SessionLoss.test.tsx`. The local-zero tests click `Pokušaj ponovo`, but they never assert that `POST /auth/session/activity` stays at 0. The warning half of the rule is covered (M13 was caught).
- **Smallest correction.** One assertion in an existing local-zero test: after interaction on the check screen, the activity call count stays unchanged.

**F2 — P3 Verification gap (test hygiene) — Two flake fixes in new tests wait a fixed fake-time step, not for a concrete condition.**
- **Where.** `SessionLifetimeMonitor.test.tsx`:
  - the throttle test: `await clock.advance(1000)` before the first click;
  - both sleep tests: `await clock.advance(1000)` before `clock.sleep(...)`.
- **Assessment.** Fake timers make these steps deterministic, and they do not weaken any assertion: the throttle baseline is `null`, so the first click must still renew, and the wake test still needs the jump to be detected. But they flush effects by advancing time instead of waiting for "listeners attached" or "wake baseline set". This does not meet the letter of the request ("must wait for a concrete condition, not a fixed delay").
- **Pre-existing tests.** All four meet the request; see the Tests section.
- **Smallest correction.** Optional: replace each step with an explicit effect flush (`await act(async () => {})`), or wait for an observable sign that the monitor is mounted.

#### Optional improvements

**O1 — Clearing the uncertain-password flag after a later `200` (item 8). This needs a design-record change, so it is not recommended as an implementation-only fix.**
- **Current behaviour.** The flag lives in `AuthContext` as `passwordUncertain`. Both forms set it through `markPasswordOutcomeUncertain`. It is cleared only by `confirmLoss` and `signIn`. This matches the confirmed rule "Until the session ends, any later session end … shows `sessionEndedPasswordMaybeChanged`". Clearing it on a later `200` would therefore contradict that wording, and `docs/DESIGN.md` would have to change first.
- **Merit.** Stamp validation runs on every request (`ValidationInterval = 0`). An authenticated `200` therefore proves the stamp was not rotated, so the change was not applied at the moment that request was validated.
- **Race to handle if adopted.** The flag may be cleared only by a `200` to a request **sent after** the failure was observed. Even then, the change request may still be running on the server (for example, a proxy dropped the connection while the backend continued, or SQLite retries were still in progress). A `200` processed just before that commit would clear the flag wrongly. A safe version would need a version or timestamp check, and possibly a short grace period.
- **Conclusion.** It is a small usability gain that requires changing a confirmed decision. Keep the current behaviour unless the user wants to revisit D7.

**O2 — `settleFailure` treats every failure other than `401` as a connection problem.**
- **Where.** In [AuthContext.tsx](../../../../TransportManager-fe/src/context/AuthContext.tsx), a `500`, `400` or `403` on the heartbeat, on `Continue session`, or on any passive re-check sets `connectionProblem`. That shows "Veza sa serverom nije dostupna…".
- **Design.** D4 lists only "no response, timeout, 502–504" as connectivity failures. `isConnectivityFailure` already encodes that list, but `settleFailure` does not use it.
- **Impact.** The text is misleading in rare cases, for example a stale anti-forgery token giving `400` on the activity call. No state is lost and nothing is resent.
- **Accepted part.** The user already accepted this behaviour for a `500` on the zero-time check. A `500` on the bootstrap check similarly shows the "unreachable" screen.

**O3 — A heartbeat running alongside a password-form submit could replace the `passwordChanged` notice.**
- **Mechanism.** The pointerdown or keydown that submits a password form can also start a renewal, once the throttle window has passed.
- **Race.** Suppose the server commits the password change before it processes the activity `POST`, and the `401` for the activity call reaches the browser before the `204`. The interceptor then calls `confirmLoss("sessionExpired")`. The user sees "session expired, unsaved changes lost" instead of "Lozinka je uspešno promenjena".
- **Likelihood.** Low: the activity request starts first and is cheap, while the change request hashes a password. A possible fix is to suppress the heartbeat while a password change is in flight, or to let a later `passwordChanged` replace the notice.

**O4 — The host-level assertion in `Invalid_development_durations_fail_at_startup` is generic.**
- The assertion is `Assert.ThrowsAny<Exception>(() => factory.Server)`. The cause is proved only on a separately built service container.
- That combination is adequate. Asserting on the inner `OptionsValidationException` from the host would tie the two together.

**O5 — Not a defect: `no-store` is missing on a `401` rejected by the authorization filter.**
- That `401` is produced before the action runs, so it does not carry `Cache-Control: no-store`.
- The body is empty and a `401` is not cacheable by default. The design's "both endpoints send no-store" is met for every response that the action produces.

### Acceptance criteria

1. **A normal or restricted session expires after 30 minutes without genuine activity — PASS.**
   - Implementation: the sign-in properties set `ExpiresUtc = now + IdleTimeout`, and the cookie handler enforces it with the injected `TimeProvider`.
   - Verification:
     - the backend tests `Reading_the_session_is_passive_and_the_cookie_handler_expires_the_idle_ticket` and `Activity_renews_…` (both the normal and the restricted case);
     - frontend "also guards the restricted session" and "clears everything when the server confirms expiry";
     - mutations B1 and B2 (item 2, below).

2. **Genuine activity renews the idle period within the absolute lifetime — PASS.**
   - Implementation: `RenewSessionAsync` → `TryRenewIdlePeriod`, which reissues the same principal.
   - Verification: `Activity_renews_…` (`200`, a new cookie, `no-store`, the Debug log, survival at +49 min and `401` at +51 min); the frontend leading-edge throttle test; M4 caught.

3. **Leaving a tab open and passive refresh do not renew — PASS.**
   - Implementation: `GET /api/auth/session` only reads the ticket. The frontend renews only on pointerdown, keydown and popstate.
   - Verification: the passive-GET test (no ticket is issued, and idle drops 600 → 600 across two reads); "does not renew on an open tab, passive refetch or programmatic navigation"; mutations B4, M11 and M14 all caught.

4. **Every session ends no later than 8 hours after sign-in — PASS.**
   - Implementation: the absolute deadline is stored in the protected ticket. `OnValidatePrincipal` rejects a ticket at or past it, or without it. Renewal is capped at the absolute deadline.
   - Verification:
     - `Renewal_is_capped_…`: renewing every 25 minutes ends with idle = absolute = 300 s, then `401` at exactly 8 h, and a late renewal gives `401` with no cookie;
     - mutations B3, B3b and B7.
   - The B7 result matters. At exactly 8:00 the cookie handler still **accepts** the ticket, because its check is a strict `<`. Only our absolute check rejects it, so the integration test does exercise that wiring.
   - The no-deadline branch is unit-tested in `SessionLifetimeRulesTests`, and it goes through the same call.

5. **Idle warning 5 minutes before expiry, with `Continue session` while still valid — PASS.**
   - Implementation: `SessionLifetimeMonitor`, with the lead time taken from `warningLeadSeconds`.
   - Verification: warning at exactly 25:00 with a moving countdown; a non-default 60 s lead (M2 caught); "renews only through the explicit Continue action".

6. **Continuation renews only the idle period and never moves the absolute deadline — PASS.**
   - Verification: `Activity_renews_…` (absolute = 8 h − 20 min after the renewal); mutation B3b caught.

7. **Absolute warning with a save-work prompt and no extension — PASS.**
   - Verification: the non-default-lead test (absolute part) and "never offers continuation when the idle deadline is capped".

8. **Continuation after expiry creates no new session and applies confirmed loss — PASS.**
   - Verification: `Continuation_after_idle_expiry_creates_no_new_session`, the revoked-session case and the late-renewal case (each `401` with no cookie); frontend "applies confirmed loss when continuation reaches the server after the session ended".

9. **On confirmed loss: private content hidden, and identity, query data, other in-memory data and unsaved forms cleared — PASS.**
   - Implementation: one idempotent `confirmLoss`, plus a second clear after the private pages unmount.
   - Verification: the `SessionLoss.test.tsx` confirmed-loss group; mutations M5, M10 and M21 caught.

10. **Login shows a clear expired/invalid message saying unsaved changes were lost — PASS.**
    - Verification: `loginNotices.sessionExpired` is asserted across both new test files, and the text matches DESIGN.

11. **Nothing carries over to the next sign-in — PASS.**
    - Verification: "removes identity, private data and unsaved forms and carries nothing into the next sign-in"; the existing sign-out tests.

12. **A network or server outage keeps state and input, shows the problem and allows retry — PASS.**
    - Verification:
      - the local-zero overlay test (content kept mounted, `inert` and `aria-hidden`, the input survives Retry; M15 and M16 caught);
      - the connectivity group;
      - bootstrap Retry.

13. **Retry never automatically repeats a state-changing request — PASS.**
    - Verification:
      - "retries only failed reads" (the password-change `POST` count stays at 1);
      - the Continue failure test and the heartbeat failure test;
      - `refetchOnReconnect: false`.
    - Mutations M17 and M20 were caught. M7 (refetch on reconnect) was not re-run here; the `online` test asserts the configured value directly.

14. **The whole lifecycle is independently verifiable as one slice — PASS, with one part NOT VERIFIED.**
    - PASS for the backend integration tests and the full-app frontend tests, which were reproduced here.
    - Framework end-to-end tests: NOT RUN, accepted by decision D5 (Playwright follow-up).
    - Manual browser script: NOT RUN.

### Item-by-item results for the requested checks

**1. Confirmed decisions versus the code. All match:**
- Only `POST session/activity` renews.
- `GET session` is passive.
- Renewal is capped at the absolute deadline, which is fixed at sign-in.
- Both endpoints have `[ResponseCache(NoStore = true)]`.
- `[ValidateAntiForgeryToken]` gives `400`, and the session is unchanged (tested; B5 caught).
- `SlidingExpiration = false` is explicit.
- `AllowRefresh = false` is set in `CreateSignInProperties` and kept through renewal, because the same properties object is reissued.
- `ShouldRenew = false` is still set.

  On B10: setting `SlidingExpiration = true` on its own survives the tests. That is expected defence in depth, because `AllowRefresh = false` and `ShouldRenew = false` still block sliding. B11, which removes all three together, is caught.

  Only sign-in and the activity endpoint issue tickets; the mandatory change, the voluntary change and sign-out all sign out.

**2. The cookie handler uses the injected `TimeProvider`. Verified:**
- **B1.** Our own absolute check in `OnValidatePrincipal` and the idle check in `TryRenewIdlePeriod` were both disabled. The +31 min test still got `401` (it SURVIVED, as expected).
- **B2.** The test factory was changed to stop injecting the `TimeProvider` into the cookie options. The same test failed.

Together these show that the handler's own expiry check, driven by the injected clock, rejects the ticket. The production code reads the same clock (`Options.TimeProvider ?? TimeProvider.System`) in the service and in the event.

**3. No-deadline rejection and the renewal cap.** Verified; see criterion 4. The renew-every-25-minutes test reaches `401` at 8 h.

**4. Development-only durations.**
- The `https-short-session` profile is added. The `https` profile is unchanged in the diff.
- These tests are all in `Tests/TransportManager.Api.Tests/Controllers/SessionLifetimeTests.cs`:
  - `Development_honours_configured_durations`;
  - `Other_environments_ignore_configured_durations` (Production and Staging);
  - `Invalid_development_durations_fail_at_startup` (three invalid orderings).
- Mutations B8 and B9 were caught.

**5. Frontend timing and activity rules.**
- Server lead time used: M2 caught.
- Leading-edge 60 s throttle: M4 caught.
- Programmatic navigation does not count: M14 caught.
- Heartbeat paused during a warning: M13 caught. **Not tested while the check screen is shown: M12 survived (F1).**
- Sleep/wake re-check: M6 caught.

**6. Local zero with no server answer.**
- Content stays mounted, `inert` and `aria-hidden`, and the input survives: M15 and M16 caught.
- One re-check in flight: M17 caught.
- No storm: M1 caught.
- M18 (removing the `expiryCheckedAt` guard) survived as an **equivalent mutant**. The expiry effect only re-runs when `deadlines`, `hidden` or `recheckSession` change, and none of them change after a failed check. "re-checks only on retry, reconnect and visibility" would catch an actual storm, since it asserts a flat count over 10 minutes.

**7. One `confirmLoss(notice)` for every path.**
- The interceptor plus `confirmedLossExceptions` cover sign-in, sign-out and the voluntary change. Each exception's caller ends the session through `confirmLoss`; sign-in creates no session to clear.
- Two concurrent `401`s cause one loss: M10 caught.
- A late response does not refill the cache, and the second clear after unmount is needed: M5 caught.
- Emptying the exception list: M19 caught.

**8. Uncertain-password flag.** It lives in `AuthContext` and covers both forms (M3 caught). Clearing it on a later `200`: see O1.

**9. Flake-fix waits.** Pre-existing tests compared with `fb9c911`:
- In `App.test.tsx`, three assertions now use `waitFor(<exact call count>)`, then one `act` microtask flush, then re-assert the same exact count:
  - "allows a normal session into the private application shell" (via `expectAccessCheckedOnce`);
  - "does not restore the previous user's data after another user signs in";
  - the login-page bootstrap race test (via `expectAccessCheckedOnce`).

  Each waits for a concrete condition. A jump to two calls would still fail, and the final check comes later than the original synchronous one, so the assertions are **not weakened**.
- The fourth, in `PrivateHomePage.test.tsx`, is not a wait. It finds the alert by its text, because a second `role=alert` (the connection notice) now appears. It still asserts `role="alert"`.
- The new tests' fixed `clock.advance(1000)` steps are covered in F2.
- No pre-existing test was deleted: `App.test.tsx` has 17 tests before and after, `PasswordChangePage.test.tsx` 10 and 10.

**10. Mutations re-run from scratch.**
- Run in an isolated copy: 30 mutations, 12 backend and 18 frontend. Each edit had to match exactly once, otherwise it was reported as not applied (none were).
- Results: 26 caught; B1 survived as intended; B10 and M18 are equivalent mutants (explained above); M12 is a real gap (F1).
- Every mutated file was restored and hash-checked, and the copy was compared with the working tree afterwards (identical).

**11. Slice 05 tests.**
- The voluntary network test asserts the uncertain text, exactly one change request (`changeRequests(adapter)` has length 1), and all three preserved inputs.
- The mandatory network test (Slice 03, in `App.test.tsx`) asserts the uncertain text, both preserved inputs and `toHaveBeenCalledOnce`.
- No test was deleted. The `500` path still shows "Lozinka nije promenjena…" (`PasswordChangePage.tsx:57`).

**12. `api-schema.d.ts` is generated.**
- `npm run check:api` passed.
- `npm run generate:api` was run in the isolated copy after its own `dotnet build`. The output is **byte-identical** to the working-tree file.

**13. Commit proposal.** Based on `git status --untracked-files=all`; see the Handoff.

### Tests and verification

**What the tests prove**
- Server-side idle expiry, the passive GET, renewal, the cap, the absolute boundary, CSRF, anonymous and revoked cases, and the environment gating of durations, all through the real HTTP pipeline with controllable time.
- Frontend phase timing, continuation, other-tab re-checks, local-zero hiding, the loss and connectivity taxonomy, and the uncertain password outcome, all against a fake server that keeps deadlines.

**What they do not prove**
- Real browser behaviour: whether `performance.now()` stalls during sleep, real `inert` semantics, cookie handling over the Vite proxy.
- F1.
- O3 (the race).

**Independently reproduced** (in an isolated copy of the tracked and untracked files, with `node_modules` copied in):
- `dotnet build TransportManager.sln`: PASS, 0 errors.
- `dotnet test TransportManager.sln`: PASS, 109/109.
- `npm run check:api`: PASS. `npm run generate:api`: byte-identical output.
- `npm run lint`: PASS.
- `npx vitest run`: PASS, 100/100 (one full run).
- `npm run build`: PASS.
- The 30 mutation runs above.

**Reported by the implementer but not reproduced**
- `dotnet format --verify-no-changes`.
- 10 consecutive frontend runs, and 3× per file.
- The implementer's own mutations M7 (refetch on reconnect), M8 (timeout) and M9. M19 here is close to M9.

**Required checks not run**
- Framework end-to-end tests (accepted, D5).
- The manual browser script.

**Where the checks ran and what they created**
- Location: `C:\Users\Dejan\AppData\Local\Temp\claude\c--Projekti-TransportManager-TransportManager-be\8ab643b5-6ddd-4549-8464-ecd87707d44f\scratchpad\iso`, plus the mutation script and logs in `...\scratchpad\tools`.
- Created inside the copy: `bin/` and `obj/`, `openapi/TransportManager.Api.json`, `wwwroot/`, the vitest cache in the copied `node_modules`, and temporary SQLite test databases (deleted by the factory).
- Nothing was written to the repository working tree except this review record. `git status` still shows 45 entries (27 modified, 18 untracked), and HEAD is unchanged.
- The scratchpad copy is left in place; it is session-temporary.

### Scope assessment

The change stays within Slice 06.

**Necessary supporting work**
- the shared `createQueryClient`;
- the factory's `configurationOverrides` parameter;
- the extended exact-shape DTO test;
- `LoginPage` switched to the `passwordChanged` notice key;
- the `SignOutButton` comment.

**Approved deviations** (recorded in DESIGN)
- The Slice 05 network-failure wording is replaced by the uncertain outcome (D7).
- A bootstrap connection failure now offers Retry.

No unrelated refactoring was found, and no unrequested endpoint was added. `POST session/activity` was approved in D2.

### Completion-report assessment

**Accurate**
- The changed-file list matches `git status` exactly: 27 modified and 18 untracked, the record included.
- The decisions D0–D7 match `docs/DESIGN.md`.
- The test counts match (109 backend, 100 frontend).
- The `Ticket expired` evidence is confirmed by B1 and B2.
- The schema is generated.
- The git state is correct: base `master` at `fb9c911`, no commits.

**Imprecise**
- "All 11 were caught": the reproduced equivalents agree, but the set had no mutation for the heartbeat pause on the check screen (F1).
- "Both fixes add one `act` step": they add a fixed fake-time advance (F2).
- "three … assertions" plus the `PrivateHomePage` change: the brief counted four pre-existing tests. The four are those three plus the `PrivateHomePage` change, which is a query change, not a wait.

**Disclosed honestly**
- The failed first mutation attempt.
- Framework E2E and the manual script not run.
- Old sessions rejected once at deploy.
- A `500` at zero showing the connection screen.

### Handoff

**Ready to accept and proceed.** Recommended follow-up, not blocking: add the F1 assertion. Optionally tidy F2.

**Commit proposal.** Include exactly these paths.

Backend:
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`
- `TransportManager-be/TransportManager.Api/Properties/launchSettings.json`
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/CurrentSessionDto.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/SessionLifetimeDto.cs`
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/Models/SessionLifetimeOptions.cs`
- `TransportManager-be/TransportManager.Api/Services/SessionLifetime.cs`
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`

Backend tests:
- `Tests/TransportManager.Api.Tests/Controllers/AuthenticationControllerTests.cs`
- `Tests/TransportManager.Api.Tests/Controllers/SessionLifetimeTests.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`
- `Tests/TransportManager.Api.Tests/Services/SessionLifetimeRulesTests.cs`

Frontend:
- `TransportManager-fe/src/App.test.tsx`
- `TransportManager-fe/src/api/api.ts`
- `TransportManager-fe/src/api/authentication.ts`
- `TransportManager-fe/src/api/generated/api-schema.d.ts`
- `TransportManager-fe/src/api/queryClient.ts`
- `TransportManager-fe/src/api/requestFailure.ts`
- `TransportManager-fe/src/components/ConnectionNotice.tsx`
- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`
- `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`
- `TransportManager-fe/src/components/SignOutButton.tsx`
- `TransportManager-fe/src/context/AuthContext.tsx`
- `TransportManager-fe/src/context/AuthContextDefinition.ts`
- `TransportManager-fe/src/context/SessionLoss.test.tsx`
- `TransportManager-fe/src/main.tsx`
- `TransportManager-fe/src/pages/LoginPage.tsx`
- `TransportManager-fe/src/pages/PasswordChangePage.test.tsx`
- `TransportManager-fe/src/pages/PasswordChangePage.tsx`
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`
- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`
- `TransportManager-fe/src/routes/AuthRoutes.tsx`
- `TransportManager-fe/src/routes/loginNotices.ts`
- `TransportManager-fe/src/styles/main.scss`
- `TransportManager-fe/src/test/renderApp.tsx`
- `TransportManager-fe/src/test/sessionFixtures.ts`
- `TransportManager-fe/src/test/sessionTestServer.ts`
- `TransportManager-fe/src/utils/passwordChangeOutcome.ts`
- `TransportManager-fe/src/utils/sessionClock.ts`
- `TransportManager-fe/src/utils/sessionDeadlines.test.ts`
- `TransportManager-fe/src/utils/sessionDeadlines.ts`

Docs:
- `docs/DESIGN.md`
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.implementation.md`
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.review.md`

**Do not include**
- Nothing unexpected was found: no tracked or untracked file outside the list above.
- Ignored files stay out: `.vs/`, `.claude/settings.local.json`, `TransportManager-be/.claude/settings.local.json`, `bin/` and `obj/`, `node_modules/`, `openapi/`, `wwwroot/`.

**Suggested commit message**

```
feat(auth): enforce and communicate session lifetime

Enforce a 30-minute idle period renewed only by POST /api/auth/session/activity
and a non-renewable 8-hour absolute lifetime stored in the protected ticket.
GET /api/auth/session is passive; both endpoints send no-store.

Frontend: idle and absolute warnings with server-provided lead, explicit
continuation, leading-edge activity heartbeat, passive re-checks (pre-warning,
visibility, online, wake), private content hidden but kept at local zero,
one idempotent confirmed-loss clear for every 401 path, and connectivity
failures that keep state and never resend mutations.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

## Review 2 - 2026-10-19 - ACCEPT

- Base commit: `fb9c911717a19d6e53cd6d2502c0c977c981990e`.
- HEAD reviewed: `fb9c911717a19d6e53cd6d2502c0c977c981990e`, on branch `claude/auth-session-lifetime` with no commits; the slice is entirely uncommitted.
- Implementation-record passes reviewed: Pass 2 - 2026-10-15 - correction, and Pass 3 - 2026-10-19 - correction. Pass 1 conclusions were re-checked against the final code.
- Review 1 (above) is unchanged.

### Verdict

**ACCEPT.**

Pass 2 and Pass 3 fix the defects found in manual testing: the re-check storms and flicker, the warning shown before its check, and the idle-to-absolute warning switch. They also close Review 1's F1 and F2. Nothing weakens an existing test.

Every check was re-run independently on the final code, in an isolated copy:
- builds, lint, tsc and the backend suite;
- five full frontend runs;
- 18 mutations, covering every mutation the user named plus boundary and path variants. All 18 were killed, and each run was confirmed to have executed tests.

No required finding remains.

### Findings

#### Required findings

None.

#### Optional improvements

**O6 — The main consequence of a stale evaluation time after Retry is covered only indirectly.**
- **What is at stake.** The check screen can stay open for minutes, and `now` does not advance there. If Retry's answer did not refresh `now`, an answer that places the session inside the warning window would be evaluated as `active`. The next scheduled moment would then be expiry, so the warning would be skipped.
- **Evidence.**
  - Mutation MR1 (Retry calls `recheckSession` without the refresh) was killed only by `SessionLifetimeMonitor.test.tsx:610`, the end-state test. It got one extra automatic GET: with the stale time, the check screen briefly lifted and then re-entered zero.
  - A scratch probe reproduced the missed warning: offline at zero, then after 3 minutes Retry gets an answer with 4 minutes left. The probe passes on the final code and fails under MR1.
- **Possible improvement.** Add that probe as a test. Not required: the code is correct, and the refresh is already caught.

**O7 — The absolute warning's text when the deadlines differ by less than one lead.**
- With a gap `0 < g < lead`, the absolute warning counts down to the idle deadline. Its text says the maximum duration ends in that time, but the session really ends up to `g` earlier than the 8-hour limit.
- This is what the confirmed DESIGN bullet says ("The countdown runs to the earlier deadline"), so it is not a defect. It is recorded only in case the wording should be revisited.

**Carried over from Review 1.** O1 was not adopted; O2 and O3 remain follow-ups; O4 and O5 are unchanged. All as accepted by the user.

### Item-by-item results for the requested checks

**1. Pass 2 pre-warning check: PASS.**
- **Tracked as state, not as a time comparison.** `checkedWarning` holds the warning kind whose check has completed. The `warningCheck` ref holds the check in flight. See `SessionLifetimeMonitor.tsx:48-49` and `:117-135`.
- **Rendering.** `showWarning = isWarning && checkedWarning === phase.kind` (`:71`), so the dialog cannot render before its check completes or the cap passes. The stored kind resets only when the phase leaves the warnings (`:65-67`).
- **Cap.** `warningCheckCapMs = 5_000` (`:19`). The cap test holds the check, asserts no warning at 4.9 s after it was sent and the warning at 5.1 s, and asserts that less than 10 s has passed. The adapter is fake and never times out, so the warning comes from the cap and not from a 30 s timeout. A late answer showing a renewal elsewhere still removes it.
- **Failed check.** It still shows the warning: `finally` sets `checkedWarning` (`:129-134`). The test "still warns from the local deadline when the check before the warning fails" covers it, and mutation MF (show only after a valid answer) was killed by it.
- **Mutations.** M18 (render before the check), M19a (cap disabled) and M19b (cap raised to 30 s) were all killed.

**2. Local zero: PASS.**
- **Bounds.** The first check runs at once: the old `receivedAt` gives a delay of 0 or less. Follow-ups run only when a `200` produces new deadlines that are still `expired`. Each waits at least `receivedAt + 1000` ms after the previous answer. There are at most `maxExpiryChecks = 4` (the first plus 3).
- **Connectivity failure.** It leaves the deadlines unchanged, so it adds no automatic check.
- **End state.** `expiryChecksUsedUp` is set only by a `valid` answer at zero once the 4 checks are used up. The screen then offers Pokušaj ponovo without the connection paragraph, and only Retry, `online`, visibility and wake can re-check.
- **Test.** The end-state test asserts:
  - exactly 4 GETs, each at least 1000 ms after the previous one;
  - Retry present and no connection text;
  - content `inert` and `aria-hidden`;
  - no GET for 5 min;
  - exactly one more GET each for `online`, visibility and Retry;
  - no GET in the following minute, and no renewal.
- **Mutations.** Killed: M15 (no spacing), M16 (no limit), MU (end state never reached) and MS2 (the Pass 1 start-time guard restored at zero).

**3. A re-check during an open warning that shows a renewal elsewhere removes it: PASS.**
- The test "keeps an open warning through a re-check without renewal and removes it after a renewal elsewhere" has two halves:
  - A visibility re-check without renewal must not remove the dialog. The MutationObserver records `removed() = 0`.
  - An `online` re-check after `renewElsewhere()` must remove it, without any renewal `POST`.
- The test is meaningful: mutation MO (hide an open warning during any re-check, as in Pass 1) was killed by it. The removal half follows from the phase becoming `active`, and it is also covered by the older visibility test.

**4. Retry refreshes the evaluation time: PASS.**
- Retry calls the shared `recheck`, whose `.finally` calls `setNow(sessionClock.monotonicNow())` (`:73-87`, `:278`).
- MR1 (Retry without the refresh) and MR2 (no refresh on any re-check) were both killed. See O6 for the consequence that is covered only indirectly.

**5. Pass 3 `sessionPhase` rule versus DESIGN: PASS.**
- **Code.** At `sessionDeadlines.ts:39-52`, the warning starts at `min(idle, absolute) - lead`. Its kind is `absolute` when `absolute - idle < lead`, otherwise `idle`, and `remainingMs` counts to the earlier deadline. This matches the new DESIGN bullet word for word, including the equal case (absolute) and exactly one lead (idle).
- **Unit table.** Gaps of 0, 1000, 59 999, 60 000 and 61 000 ms. Each case asserts `active` at 1 ms before the warning start, the kind with `remainingMs` = lead at the start, the same kind every 500 ms, `remainingMs` = 1 at 1 ms before expiry, and `expired` at the deadline.
- **Monitor table.** Gaps of 0, 1, 59, 60 and 61 s. It first asserts that the gap the server reports is exact, then walks the whole warning in 100 ms steps. Two MutationObservers keyed on the exact `h2` title assert:
  - the expected dialog is inserted exactly once and never removed;
  - the other dialog is never inserted;
  - there is exactly one pre-warning GET;
  - Continue appears only for the idle kind.
- **The observers really fail on a switch.** The two dialogs are separate JSX branches, so a switch inserts a new `section`.
  - Run against the monitor table only, M22 failed the 0, 1 and 59 s cases. For 0 s the cause is the old rule's late switch.
  - Run against the unit file only, M22 failed the 1000 and 59 999 ms cases.
- **Boundary mutations.** M22b (`<` changed to `<=`) was killed by the unit and monitor cases at exactly one lead. M22c (equal deadlines treated as idle) was killed by the 0 s cases and two older tests.
- **Acceptance-criterion interpretation.** When the gap is less than one lead, AC 5's `Continue session` is not offered. This is the user-confirmed refinement in `docs/DESIGN.md` (2026-10-19), not a conflict: continuing could gain less than one lead and would immediately turn into the absolute warning (AC 7).

**6. Boundary values come from the fake server: PASS.**
- `roundAway(500)` and 50 ms latency make the fake server itself report the boundary values. The tests assert `idleExpiresInSeconds: 60` (= lead), `absoluteExpiresInSeconds: 300` (= lead), and `200` with `0`/`0` while the session is still valid. The gap table asserts the reported gap.
- Only the limit test uses a fixed `200`/`0` override, to model a server that keeps answering zero. That is intended.
- **My mutation runs** were done with my own script, `scratchpad/tools/mutate.py`. Each edit had to match exactly once. Each run was counted only if Vitest reported executed tests: none was empty or failed during setup, and every summary is in the log. Results, all KILLED:
  - **MS1:** the start-time guard restored for the pre-warning check. 7 tests failed, including both "checks once at the … warning point" tests and the whole gap table.
  - **MS2:** the start-time guard restored at zero. 8 failed.
  - **M15:** follow-up spacing removed. 8 failed.
  - **M16:** follow-up limit removed. 1 failed (the end-state test).
  - **M18:** warning rendered without waiting for its check. 4 failed.
  - **M19a:** cap removed. 1 failed.
  - **M19b:** cap at 30 s. 1 failed.
  - **M22:** the old `sessionPhase` condition, on the full suite. 4 failed.
  - **M22-unit-only:** M22 against the unit file. 2 failed, out of 21 run.
  - **M22-monitor-only:** M22 against the gap table only. 3 failed, out of 5 run.
  - **M22b:** exactly one lead treated as absolute. 2 failed.
  - **M22c:** equal deadlines treated as idle. 4 failed.
  - **M12:** interaction on the check screen renews. 2 failed: "hides but keeps…" (F1) and the end-state test.
  - **MR1:** Retry without the refresh. 1 failed.
  - **MR2:** no refresh on any re-check. 8 failed.
  - **MF:** a failed check never warns. 1 failed.
  - **MO:** an open warning hidden during any re-check. 2 failed.
  - **MU:** the end state never reached. 1 failed.
- **Restoration.** Every file was restored and verified by SHA-256. The copy's `src` tree matched its pre-mutation hash list afterwards.

**7. F2: PASS.**
- **Throttle test.** The fixed `clock.advance(1000)` is replaced by waiting until `document.addEventListener` has been called with `("pointerdown", fn, true)`, which is the monitor's exact registration.
- **Both sleep tests.** They wait for `("visibilitychange", fn)`, which is registered on `document` in the same effect, right after the wake-check baseline is taken (`:197-215`).
- **No assertion weakened.** The only lines removed from the test file, compared with the Review 1 copy, are the three advances, their two comments and one import line (`within` was added).

**8. Verification on the final code: PASS, independently reproduced.**
- **Timing of the reported build.** The `wwwroot` on disk dates from 16:41:48. `SessionLifetimeMonitor.tsx` was last written at 16:47:29 and `sessionDeadlines.ts` at 16:47:50. Those times match the restores after the implementer's mutations M21 and M22: `mutation-run-3.log` ends at 16:47:50 with "all files restored and verified".
- **Consequence.** The reported "npm run build passed" ran on content the implementer says is byte-identical, not on the final writes. I rebuilt everything on the final code; results are below.

**9. Known ±1 s window: not worse than described.**
- A scratch probe tested true gaps of 59.2, 59.5 and 60.5 s, with latencies of 50 to 520 ms and 10 phase offsets per latency, 46 cases in all.
- In every case there was at most one extra pre-warning check: one kind change, at 50 ms latency.
- No visible dialog switch was seen, and repeated alternation never happened. Each tab's warning point is tied to the rounding phase of its previous answer, so the next sample tends to land in the same phase.
- The probe was not added to the repository.

**10. No existing test weakened: PASS.**
- **Against Review 1.** Compared with the Review 1 copy (`…8ab643b5…/scratchpad/iso`), exactly these files differ:
  - `SessionLifetimeMonitor.tsx` and its test;
  - `sessionDeadlines.ts` and its test;
  - `sessionTestServer.ts`;
  - `docs/DESIGN.md`;
  - the implementation record.

  Every other slice file is byte-identical.
- **`sessionDeadlines.test.ts`.** Only `receivedAt` was added to the literals, plus the new table.
- **`sessionTestServer.ts`.** It is refactored into `handle`/`defaultReply`, with the same offline, override and switch order. The default latency is 0, so it behaves the same as before.
- **`docs/DESIGN.md`.** Only the confirmed bullet was added.
- **`App.test.tsx`, `PasswordChangePage.test.tsx`, `PrivateHomePage.test.tsx`, `SessionLoss.test.tsx`.** Unchanged since Review 1, so Review 1's comparison with `master` still holds.

**11. Commit proposal:** see the Handoff.

**Pass 1 conclusions.**
- The backend, `AuthContext`, the API layer and every other frontend file are byte-identical to the state Review 1 accepted.
- The backend suite (109/109) and the frontend suite pass.
- The acceptance-criteria results of Review 1 still hold, with the refinements below.

### Acceptance criteria

1. **Idle expiry after 30 minutes without genuine activity — PASS.** Backend unchanged and re-run (109/109). The new idle-zero test ends in a confirmed loss.
2. **Genuine activity renews within the absolute lifetime — PASS.** The throttle test now waits for listener registration (F2).
3. **An open tab and passive refresh do not renew — PASS.** The new tests assert no renewal from re-checks. M12 is now caught on the check screen.
4. **The 8-hour absolute limit — PASS.** Backend cap tests; the absolute-zero test and the absolute gap cases end in a confirmed loss.
5. **Idle warning with countdown and `Continue session` — PASS.**
   - Exactly one check and one dialog insertion at the boundary, enforced by the cap.
   - Continue is not offered when absolute − idle < lead, a refinement confirmed in DESIGN.
6. **Continuation renews only the idle period — PASS.** Backend unchanged.
7. **Absolute warning without extension — PASS.** Absolute boundary test; gap cases 0, 1 and 59 s (never switched, no Continue).
8. **Late continuation applies confirmed loss — PASS.** Unchanged.
9. **Complete private-state removal on confirmed loss — PASS.** `SessionLoss.test.tsx` unchanged and passing.
10. **Login message — PASS.** `sessionExpired` is asserted, including in the new zero tests.
11. **Nothing carried into the next sign-in — PASS.** Unchanged.
12. **Connectivity keeps state and input and offers retry — PASS.** The offline local-zero test still shows the connection text. The end state keeps content and offers Retry.
13. **Retry does not duplicate a state-changing request — PASS.** F1 assertions; M12 killed; end-state test (no activity `POST`).
14. **Independently verifiable as one slice — PASS for backend integration and full-app frontend tests. NOT VERIFIED for framework E2E**, which is not run and accepted (D5).
    - The user reports re-running manual steps 4, 5 (both variants), 6 and 10 in the browser after Pass 3, all passing.
    - That result is user-reported; I did not reproduce it.

### Tests and verification

**What the tests prove.**
- Exactly one pre-warning check at rounded-down boundaries, with no flicker, whether the check answers, is held, or exceeds the cap.
- Bounded, spaced checks at zero, with a defined end state.
- A single warning kind through the whole warning for gaps of 0, 1, 59, 60 and 61 s.
- No renewal from the check screen.

**What they do not prove.**
- Real browser timing and painting. The user's manual runs cover this.
- The missed-warning consequence in O6, which is covered only indirectly.

**Independently reproduced, in an isolated copy.**
- Location: `C:\Users\Dejan\AppData\Local\Temp\claude\c--Projekti-TransportManager-TransportManager-fe\1753ab57-c5d7-402a-9abd-39c96fa8d80b\scratchpad\iso`.
- Contents: the tracked and untracked files from `git ls-files`, plus a copy of `node_modules`.
- Results:
  - `dotnet build TransportManager.sln`: PASS, exit 0.
  - `dotnet test TransportManager.sln`: PASS, 109/109.
  - `dotnet format TransportManager.sln --verify-no-changes`: PASS, exit 0.
  - `npx tsc -b`: PASS. `npm run lint`: PASS.
  - `npm run build` (`check:api`, `tsc -b`, `vite build`): PASS, exit 0, on the final code.
  - `npx vitest run`: 5 consecutive full runs, each 119/119, 0 failures.
  - The 18 mutations and the two scratch probes above.

**Reported by the implementer, not reproduced.**
- 10 consecutive runs per pass, and 3 runs per file.
- The RED runs (`red-run.log`, `red-run-3.log`). The logs exist in the implementer's scratchpad, but I did not re-run the old code.

**Not run.**
- Framework E2E (accepted, D5).
- The manual browser script, which I did not run myself.

**Artifacts.**
- Created only inside the copy: `bin/`, `obj/`, `openapi/`, `wwwroot/`, the Vitest cache, and temporary SQLite test databases (deleted by the factory).
- Logs and scripts in `…\scratchpad\logs` and `…\scratchpad\tools`.
- The probe test files were copied into the copy and removed afterwards; the copy's `src` hashes match the list taken before the mutations.
- The scratchpad is left in place; it is session-temporary.
- Nothing was written to the repository except this entry.

### Scope assessment

Pass 2 and Pass 3 stay within Slice 06 and the user-approved correction contracts:
- the 5 s cap;
- the end state after the limit;
- the open-warning test;
- F1 and F2;
- the confirmed `sessionPhase` refinement and its DESIGN bullet.

No backend, contract or generated file changed. No new user-facing text was added.

### Completion-report assessment

**Accurate.**
- The changed-file lists for Pass 2 and Pass 3 match the comparison with the Review 1 copy exactly.
- The root-cause analyses are confirmed by the code and by MS1 and MS2.
- The test counts (119) and the mutation results are reproduced.
- The ±1 s limit is described accurately.

**Imprecise.**
- Pass 3's "`npm run build` → PASS" ran at 16:41, before the mutation restores at 16:47. My rebuild on the final code passed, so this has no consequence.
- Pass 3 says the monitor code is "unchanged". This could not be checked against a Pass 2 snapshot, because none exists. The mtime is explained by the M21 restore, and the content is consistent with the Pass 2 description.

### Handoff

**Ready to accept and proceed.** Optional: O6.

**Commit proposal.** Based on `git status --untracked-files=all`: 46 entries, 27 modified and 19 untracked. This is the same set as Review 1 plus this review record. Include exactly these paths.

Backend:
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`
- `TransportManager-be/TransportManager.Api/Properties/launchSettings.json`
- `TransportManager-be/TransportManager.Api/Services/AuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/CurrentSessionDto.cs`
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/SessionLifetimeDto.cs`
- `TransportManager-be/TransportManager.Api/Services/IServices/IAuthenticationService.cs`
- `TransportManager-be/TransportManager.Api/Services/Models/SessionLifetimeOptions.cs`
- `TransportManager-be/TransportManager.Api/Services/SessionLifetime.cs`
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`

Backend tests:
- `Tests/TransportManager.Api.Tests/Controllers/AuthenticationControllerTests.cs`
- `Tests/TransportManager.Api.Tests/Controllers/SessionLifetimeTests.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`
- `Tests/TransportManager.Api.Tests/Services/SessionLifetimeRulesTests.cs`

Frontend:
- `TransportManager-fe/src/App.test.tsx`
- `TransportManager-fe/src/api/api.ts`
- `TransportManager-fe/src/api/authentication.ts`
- `TransportManager-fe/src/api/generated/api-schema.d.ts`
- `TransportManager-fe/src/api/queryClient.ts`
- `TransportManager-fe/src/api/requestFailure.ts`
- `TransportManager-fe/src/components/ConnectionNotice.tsx`
- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`
- `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`
- `TransportManager-fe/src/components/SignOutButton.tsx`
- `TransportManager-fe/src/context/AuthContext.tsx`
- `TransportManager-fe/src/context/AuthContextDefinition.ts`
- `TransportManager-fe/src/context/SessionLoss.test.tsx`
- `TransportManager-fe/src/main.tsx`
- `TransportManager-fe/src/pages/LoginPage.tsx`
- `TransportManager-fe/src/pages/PasswordChangePage.test.tsx`
- `TransportManager-fe/src/pages/PasswordChangePage.tsx`
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`
- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`
- `TransportManager-fe/src/pages/PrivateHomePage.tsx`
- `TransportManager-fe/src/routes/AuthRoutes.tsx`
- `TransportManager-fe/src/routes/loginNotices.ts`
- `TransportManager-fe/src/styles/main.scss`
- `TransportManager-fe/src/test/renderApp.tsx`
- `TransportManager-fe/src/test/sessionFixtures.ts`
- `TransportManager-fe/src/test/sessionTestServer.ts`
- `TransportManager-fe/src/utils/passwordChangeOutcome.ts`
- `TransportManager-fe/src/utils/sessionClock.ts`
- `TransportManager-fe/src/utils/sessionDeadlines.test.ts`
- `TransportManager-fe/src/utils/sessionDeadlines.ts`

Docs:
- `docs/DESIGN.md`
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.implementation.md`
- `docs/features/authentication/slices/06-enforce-and-communicate-session-lifetime.review.md`

**Do not include.**
- No unexpected tracked or untracked path exists.
- All of the following are ignored and stay out:
  - `.claude/settings.local.json`, `TransportManager-be/.claude/`, `.vs/`;
  - `bin/` and `obj/` (API and tests), `TransportManager-fe/node_modules/`;
  - `TransportManager-be/TransportManager.Api/openapi/` and `TransportManager-be/TransportManager.Api/wwwroot/`;
  - `TransportManager-be/TransportManager.Api/TransportManager.Api.csproj.user`;
  - `TransportManager-be/TransportManager.Api/transport-manager.db`, a local database, probably from the manual browser runs;
  - `docs/conversations/`.
- The last three were not listed in Review 1. They are ignored, so they need no action, but confirm that they are intentionally local.

**Suggested commit message**

```
feat(auth): enforce and communicate session lifetime

Enforce a 30-minute idle period renewed only by POST /api/auth/session/activity
and a non-renewable 8-hour absolute lifetime stored in the protected ticket.
GET /api/auth/session is passive; both endpoints send no-store.

Frontend: idle and absolute warnings with server-provided lead (absolute
warning when the absolute deadline is less than one lead after the idle one),
explicit continuation, leading-edge activity heartbeat, one bounded passive
check before each warning, spaced and limited checks at local zero, private
content hidden but kept at local zero, one idempotent confirmed-loss clear for
every 401 path, and connectivity failures that keep state and never resend
mutations.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
