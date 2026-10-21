# Slice 06a — Fix session request failures: implementation record

## Pass 1 - 2026-10-21 - initial

### Implemented

Slice 06a — Fix session request failures (`docs/features/authentication/slices/06a-fix-session-request-failures.md`).

- O2: session requests (heartbeat, `Nastavi sesiju`, passive re-checks, the check before a warning, the check at local zero) now tell a connectivity failure (no response, timeout, 502/503/504) apart from a server error (any other non-401 answer). A server error is neither a loss nor a connection problem. `Nastavi sesiju` shows `Sesija nije produžena zbog greške na serveru. Pokušajte ponovo.` At local zero, the session-check screen shows `Server trenutno ne može da potvrdi da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.` with `Pokušaj ponovo`.
- O3: while a mandatory or voluntary password change is in flight, a 401 from another request hides the content immediately and the session is cleared once when the change settles. The notice comes from the change's outcome.
- O6: a test proves that Retry refreshes the evaluation time.

### Decisions

1. **O3 handling of a 401 during a pending password change.** Offered: (a) defer the whole loss until the change settles (recommended); (b) clear now and add the notice later. User's choice: hide immediately and clear once when the change settles, with these conditions:
   - the deferral applies only while a change request is in flight in this tab, marked at the start of submit, before the anti-forgery request;
   - during it, the existing session-check screen ("Provera sesije...", no Retry, no connection text) hides the content, which stays mounted and inert, and no further session request is sent;
   - on settling, the session is cleared once: 204 → passwordChanged; the change's own 401 → its Slice 05/06 notice; connectivity failure → sessionEndedPasswordMaybeChanged; 400/403/500 → the deferred 401's Slice 06 notice;
   - the existing 30 s timeout bounds the wait, with no new timer;
   - it is recorded in `docs/DESIGN.md`;
   - the user specified the tests and mutations.

   Recorded in `docs/DESIGN.md` (session lifecycle, refinement of the confirmed-loss rule).
2. **Approval conditions (user, on the preview).** A server error at zero adds no automatic follow-up and does not count toward the 4 automatic checks. The O3 notice is asserted after everything has settled, with a mutation of `finish()`. Manual methods must be verified, otherwise marked automated-only. The `connectionProblem` choice was accepted, with an added test. The mutation "a server error counts toward the automatic checks" is required. Probes stay in the scratchpad, use a DB copy, and the backend is stopped afterwards. Recorded in `docs/DESIGN.md` (server-error bullet).
3. Ordinary choice, accepted by the user: a server error on a session request sets `connectionProblem` to false, following the flag's existing definition.

### Changed files

