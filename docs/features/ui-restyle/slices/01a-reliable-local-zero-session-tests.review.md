# Slice 01a — Make the local-zero session tests reliable: review record

## Review 1 - 2026-11-22 - ACCEPT

- Base commit: `6df981c880b6143f89e3987bd9436e7f64f35ba8` (`master`).
- HEAD reviewed: `8f986541258ca71e82bb0bfe27d497f7a0630bcf`, "test(ui-restyle): make the local-zero session tests reliable". Dejan committed the slice after the implementation record was written, so the record's Git-state line ("HEAD is the same commit" as the base) describes the moment before that commit. This is not an implementation problem.
- Implementation-record pass reviewed: Pass 1 (2026-11-22, initial).

### Verdict

**ACCEPT.** The cause is confirmed independently, and the fix removes it. When the test's renewal answer arrives during the long 26-minute clock advance, React applies the renewed deadlines only when that advance ends. The monitor then skips the idle warning. The fixed start-up step releases that answer inside its own `act` call, so React applies it before the clock moves.

- In my own forced runs, the original step and a variant of the fix without that `act` call both failed with exactly the reported message. The committed fix passed under the same forcing.
- 20 full runs found no failure of a local-zero test.

Limitation: no permanent test forces the race. If someone later removes the `act` call, the tests would only fail again occasionally (see the optional improvement).

### Findings

Required findings: None.

Open decisions: None. The monitor's evaluation of the phase with a stored time was already decided by the user (2026-11-22): it is an observation, not a production defect. It is not raised again.

Optional improvements:

