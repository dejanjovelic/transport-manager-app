# Slice 06a — Fix session request failures: review record

## Review 1 - 2026-10-21 - ACCEPT

- Base commit: `6ed2fd448a975249a31616d35cd81871db230d22` (`master`); HEAD: the same commit. Reviewed the uncommitted working tree on `claude/auth-fix-session-request-failures`.
- Implementation record reviewed: Pass 1 - 2026-10-21 - initial.
- User-supplied evidence: the real-browser manual test after Pass 1 (see "Tests and verification").

### Verdict

**ACCEPT.**

The server-error classification, the two new texts, the password-change precedence and the Retry-time test are all implemented as the slice and `docs/DESIGN.md` require. I reproduced the red run (29 of 102 tests fail on the base production code). 13 of my 18 mutations were killed, including every mutation the slice requires. The full suite passed 10 times out of 10. No defect or authoritative violation was found.

Remaining limitations, none of them blocking:

- Three secondary guards of the pending-loss state have no test that exercises them (F1).
- In the real browser, the `500` cases were not run, so the server-error screen at local zero was never seen in a browser. Code inspection shows it uses the same rendering path as the connectivity variant, which was checked in the browser, so the gap is not material. An optional manual step is listed under "Handoff".
- The O3 race itself is proven only through its deterministic precondition, as the slice allows.

### Findings

#### Required findings

**F1 — P3 Verification gap — Three pending-loss guards are not exercised by any test**