- `TransportManager-fe/src/context/AuthContextDefinition.ts`: outcome `"server-error"`; `sessionLossPending`; `beginPasswordChange()`.
- `TransportManager-fe/src/context/AuthContext.tsx`: `settleFailure` uses `isConnectivityFailure` and otherwise returns `"server-error"`, clearing `connectionProblem`. `confirmLossFor` defers the loss while a password change is in flight. `beginPasswordChange()` returns the finish callback, which applies the deferred loss for the current version. `recheckSession`/`renewSession` send nothing while a loss is deferred. `confirmLoss` resets `sessionLossPending`.
- `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`: the Continue failure keeps its kind, so the server-error message can be shown. At-zero server-error state and text. The automatic check at zero gives back its count on a server error. `hidden = expired || sessionLossPending`; the zero checks still depend only on `expired`. No warning while a loss is pending, and the check screen stays "checking".
- `TransportManager-fe/src/pages/PasswordChangePage.tsx`, `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`: `beginPasswordChange()` at the start of submit and `finish` in `finally`; the existing handling is unchanged.
- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`, `TransportManager-fe/src/context/SessionLoss.test.tsx`: tests (below). In the existing test "keeps the may-have-changed notice when the mandatory change and the interceptor both end the session", only the comment changed (the interceptor's report now waits); its assertions are unchanged.
- Confirmed design record: `docs/DESIGN.md`: a new bullet for the pending-password-change refinement, a new bullet for server errors of session requests (which replaces the Slice 06 connection text after a 500 at zero), and "or with a server error" added to the warning-check sentence.
- Implementation record: this file.

### Tests added or changed

`TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`:
- `server errors` (500/400/403 each):
  - a heartbeat shows nothing and is not retried in 5 min;
  - a visibility and online re-check shows no notice and keeps the session;
  - the check before the warning fails → the warning comes from the local deadline;
  - Continue shows the server message, the warning stays open, and a second click succeeds and removes the message and the warning;
  - at zero: the server text and Retry, content `inert`/`aria-hidden`, input kept, no automatic check for 5 min, and Retry/online/visibility send one check each; a later 200 restores the content.
- Connectivity (no response, timeout, 502, 503, 504): Continue shows the connection message and notice; at zero, the connection text.
- A connectivity notice followed by a 500 on the next re-check: the notice is removed and the session kept.
- `rounded-down boundaries`: a server error at zero does not count. After a 500 and Retry with a 200 at 0 s, all 4 automatic checks still run (6 requests in total).
- `local deadline`: Retry evaluated at arrival. 10 min at zero, then Retry answers 2 min left → the idle warning is shown (O6).

`TransportManager-fe/src/context/SessionLoss.test.tsx`:
- `password change and a concurrent 401`, both forms. The change commits on arrival and its answer is held; the heartbeat from the same press gets 401 first.
  - Checked while held: the check screen "Provera sesije..." without a button or connection text, content `inert`/`aria-hidden`, input kept, no login, and no session request after visibility/online/click/2 min.
  - 204 → passwordChanged, asserted again 5 s after settling, `clear` called 2 times (one loss), cache empty, the next sign-in clean.
  - 400/500 → sessionExpired; network error/timeout → maybe-changed; the change's own 401 → unchanged notice (voluntary) or sessionExpired (mandatory).
- A 401 with no change in flight (after a failed change) logs out at once.
- `confirmed loss`: a sign-out answered after a heartbeat 401 keeps the sessionExpired notice and clears once. Added because the deferral removed the only existing test of the `confirmLoss` once-guard (see M6).

### Verification performed

All on the repository working tree.

- Red run on the unchanged production code: `npx vitest run` on both test files → 29 failed / 72 passed. Every new server-error, zero-counting and O3 test failed for the expected reason: the connection notice was shown, the server/continue text was missing, or there was no "Provera sesije" screen because the login came at once. The O6 test and the connectivity/no-change-in-flight tests passed, as expected (they guard behavior that already exists). On the first red run the heartbeat tests failed for the wrong reason (the click came before the listener was attached). That was fixed by waiting for the listener, and the rerun failed for the right reason.
- Mutations (`mutate.mjs` in the scratchpad: apply, run the targeted tests with a JSON report, restore, compare the SHA-256 hash; `git diff` unchanged afterwards: True):

| ID | Mutation | Tests run | Failed | Result |
|---|---|---|---|---|
| M1 | settleFailure: every non-401 failure is connectivity | 26 | 16 | killed |
| M2 | Continue server message replaced | 3 | 3 | killed |
| M3 | server text at zero removed | 3 | 3 | killed |
| M4 | deferral removed | 13 | 12 | killed |
| M5 | content not hidden during the deferral | 13 | 12 | killed |
| M6 | second clear allowed (`confirmLoss` guard removed) | 102 | 1 | killed (by the new sign-out test; it survived before that test existed) |
| M7a | `finish()` without the version check, guard intact | 13 | 0 | **survived**: the `confirmLoss` guard backs it up; expected redundancy |
| M7b | `finish()` applies the deferred loss after the page cleared (version check and guard bypassed) | 13 | 4 | killed |
| M8 | Retry time refresh removed | 1 | 1 | killed |
| M9 | server error counts toward the automatic checks | 1 | 1 | killed |

- `npm run lint`: PASS.
- `npm test`: PASS, 7 files, 161 tests.
- `npm run build` (check:api + tsc -b + vite build): PASS; `src/api/generated/api-schema.d.ts` unchanged.
- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet test TransportManager.sln`: PASS, 232/232.
- 10 full frontend runs on the final code, with a JUnit report per run (`scratchpad/runs/run-N.xml`): 10/10 PASS, 161 tests each, 0 failures.
- Manual-method probe: one curl attempt against a backend started on a scratch copy of the database (`https-short-session`).
  - `GET /api/auth/antiforgery` without a cookie returns 200 with a new `__Host-TransportManager.Antiforgery` cookie and token. Deleting the anti-forgery cookie therefore does not produce a 400 on Continue.
  - A 500 on the session check could not be probed: a signed-in session needs the administrator password, and `--bootstrap-admin` reads secrets with `Console.ReadKey`, so it can't run non-interactively. Per the user's limit there was no further attempt, and the 500 cases are covered only by automated tests.
  - The backend was stopped; `TransportManager.Api` processes left: 0. The real `transport-manager.db` was unchanged (last write 2026-10-20 15:34). The scratch DB copy and token were deleted.