1. **P3 Optional improvement — no permanent guard for the race.** If the `act` call around `renewal.release()` in `failAtZero` (`TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`) were removed, the eight local-zero tests would still pass on a normal machine. They would fail only when the race occurs, as before the slice. My mutation shows the `act` call carries the fix. A short comment already explains why it is there. A permanent forced variant (the renewal's token request delayed by fake time) would make that regression fail every time. The slice does not require one: its first criterion allows the confirmation to live in the record.

### Acceptance criteria

| Criterion | Status | Evidence | Limitation |
|---|---|---|---|
| The confirmed cause is identified and stated in the record, with how it was confirmed | PASS | The record explains the mechanism: React's async `act` holds updates until its callback ends, so the old 25:00 timer and the renewed deadlines are applied together at 26:00, and the monitor schedules its next evaluation for expiry. I read `act` in the installed `react/cjs/react.development.js` 19.3.0 (`recursivelyFlushAsyncActWork`): it flushes queued work only after the callback resolves, between `setImmediate` steps. Independent forcing: I delayed the token request (`GET /auth/antiforgery`) by 100 ms and by 1000 ms of fake time, so the renewal was sent and answered during the advance. All eight local-zero tests on the original step failed in both cases. With the test limit raised only for diagnosis, the message was exactly `Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"`. | The race was not seen naturally, either by the implementer or in my 20 runs. It is evidenced only by forcing. The criterion allows this. |
| Before each clock advance whose outcome depends on it, the step waits for a concrete condition, never a fixed delay or extra fixed clock advance | PASS | `failAtZero` waits until the monitor has attached its `pointerdown` listener, then types. It waits until the renewal request was sent (`server.calls(...) === 1`), then releases the held answer inside `act`. The path from the answer to `setSession` uses only promises: the custom test adapter, synchronous interceptors in `src/api/api.ts`, `renewSessionActivity`, and `renewSession` in `AuthContext.tsx`. So `act` returns only after React has applied the deadlines and the monitor has replaced its timer. Under the same forcing, the fix passed all eight tests. The step adds no delay, and its only clock advances are the original 26-minute and 5-minute ones. | None |
| Per-test limit (5 s) and shared wait limit (3 s) unchanged; no test-specific limit raised | PASS | `git diff 6df981c 8f98654` touches only the test file and the implementation record. `src/test/setup.ts` (3 s) and `vite.config.ts` (default 5 s) are unchanged. The diff passes no timeout argument. | None |
| What each local-zero test asserts, and the order of its steps, is unchanged apart from the added wait | PASS | The diff changes only the body of `failAtZero` and adds `holdFirstRenewal` above it. The eight test bodies are byte-identical. The original step order (start, type, advance 26 minutes, idle warning, failure at zero, advance 5 minutes) is kept, with the waits inserted between steps. The spy on `document.addEventListener` calls through and does not change behavior. The assertion "exactly one renewal in total" still holds: the second and later renewals would not be held. | None |
| Production code of the session monitor unchanged | PASS | No production file is in the diff. The stored-time observation was returned to the user as a decision before any change, as the criterion requires. | None |
| Verification: at least 20 full runs in a row on one build, with per-run capture, no local-zero failure | PASS | Independently reproduced: 20 consecutive runs in an isolated copy of commit `8f98654`. Each run's console output and JSON report were saved. The local-zero tests passed 160 of 160 times. Run 5 had one failure outside the slice (see below). | None |
| Verification: compare the local-zero durations with Review 2 | PASS | Slowest local-zero test per run in my runs: 473–940 ms; runs 11–20, with no other load on the machine: 654–791 ms. Review 2 measured 755–875 ms on the Slice 01 branch and 384–506 ms on the base. The implementer reported 664–767 ms. The added waits do not make these tests slower than the branch was before the fix. | Runs 1–10 overlapped my probe runs, which explains the 904–940 ms peaks. |
| Verification: `npm run lint` and `npm run build` | PASS | Independently reproduced in the isolated copy: both exit 0. The build includes `check:api` and `tsc -b`. | None |

### Tests and verification

**What the tests prove.** The eight local-zero tests reach the idle warning and then the check at local zero on `/lozinka` with unsaved input. The start-up order is now fixed: listener attached, renewal sent, renewal applied, clock advanced. My forcing shows that the fixed step passes when the renewal is sent late, which is the situation that broke the original step.

**What they do not prove.** No permanent test makes the race happen; see the optional improvement. The `holdFirstRenewal` cases where a second renewal arrives while the first is held do not occur in these tests. The application joins a renewal that is still running instead of sending a second one. That behavior was checked only by the implementer's temporary test. My reading of the code agrees: the override answers later renewals directly and is removed on release.

**Independently reproduced checks** (isolated copies of commit `8f98654` in the scratchpad, each with `node_modules` linked to the repository's):

- Mutation and forcing probes, filtered to the eight local-zero tests:
  - The committed step, no forcing: 8 of 8 passed.
  - The committed step, token request delayed by 1000 ms and by 100 ms: 8 of 8 passed in each case.
  - The original step, same two delays: 8 of 8 failed in each case.
  - The committed step with `act` removed around `renewal.release()`, no forcing: 8 of 8 failed.
  - With the normal 5-second limit, the failures show as `Test timed out in 5000ms`. Rerun with `--testTimeout=20000` (diagnosis only), the 502 case of both failing variants reports exactly the original message at the idle-warning wait inside `failAtZero`. The committed step under forcing passed.
- 20 consecutive full runs: 19 runs passed 438 of 438. Run 5 passed 437 of 438. Its failing test: `src/pages/UsersPage.test.tsx` › "user list page" › "requests the list with each changed control and returns to the first page", `Error: Test timed out in 5000ms.` (5062 ms). This is the same unrelated test, and the same message, as in the implementer's slowed batch. It ran while my probe runs were loading the machine (16:18:56–16:20:16). The slice does not touch this test. It passed in the other 19 runs.
- `npm run lint`: exit 0. `npm run build`: exit 0.

**Implementer-reported checks not independently confirmed:**

- The implementer's own forcing file, which delayed the renewal answer itself. My equivalent forcing delayed the token request.
- The 15 instrumented runs of the original step.
- The temporary check of `holdFirstRenewal`'s handling of second and third renewals.
- The aborted slowed batch.

**Required checks not run:** None.

**Artifacts.**

- Created: the two copies, the probe files and the run logs, all in the scratchpad. The copies and probes were deleted. Their `node_modules` links were removed first, and the repository's `node_modules` was confirmed intact. The run logs and JSON reports are kept in the scratchpad folder `review01a\runs`.
- Through the shared `node_modules`, `tsc -b` and Vitest may have updated the repository's ignored `node_modules/.tmp/*.tsbuildinfo` and the Vitest cache.
- The build wrote only into the copy's own `TransportManager-be/TransportManager.Api/wwwroot`, which was deleted. The repository's `wwwroot` was not touched by this review.
- `git status` of the repository stayed clean.

### Scope assessment

The slice stayed within its scope: one start-up step and one helper in one test file, plus the implementation record.

- The other tests with the same pattern (type or click, then advance the clock right away) are only listed in the record, as the slice requires.
- No session rule, text, timer, dialog behavior, layout speed or time limit changed.

### Completion-report assessment

- **Accurate:**
  - the changed-file set;
  - the description of the fix;
  - the mechanism of the cause (matches the React source);
  - the forcing results (reproduced with a different but equivalent forcing);
  - no production change;
  - the lint and build results;
  - the 20-run result (reproduced);
  - the disclosure that the race was not seen naturally and has no permanent forcing test.
- **Outdated, not wrong:** "HEAD is the same commit" and "the working tree contains only this slice's changes". Both were true when the record was written; Dejan has since committed the slice as `8f98654`.
- **Not independently confirmed:** the `holdFirstRenewal` multi-renewal check and the instrumented diagnostic runs (see above).
- **Durations:** the reported 664–767 ms matches my unloaded runs 11–20 (654–791 ms).

### Handoff

Ready to accept and proceed.

**Commit proposal — Slice 01a, Review 1**

The slice code and its implementation record are already committed as `8f98654`. Only this review record remains:

```
docs/features/ui-restyle/slices/01a-reliable-local-zero-session-tests.review.md
```

Not to include: nothing else is present in the working tree. Ignored items that the review may have updated: `TransportManager-fe/node_modules/.tmp/*.tsbuildinfo` and the Vitest cache. Nothing unexpected appeared.

Suggested commit message:

```
docs(ui-restyle): review of the local-zero session test slice

Review 1 accepts Slice 01a. The forced race fails the original
start-up step and passes the fixed one; 20 full runs show no
local-zero failure.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