- Requirement: `docs/DESIGN.md` (pending password change refinement) says that while the loss is deferred, private content is hidden behind `Provera sesije...` "no retry, no connection text", and "no further heartbeat, re-check, or other session request is sent".
- Evidence (my mutations, each run against the targeted test files with tests executed and the file restored by hash):
  - **R12** survived (40 tests run, 0 failed). It removed the deferred-loss guard in `renewSession` ([AuthContext.tsx:220-222](../../../../TransportManager-fe/src/context/AuthContext.tsx#L220-L222)). In `expectHiddenWithoutRequests` ([SessionLoss.test.tsx](../../../../TransportManager-fe/src/context/SessionLoss.test.tsx), "password change and a concurrent 401"), the click on the heading comes a few seconds after the heartbeat that received the `401`. The 60-second heartbeat throttle therefore suppresses it before it reaches `renewSession`. The test and the implementation record both claim "no session request after … click", but that part of the assertion holds even without the guard.
  - **R14** survived (40 run, 0 failed). It removed `sessionLossPending` from the "checking" condition ([SessionLifetimeMonitor.tsx:295-297](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L295-L297)). This only matters when `connectionProblem` is already `true` at the time of the deferred `401`, which is reachable after an earlier connectivity failure; no test arranges it. Without the guard, the pending screen would show the connection text and `Pokušaj ponovo`.
  - **R17** survived (102 run, 0 failed). It removed `!sessionLossPending` from `showWarning` ([SessionLifetimeMonitor.tsx:84](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L84)). No test reaches a warning point while a loss is pending.
- Consequence: the code is correct now, but a regression in any of these three guards would go undetected. The impact is limited: the content is still hidden, and `Continue` or `Retry` during the deferral returns `lost` without sending anything, because `recheckSession`'s guard is covered (R11 killed).
- Smallest correction boundary (tests only):
  - in the O3 tests, start the deferred `401` from a passive re-check, or press after the throttle window, so that a press actually reaches `renewSession`;
  - add a case where the connection notice is active before the deferred `401`;
  - add a case where the warning point passes during the deferral.

No other required findings.

#### Open decisions

**D1 — A passive re-check that returns `200` also removes the `Nastavi sesiju` failure message**

- Observed behavior: the failure message is tied to the deadlines object it was shown for ([SessionLifetimeMonitor.tsx:265](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L265)). A re-check that answers `200` (`online`, visibility or wake) replaces that object, so the message disappears while the warning, which was not renewed, stays. The user saw this in the real browser for the connectivity message: back online with about 45 s left, the message disappeared before `Continue` was clicked. The server-error message behaves the same way, because the code path is shared.
- Consequence: the warning and its countdown stay. Only the explanation of why the last `Continue` failed goes away. The slice AC and `docs/DESIGN.md` say that the server-error message is shown "until a later renewal succeeds or the warning closes", which does not mention re-checks. Slice 06 already hid the connectivity message on a re-check (code comment "a later renewal or re-check hides it").
- Decision needed: either accept the current behavior and add "or a re-check confirms the session" to the `docs/DESIGN.md` sentence, or keep the message until a renewal succeeds or the warning closes.

#### Optional improvements

- **I1** — Correct manual script steps 1 and 2 in the implementation record so that they match the observed (and correct) behavior. Going back online starts a passive re-check right away: in step 1 the message is removed by that re-check before `Continue` is clicked, and in step 2 a `401` leads straight to the login page, so `Pokušaj ponovo` never appears.
- **R7** survived as an equivalent mutation, not a gap. Without the `expiryCheckedFor` guard, the zero-check effect still does not run again after a server error, because none of its dependencies changes. The "no automatic follow-up" requirement is proven by the 5-minute wait in the server-error-at-zero test.

### Acceptance criteria

| # | Criterion | Status | Evidence | Limitation |
|---|---|---|---|---|
| 1 | Heartbeat server error: nothing shown, no connection notice, not a loss, not retried | PASS | `settleFailure` returns `server-error` for non-connectivity, non-401 failures ([AuthContext.tsx:176-191](../../../../TransportManager-fe/src/context/AuthContext.tsx#L176-L191)). Tests: heartbeat × 500/400/403, red on the base code, R1 killed. | Real browser: the heartbeat path itself was not exercised; it shares the classification checked by the 400 step. |
| 2 | Passive re-check server error: no notice, not a loss; warning still shown from the local deadline | PASS | The same classification; the warning check ignores the outcome ([SessionLifetimeMonitor.tsx:151-156](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L151-L156)). Tests: visibility/online × 3 and warning check × 3, red on the base code, R1 killed. | — |
| 3 | `Nastavi sesiju` server error: warning stays, exact message, clickable again, message removed by renewal or close | PASS | `ContinuationFailure.outcome` selects the text ([SessionLifetimeMonitor.tsx:246-271](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L246-L271)). Tests × 3 (second click removes message and warning); R3 killed. User: the 400 step passed in the real browser. | A `200` re-check also removes the message (D1). 500/403 automated only. |
| 4 | At zero, server error: exact text and `Pokušaj ponovo`; content hidden, mounted, inert; input kept | PASS | `expiryCheckServerError` state and text ([SessionLifetimeMonitor.tsx:86-108, 295-313](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L86-L108)); no automatic follow-up; does not count toward the 4 checks. Tests × 3 plus the counting test; R4, R5, R6, R8 killed. | Real browser NOT VERIFIED (500 not run); same rendering path as the browser-checked connectivity variant. |
| 5 | Connectivity failures unchanged, including the notice and the connection text at zero | PASS | `isConnectivityFailure` branch unchanged in effect. Tests: Continue and zero × no response/timeout/502/503/504 (pass on the base code as guards); existing Slice 06 tests unchanged. User: manual steps 1–2 passed. | The observed differences (D1, I1) match the Slice 06 code. |
| 6 | `401` unchanged (confirmed loss) | PASS | `confirmLossFor` unchanged outside a pending change. Tests: existing loss tests; "handles a 401 at once when no password change is in flight". | — |
| 7 | `204` wins over a concurrent `401` (both forms) | PASS | `beginPasswordChange` before the request, `finish` in `finally` ([PasswordChangePage.tsx:31-63](../../../../TransportManager-fe/src/pages/PasswordChangePage.tsx#L31-L63), [PasswordChangeRequiredPage.tsx:34-61](../../../../TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx#L34-L61)); `confirmLossFor` defers. Tests × 2 forms with the change committed and held, heartbeat `401` first; R9, R13, R15, R18 killed. | The real race is proven through its deterministic precondition (allowed by the slice). The user checked only the uncontested success notice in the browser. |
| 8 | Failed change + `401`: Slice 06 notice (including may-have-changed) | PASS | `finish` → `confirmLossFor` → `confirmLoss("sessionExpired")`, mapped by `passwordUncertain`. Tests: 400/500/network/timeout/own 401 × 2 forms; R10, R16 killed. | — |
| 9 | Cleared exactly once; nothing carries over | PASS | Version check plus `confirmLoss` once-guard. Tests: `clear` count 2 (established loss pattern), empty cache, clean next sign-in; sign-out once-guard test. | — |
| 10 | Retry evaluation-time test that fails without the refresh | PASS | Test "evaluates the answer to Retry at the time it arrives…"; R8 (refresh removed) killed it and 4 other tests. | — |
| 11 | No backend, API contract or generated-type change | PASS | The diff touches no backend file; `check:api` passed in my isolated build; `api-schema.d.ts` unchanged. | `dotnet build`/`dotnet test` reported, not rerun (no backend change). |
| 12 | Other Slice 06 behavior unchanged; tests not weakened | PASS | Test diffs remove one comment line only, with no assertion removed; the full suite passes. | F1 guards untested. |

### Tests and verification

**What the tests prove.** All tests mock only the HTTP layer (the axios adapter via `sessionTestServer`), not `AuthContext` or the API functions. They assert visible texts, `inert`/`aria-hidden`, preserved input values, request counts and statuses, `queryClient.clear` counts, cache contents, and the login notice. Notices are asserted again 5 s after everything has settled. The O3 tests hold the change response after the server-side commit, which deterministically reproduces "the heartbeat `401` arrives before the `204`".

**What they do not prove.** F1's three guards; the real-browser timing of the O3 race; the server-error screen at zero in a real browser.

**Independently reproduced** (isolated copy of `TransportManager-fe` in the scratchpad, with `node_modules` linked by a junction and a copy of the OpenAPI JSON):

- `npm run lint`: PASS.
- `npm test`: PASS, 7 files, 161 tests.
- `npm run build` (check:api + `tsc -b` + vite build): PASS.
- 10 full runs with a JUnit report each: 10/10 PASS, 161 tests and 0 failures every run.
- Red run (base production files from `6ed2fd4` with the new tests): 29 failed / 73 passed of 102. Every new server-error, zero-counting and O3 test failed for the expected reason (connection notice present, server texts missing, or no `Provera sesije` screen). The O6 test and the connectivity and no-change-in-flight guards passed, as expected.
- Mutations (my own `mutate.mjs`; each run executed tests, and each file was restored with an identical SHA-256): R1–R6, R8–R11, R13, R15, R16, R18 killed. R7 survived as an equivalent mutation. R12, R14, R17 survived (F1).

**Implementer-reported, not independently confirmed:** `dotnet build` and `dotnet test` (232/232); the curl probe of the anti-forgery endpoint; the implementer's mutation table (superseded by my own mutations for the required items).

**Manual (user-reported, real browser, after Pass 1):**

- Every step passed, including the optional 400 step on `Continue`.
- Both password changes showed the success notice.
- The differences from the script are consistent with the code: an `online` re-check runs at once (D1, I1).
- The `500` cases were not run.

**Required checks not run:** the `500` on `Continue` and the `500` at zero in the browser (no method without code changes was found; see "Handoff").

**Artifacts.**

- The isolated copies were in the scratchpad and have been deleted. The junctions were removed first, and the real `node_modules` was confirmed intact afterwards.
- Through the junction, `tsc -b` overwrote the ignored `TransportManager-fe/node_modules/.tmp/tsconfig.app.tsbuildinfo` and `tsconfig.node.tsbuildinfo` (19:00).
- The vite build wrote only into the scratchpad copy; the real `wwwroot` is unchanged (17:23, from the implementer's build).
- The run reports, the mutation script and its JSON reports remain in the scratchpad.
- `git status` was unchanged after verification.

### Scope assessment

The implementation stayed within the slice. Necessary supporting work:

- `sessionLossPending` and `beginPasswordChange` in the context API;
- the `DESIGN.md` refinements (confirmed by the user);
- the sign-out once-guard test, which restores coverage lost to the deferral.

There is no backend change, no new endpoint, and no work from the out-of-scope list (SQLITE_BUSY 503 mapping, concurrent sign-out 500, Review 1 O1, Playwright).

### Completion-report assessment

- Accurate:
  - the changed-file set (matches `git status --untracked-files=all` and the diff);
  - base and HEAD;
  - the red-run result (29 failed; 72 vs. my 73 passed, explained by the sign-out test added later);
  - the lint, test, build and 10-run results;
  - the scope statement;
  - the disclosure that the 500 cases are automated only.
- Overstated: "no session request after visibility/online/click/2 min". The click part does not reach the guarded code (F1, R12).
- Inaccurate script expectations: manual steps 1 and 2 (I1).
- M7a "survives by design": consistent with my reading. The two guards back each other up, and each one is caught when the other is removed.
- Not independently confirmed: the backend commands and the probe.

### Handoff

Ready to accept and proceed. F1 can be closed in a later test-only pass, and D1 needs the user's decision. Neither blocks the commit.

Optional manual step before committing (no code change): use an intercepting proxy, such as Fiddler or mitmproxy, between the browser and `https://localhost:7155` with a rule that answers `GET /api/auth/session` with `500`. Let the warning run out, and expect `Server trenutno ne može da potvrdi…` with `Pokušaj ponovo`, content hidden, and input kept. Then remove the rule and click `Pokušaj ponovo`.

#### Commit proposal — Slice 06a, Review 1

Include:

```
TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx
TransportManager-fe/src/components/SessionLifetimeMonitor.tsx
TransportManager-fe/src/context/AuthContext.tsx
TransportManager-fe/src/context/AuthContextDefinition.ts
TransportManager-fe/src/context/SessionLoss.test.tsx
TransportManager-fe/src/pages/PasswordChangePage.tsx
TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx
docs/DESIGN.md
docs/features/authentication/slices/06a-fix-session-request-failures.implementation.md
docs/features/authentication/slices/06a-fix-session-request-failures.review.md
```

Do not include (all ignored):

- `TransportManager-be/TransportManager.Api/wwwroot/` (build output);
- `TransportManager-fe/node_modules/` (including the `.tmp` tsbuildinfo files);
- `bin/` and `obj/` logs;
- the `transport-manager.db*` files;
- `.claude/settings.local.json` and `TransportManager-be/.claude/`;
- `docs/conversations/` (pre-existing, origin unknown).

Unexpected items: none. No untracked or ignored file attributable to the slice appeared beyond the build and log outputs the implementation record discloses.

Suggested message:

```
fix(auth): classify session request failures and let a password change win

A non-401 server error on the heartbeat, Continue or a session re-check is no
longer reported as a lost connection: Continue and the check at local zero show
their own server-error texts, and a server error at zero waits for Retry,
online or visibility without using up the automatic checks. While a password
change is in flight, a 401 from another request hides private content and the
change's outcome decides the notice, so a successful change always ends with
the password-changed notice. Adds a test that Retry refreshes the evaluation
time.

Slice 06a.
```

## Review 2 - 2026-10-21 - ACCEPT

- Base commit: `6ed2fd448a975249a31616d35cd81871db230d22` (`master`); HEAD: the same commit. Reviewed the uncommitted working tree on `claude/auth-fix-session-request-failures`.
- Implementation record reviewed: Pass 2 - 2026-10-21 - correction (Pass 1 was reviewed in Review 1).
- User-supplied evidence: "Manual testing: unchanged since Review 1 (Pass 2 changes tests and docs only)."

### Verdict

**ACCEPT.**

Pass 2 closes F1, D1 and I1 from Review 1 without changing production code.

- **F1.** Each of the three previously untested guards is now caught by its own test. I reran all 18 Review 1 mutations on the final tree: R12, R14 and R17 are now killed, each at the intended assertion. All other results match Review 1.
- **D1.** The `docs/DESIGN.md` sentence now records the user's decision, and it matches the code.
- **I1.** The corrected manual steps match the behavior the user observed.

Lint, the test suite, the build and 10 full runs all passed in my isolated copy. No defect, authoritative violation or material verification gap remains.

Remaining limitations, not blocking and unchanged from Review 1:

- The `500` on `Continue` and the `500` at local zero have not been run in a real browser. They use the same rendering path as the connectivity variant, which was checked in the browser. The optional proxy step is under "Handoff".
- The O3 race is proven only through its deterministic precondition, as the slice allows.

### Findings

#### Required findings

None.

#### Open decisions

None. D1 (Review 1) was decided by the user and recorded in `docs/DESIGN.md`.

#### Optional improvements

- **I2** — The slice's AC text for the `Nastavi sesiju` server-error message still says "disappears when a later renewal succeeds or the warning closes". It does not mention the passive re-check that `docs/DESIGN.md` now names (D1). This is not a conflict: the AC does not forbid the extra event, and `docs/DESIGN.md` is the cross-slice authority. A reader of the slice alone could still miss it.
- **R7** remains an equivalent mutation (see Review 1).

### Acceptance criteria

No production code changed in Pass 2. Evidence:

- Every Review 1 mutation anchor still matches exactly once.
- Every line Review 1 cited still shows the same code.
- `AuthContextDefinition.ts`, both password-change pages and `SessionLifetimeMonitor.test.tsx` keep their pre-Review 1 modification times (17:10–17:11).
- `AuthContext.tsx` and `SessionLifetimeMonitor.tsx` have newer times (19:39) that match the implementer's mutation restores.

Without a byte snapshot from Review 1, "identical" is strongly supported but not proven. The Review 1 evidence therefore carries over, together with the new evidence below.

| # | Criterion | Status | Evidence | Limitation |
|---|---|---|---|---|
| 1 | Heartbeat server error: nothing shown, no notice, not a loss, not retried | PASS | As in Review 1. R1 killed again (17 tests). | — |
| 2 | Passive re-check server error; warning still shown from the local deadline | PASS | As in Review 1. R1 killed again. | — |
| 3 | `Nastavi sesiju` server error: message shown, clickable again, removed on renewal or close | PASS | R3 killed again. `docs/DESIGN.md` now also names the confirming re-check (D1, user decision). | `500` automated only; `400` passed in the browser (Review 1). |
| 4 | At zero: server text, `Pokušaj ponovo`, content hidden, mounted and inert, input kept | PASS | R4, R5, R6, R8 killed again. | Real browser NOT VERIFIED (`500` not run); non-blocking, as in Review 1. |
| 5 | Connectivity unchanged | PASS | Unchanged tests pass. Manual steps 1–2 corrected to the observed behavior (I1). | — |
| 6 | `401` unchanged | PASS | "handles a 401 at once when no password change is in flight" passes. | — |
| 7 | `204` wins over a concurrent `401` (both forms) | PASS | R9, R13, R15, R18 killed again. The pending-state guards are now covered: R12 at [SessionLoss.test.tsx:506](../../../../TransportManager-fe/src/context/SessionLoss.test.tsx#L506) (`expected 7 to be 5`), R14 at [:407](../../../../TransportManager-fe/src/context/SessionLoss.test.tsx#L407), R17 at [:542](../../../../TransportManager-fe/src/context/SessionLoss.test.tsx#L542). | The race is proven through its deterministic precondition. |
| 8 | Failed change + `401` → Slice 06 notice | PASS | R10, R16 killed again. | — |
| 9 | Cleared exactly once; nothing carries over | PASS | `expectSingleClear` in all 15 O3 tests; the sign-in carry-over test passes. | — |
| 10 | Retry evaluation-time test | PASS | R8 killed again (5 tests). | — |
| 11 | No backend, API or generated-type change | PASS | No backend file in the diff. `check:api` passed in my build. | Backend commands not rerun (no backend change). |
| 12 | Other Slice 06 behavior unchanged; tests not weakened | PASS | Against base, the test diffs remove only one import line and one comment. The 2 min → 10 s wait affects only the O3 helper added in Pass 1 (see "Tests and verification"). | — |

### Tests and verification

**What the new tests prove** (`SessionLoss.test.tsx`, "password change and a concurrent 401"):

- **R12 test.**
  - The submit comes 45 s after the typing heartbeat, so it renews nothing; asserted as 1 activity call.
  - The deferred `401` comes from a visibility re-check.
  - 16 s later, past the 60 s throttle, a press reaches `renewSession`. The test asserts that no session, anti-forgery or activity request is sent.
  - The guarded path is now really exercised: removing the guard produces the anti-forgery request and the activity request (7 vs. 5).
- **R14 test.**
  - Before the submit, an offline visibility re-check sets the connection notice.
  - The pending screen must then show `Provera sesije...` with no button and no connection text.
  - The kill shows that the precondition holds at the time of the deferred `401`.
- **R17 test.**
  - The submit comes 5 s before the idle warning point, and the 10 s wait crosses it.
  - No warning dialog appears, the check screen stays, and no session request is sent. The last point also covers the timer-driven pre-warning re-check during the deferral.
- All three end with `204` → `passwordChanged` and a single clear. Each hold stays under 30 s, as the user required.

**The 2 min → 10 s change.** The shorter wait in `expectHiddenWithoutRequests` keeps the held change within the real 30 s request timeout, which the fake adapter does not enforce. It still covers:

- the visibility, `online` and press triggers, all dispatched before the wait;
- two ticks of the 5 s wake check ([SessionLifetimeMonitor.tsx:15](../../../../TransportManager-fe/src/components/SessionLifetimeMonitor.tsx#L15)).

The warning-point timer is covered separately by the R17 test, and R11 is still killed by 14 tests. It is not a weakening.

**What the tests do not prove:** the real-browser timing of the O3 race, and the `500` screens in a real browser.

**Independently reproduced.** Isolated copy of `TransportManager-fe` in the scratchpad, with `node_modules` through a junction and a copy of the OpenAPI JSON:

- `npm run lint`: exit 0.
- `npm test`: PASS, 7 files, 164 tests.
- `npm run build` (check:api + `tsc -b` + vite build): PASS. It produced the same asset names as the implementer's 19:40 build in the real `wwwroot` (`index-PYkgkEhd.js`, `index-CTVnfv6w.css`), so that build was made from the final code.
- 10 full runs with a JUnit report each: 10/10 PASS, 164 tests, 0 failures and 0 errors every run.
- Mutations, run with Review 1's `mutate.mjs` in a second isolated copy:
  - every run executed tests, and every file was restored with a matching SHA-256 and a byte comparison against the repository;
  - killed: R1–R6 and R8–R18;
  - survived: R7 (equivalent).

**Implementer-reported, not independently confirmed:**

- the implementer's M4, M5, M7b reruns (superseded by my R9, R13 and R10 kills);
- the backend commands from Pass 1.

The implementer's verification ran on the final code: the last test edit was at 19:36, the restores at 19:39, the build at 19:40 and the runs at 19:41–19:44.

**Manual.** Unchanged since Review 1, per the user, and consistent with Pass 2 changing only tests and docs. The `500` browser cases are still not run.

**Required checks not run:** none, apart from the non-blocking `500` browser cases.

**Artifacts.**

- Through the junction, `tsc -b` rewrote the ignored `TransportManager-fe/node_modules/.tmp/tsconfig.app.tsbuildinfo` and `tsconfig.node.tsbuildinfo` with identical content. I restored the backed-up copies, so the 19:40 timestamps are back.
- The vite build wrote only into the scratchpad copy.
- The junctions were removed before the copies were deleted, and the real `node_modules` was confirmed intact.
- The run reports, the mutation script and the mutation JSON files remain in the scratchpad.
- `git status --untracked-files=all` was unchanged before and after.

### Scope assessment

Within scope. Pass 2 changes only:

- `SessionLoss.test.tsx`: three tests, the optional `beforeSubmit` and `prepare` parameters, and the shorter hold;
- one sentence in `docs/DESIGN.md`, recording the user's D1 decision;
- the implementation record.

There is no production change and no out-of-scope work.

### Completion-report assessment

- Accurate:
  - "No production code changed" (strongly supported; see "Acceptance criteria");
  - the changed-file set;
  - the three test descriptions and their timing;
  - the R12, R14, R17 results, including the `expected 7 to be 5` message;
  - lint, 164 tests, build, 10/10 runs;
  - the D1 wording;
  - the corrected manual steps;
  - the Git state;
  - the remaining limitations.
- Accurate with a nuance: "the only change to existing tests is the hold wait". The tests affected are the Pass 1 O3 tests, not the pre-existing Slice 06 tests, and the change does not weaken them (see above).
- Not independently confirmed: the backend commands (not needed; no backend change).

### Handoff

Ready to accept and proceed.

Optional manual step before committing (unchanged from Review 1):

1. Put an intercepting proxy (for example Fiddler or mitmproxy) in front of `https://localhost:7155` with a rule that answers `GET /api/auth/session` with `500`.
2. Let the warning run out.
3. Expect `Server trenutno ne može da potvrdi…` with `Pokušaj ponovo`, the content hidden and the input kept.
4. Remove the rule and click `Pokušaj ponovo`.

#### Commit proposal — Slice 06a, Review 2

Include:

```
TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx
TransportManager-fe/src/components/SessionLifetimeMonitor.tsx
TransportManager-fe/src/context/AuthContext.tsx
TransportManager-fe/src/context/AuthContextDefinition.ts
TransportManager-fe/src/context/SessionLoss.test.tsx
TransportManager-fe/src/pages/PasswordChangePage.tsx
TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx
docs/DESIGN.md
docs/features/authentication/slices/06a-fix-session-request-failures.implementation.md
docs/features/authentication/slices/06a-fix-session-request-failures.review.md
```

Do not include (all ignored):

- `TransportManager-be/TransportManager.Api/wwwroot/` (build output, rebuilt at 19:40);
- `TransportManager-fe/node_modules/` (including the `.tmp` tsbuildinfo files);
- `bin/` and `obj/` logs;
- the `transport-manager.db*` files;
- `.claude/settings.local.json` and `TransportManager-be/.claude/`;
- `docs/conversations/` (pre-existing, origin unknown).

Unexpected items: none.

Suggested message:

```
fix(auth): classify session request failures and let a password change win

A non-401 server error on the heartbeat, Continue or a session re-check is no
longer reported as a lost connection: Continue and the check at local zero show
their own server-error texts, and a server error at zero waits for Retry,
online or visibility without using up the automatic checks. While a password
change is in flight, a 401 from another request hides private content and the
change's outcome decides the notice, so a successful change always ends with
the password-changed notice. Adds a test that Retry refreshes the evaluation
time, and tests for every guard of the pending-loss state.

Slice 06a.
```