- Artifacts: the build overwrote `TransportManager-be/TransportManager.Api/wwwroot/` (ignored). The probe appended about 20 startup and anti-forgery request lines to the existing `TransportManager-be/TransportManager.Api/bin/Debug/net10.0/Logs/log-20261021.txt` (ignored; it also holds earlier user entries, so it was kept). The whole file was searched: it doesn't contain the token value. `dotnet test` wrote its usual logs under `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/` (ignored). Mutation and repeat reports are in the scratchpad only.
- Verification ran on the final state of the code; no code changed after the last runs.

### Manual test script (real browser) — NOT VERIFIED

Setup: `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session`; `npm run dev` in `TransportManager-fe`; open https://localhost:5173 and sign in (idle 3 min, warning 1 min before).

1. Connectivity on Continue: wait for "Sesija uskoro ističe zbog neaktivnosti" (about 2 min with no input). In DevTools > Network, set throttling to "Offline". Click `Nastavi sesiju`. Expect: `Sesija nije produžena jer server nije dostupan. Pokušajte ponovo.` inside the warning and the connection notice. Set it back to "No throttling" and click `Nastavi sesiju` again. Expect: the warning closes.
2. Connectivity at zero: let the warning run out with "Offline" set. Expect: "Provera sesije" with `Veza sa serverom nije dostupna, pa nije moguće proveriti…` and `Pokušaj ponovo`, content hidden. Alternative: stop the backend instead of going offline. This Vite version answers a failed proxy request with 502 (`node_modules/vite/dist/node/chunks/node.js:19740`, read from source, not run in the browser), which is also a connectivity failure.
3. 500 on Continue and 500 on the check at zero: no method could be verified without code changes. Browsers can't override status codes, and the DB-lock probe could not be run. These cases are covered only by automated tests.
4. (Optional, method not verified.) For a 400 on Continue, use DevTools > Network > "Override content" on the `GET /api/auth/antiforgery` response and change `requestToken`. Expect `Sesija nije produžena zbog greške na serveru. Pokušajte ponovo.` and no connection notice. Deleting the anti-forgery cookie does not work (see the probe).

### Acceptance criteria status

- Heartbeat server error shows nothing, is not a loss, not retried: PASS (`server errors` heartbeat × 500/400/403; M1).
- Passive re-check server error, warning still shown from the local deadline: PASS (visibility/online and warning-check tests; M1).
- Continue server-error message, clickable again, message cleared: PASS (continuation × 3; M2). Real browser: NOT VERIFIED (automated only, see manual step 3).
- At zero, server-error text, Retry, content hidden/mounted/inert, input kept: PASS (zero × 3, counting test; M3, M9). Real browser: NOT VERIFIED (automated only).
- Connectivity unchanged: PASS (connectivity matrices and existing tests). Real browser: NOT VERIFIED (manual steps 1–2).
- 401 unchanged: PASS (existing tests; no-change-in-flight test).
- 204 wins over a concurrent 401 (both forms): PASS (O3 204 tests; M4, M5). The race in the browser is covered through its deterministic precondition: a held change response with the heartbeat's 401 arriving first.
- Failed change + 401 → Slice 06 notice: PASS (O3 outcome tests ×10; M4).
- Cleared exactly once, nothing carries over: PASS (clear count, next sign-in; M6, M7b; M7a survives because of the redundant guard).
- Retry evaluation-time test: PASS (O6 test; M8 killed).
- No backend/API/generated change: PASS (diff; check:api).
- Slice 06 behavior otherwise unchanged, tests not weakened: PASS (all existing tests pass unchanged; one comment updated; guard coverage restored by a new test).

### Scope check

The change stayed inside the slice. Left out: the 503 mapping for SQLITE_BUSY / `ExceptionHandlingMiddleware`, a concurrent sign-out returning 500, Review 1 O1, Playwright E2E, any backend change. Business-data queries are not suppressed during a deferred loss: the condition names session requests, and none of those queries exist yet beyond the access check. One test was added outside the listed AC (sign-out after a heartbeat 401) to keep existing guard coverage.

### Remaining issues

- Real-browser verification is pending (manual script). The 500 cases can't be reproduced in the browser without code changes, so they are covered only by automated tests.
- M7a survives by design: the version check in `finish()` and the `confirmLoss` once-guard back each other up. Each one on its own is caught only together with the other (M6 with the sign-out test, M7b).

### Git state

- Branch: `claude/auth-fix-session-request-failures`.
- Base: `master` at `6ed2fd448a975249a31616d35cd81871db230d22`; HEAD at the same commit.
- Working tree: only the slice changes listed above, plus this record. No unrelated changes.
- No commit, push or merge was performed.

### Handoff

Ready for review-slice. The real-browser part is NOT VERIFIED until the user reports the manual script result. The 500 cases are covered only by automated tests.

## Pass 2 - 2026-10-21 - correction

Input: Review 1 (`06a-fix-session-request-failures.review.md`, verdict ACCEPT). The user asked for F1 (tests only), D1 (keep the behavior, docs only) and I1 (corrected manual steps 1 and 2 here; Pass 1 left unchanged). The user added one condition: every held password change in a test stays within the real 30 s request timeout, because the fake adapter does not enforce it.

### Implemented

Slice 06a — Fix session request failures, correction pass. No production code changed.
- F1: three tests now exercise the guards that the reviewer's mutations R12, R14 and R17 showed were untested.
- D1: the `docs/DESIGN.md` sentence now matches the current behavior.
- I1: corrected manual steps below.

### Decisions

- D1 (from Review 1). Options: accept the current behavior and amend `docs/DESIGN.md`, or keep the message until a renewal succeeds or the warning closes. User's choice: keep the current behavior, so the Continue failure message also disappears when a passive re-check confirms the session. Recorded in `docs/DESIGN.md` (server-error bullet).
- Test-hold limit (user condition): every hold of a password-change response stays under 30 s, and each new test says so in a comment. Recorded only in the tests.

### Changed files

- `TransportManager-fe/src/context/SessionLoss.test.tsx`:
  - `submitWithConcurrentLoss` takes optional `beforeSubmit` (default 61 s, as before) and `prepare`.
  - `expectHiddenWithoutRequests` now waits 10 s while the change is held instead of 2 minutes. This applies the 30 s hold limit to the 12 existing O3 tests; their assertions are unchanged.
  - Three new tests (below).
- `docs/DESIGN.md` (confirmed design record): the Continue server-error sentence now ends "…until a later renewal succeeds, a passive re-check confirms the session, or the warning closes".
- This record: Pass 2 entry.
- `TransportManager-fe/src/context/AuthContext.tsx` and `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx` were rewritten by the mutation restores, with identical content (SHA-256 checked, `git diff` unchanged).
- Not changed by this pass: `docs/features/authentication/slices/06a-fix-session-request-failures.review.md` is the reviewer's untracked artifact.

### Tests added or changed

All in `TransportManager-fe/src/context/SessionLoss.test.tsx`, group "password change and a concurrent 401" (voluntary form):

- **"sends no renewal for a press after the throttle window while a re-check's 401 waits"** (R12).
  - The submit comes 45 s after the typing heartbeat, still inside the throttle, so it renews nothing; this is checked (1 activity call).
  - A visibility re-check gets the deferred 401.
  - 16 s later, past the 60 s throttle, a press on the check screen reaches `renewSession`. The test asserts that no session, anti-forgery or activity request was sent.
  - Hold about 20 s, under 30 s. Then the 204 → `passwordChanged`, cleared once.
- **"shows neither connection text nor Retry while waiting, even after an earlier connection notice"** (R14).
  - Before the submit, an offline visibility re-check shows the connection notice, so `connectionProblem` is true.
  - Then the heartbeat 401 is deferred. The screen shows "Provera sesije..." with no button and no connection text.
  - Hold 10 s. Then the 204 → `passwordChanged`.
- **"shows no warning when the idle warning point passes while the loss waits"** (R17).
  - The submit comes 5 s before the idle warning point (25 min after the typing heartbeat).
  - During the 10 s hold the warning point passes. There is no idle warning dialog, the check screen stays, and no session request is sent.
  - Then the 204 → `passwordChanged`.

### Verification performed

On the repository working tree, after the last change.

- Focused run, `npx vitest run src/context/SessionLoss.test.tsx`: PASS, 43/43.
- Mutations (scratchpad `mutate.mjs`; each run executed tests, restored the file with a matching SHA-256; `git diff` unchanged afterwards: True):

| ID | Mutation | Tests run | Failed | Caught by | Failure |
|---|---|---|---|---|---|
| R12 | `renewSession` deferred-loss guard removed | 16 | 1 | the R12 test | `expected 7 to be 5` (the press sent anti-forgery + activity) |
| R14 | `sessionLossPending` removed from the "checking" condition | 16 | 1 | the R14 test | `toHaveTextContent("Provera sesije...")` failed |
| R17 | `!sessionLossPending` removed from `showWarning` | 16 | 1 | the R17 test | the idle warning `<section>` was found |
| M4 | deferral removed (rerun, because the helper changed) | 16 | 15 | O3 tests | — |
| M5 | content not hidden during the deferral (rerun) | 16 | 15 | O3 tests | — |
| M7b | `finish()` applies the loss after the page cleared (rerun) | 16 | 7 | O3 tests | — |

- `npm run lint`: PASS.
- `npm test`: PASS, 7 files, 164 tests.
- `npm run build` (check:api + tsc -b + vite build): PASS; `api-schema.d.ts` unchanged.
- 10 full frontend runs with a JUnit report each (`scratchpad/pass2/runs/run-N.xml`): 10/10 PASS, 164 tests each, 0 failures.
- Not repeated:
  - `dotnet build` and `dotnet test`: no backend file changed (Pass 1: PASS, 232/232).
  - Mutations M1–M3, M6, M7a, M8, M9: no production code changed and their target tests did not change.
  - The anti-forgery probe: unaffected.
- Artifacts:
  - the build overwrote the ignored `TransportManager-be/TransportManager.Api/wwwroot/`;
  - `tsc -b` updated the ignored `node_modules/.tmp` tsbuildinfo files;
  - the mutation and run reports are in the scratchpad only;
  - no backend was started.

### Manual test script — corrected steps 1 and 2 (I1), NOT VERIFIED

Setup as in Pass 1 (`https-short-session` backend, `npm run dev`, sign in).

1. Connectivity on Continue:
   - Wait for "Sesija uskoro ističe zbog neaktivnosti". In DevTools > Network, set "Offline" and click `Nastavi sesiju`.
   - Expect `Sesija nije produžena jer server nije dostupan. Pokušajte ponovo.` inside the warning, and the connection notice.
   - Set "No throttling". The browser fires `online`, which starts a passive re-check at once. When it answers 200, the message and the notice disappear before you click anything. The warning and its countdown stay, because nothing was renewed (D1, recorded in `docs/DESIGN.md`).
   - Click `Nastavi sesiju`. Expect the warning to close.
2. Connectivity at zero:
   - With "Offline" set, let the warning run out.
   - Expect "Provera sesije" with `Veza sa serverom nije dostupna, pa nije moguće proveriti…` and `Pokušaj ponovo`, the content hidden, and input kept.
   - Set "No throttling". The `online` event re-checks at once. The server session has already expired, so it answers 401, and the login page appears directly with `Sesija je istekla ili više nije važeća…`. `Pokušaj ponovo` is not needed and does not stay visible.
   - Variant with the backend stopped (proxy 502): restarting it fires no `online` event. Click `Pokušaj ponovo`; the 401 leads to the login page with the same notice. (Method not run in a browser.)

Steps 3 and 4 are unchanged from Pass 1, together with the reviewer's optional proxy step for the 500 cases.

### Acceptance criteria status

- Heartbeat server error shows nothing, is not a loss, not retried: PASS (Pass 1 tests, unchanged).
- Passive re-check server error, warning from the local deadline: PASS (unchanged).
- Continue server-error message, clickable again, removed on renewal/close: PASS. It is also removed by a confirming re-check, which is now recorded (D1). Real browser: 400 passed (user, Review 1); 500 automated only.
- At zero, server error text, Retry, content hidden/mounted/inert, input kept: PASS (unchanged). Real browser: NOT VERIFIED (500 not run).
- Connectivity unchanged: PASS. Real browser: passed per the user (Review 1); corrected expectations are above.
- 401 unchanged: PASS.
- 204 wins over a concurrent 401 (both forms): PASS. The pending screen and its guards are now fully exercised (R12, R14, R17 killed). The race is proven through its deterministic precondition.
- Failed change + 401 → Slice 06 notice: PASS (the 10 outcome tests, now with holds under 30 s).
- Cleared exactly once, nothing carries over: PASS.
- Retry evaluation-time test: PASS (unchanged).
- No backend/API/generated change: PASS.
- Slice 06 behavior otherwise unchanged, tests not weakened: PASS. The only change to existing tests is the hold wait (2 min → 10 s), which keeps them inside the real timeout; their assertions are unchanged.

### Findings status

- F1: fixed. R12, R14 and R17 are each caught by a dedicated test.
- D1: resolved by the user (keep the behavior); `docs/DESIGN.md` updated.
- I1: done (corrected steps above).
- Other optional items (R7 equivalent, the proxy step): not implemented, as requested.

### Scope check

Tests and docs only, inside the slice. No production change.

### Remaining issues

- The 500 cases in a real browser are still not run. They are automated only, unless the user uses the reviewer's optional proxy step.
- The O3 race is covered through its deterministic precondition.

### Git state

- Branch `claude/auth-fix-session-request-failures`; base `master` at `6ed2fd448a975249a31616d35cd81871db230d22`; HEAD at the same commit.
- Working tree: the Pass 1 slice changes, the Pass 2 test and doc changes, this record and the reviewer's review record. Nothing unrelated.
- No commit, push or merge.

### Handoff

Ready for review-slice. The changed test file and `docs/DESIGN.md` need a new review.
