# Review record — Infrastructure slice 05: Find and fix the cause of the frontend test timeouts

## Review 1 - 2026-11-25 - CHANGES REQUIRED

- Base commit: `6f2c3df` (`master`); HEAD: `6f2c3df`. Reviewed: the uncommitted working tree (`AGENTS.md`, `TransportManager-fe/vite.config.ts`, the implementation record).
- Implementation-record pass reviewed: Pass 6 (complete), with Passes 1–5 as history.

### Verdict

**CHANGES REQUIRED.** The fix (`maxWorkers: "50%"`) is correct, is in the shared place, and removes the failure type it targets: the slowest test with the 5 s limit stays at most 3.3 s under backend load. But in my independent batch under the same backend load, 1 of 10 runs still failed with a timeout. The rest of that run ran at normal speed and only one test stalled, so load does not explain it. The test is one of the race-shaped session tests named in the slice. The record's cause therefore does not cover every failure, and its conclusion on the race hypothesis ("no evidence that it contributes") is contradicted. In idle conditions, the slice's normal conditions, my 10 runs had 0 failures.

### Findings

#### Required

1. **P1 — Defect: a full run still times out for a reason that is not load; a race-shaped session test stalls on its own.**
   - Requirement: the goal (a full run no longer fails with timeouts), "Cause proven", "Race hypothesis checked separately", and the pass criterion (0 timeouts in 20 after-fix runs under the agreed backend load).
   - Evidence: in my backend-load batch (6 workers, the final code), run 7 failed `TransportManager-fe/src/layouts/AppLayout.test.tsx` "menu on a narrow screen with the session warning › stays open, with the warning, when Escape is pressed in the session warning" with `Test timed out in 5000ms` (5,036 ms). The same test took 113–199 ms in my 10 idle runs and 257–365 ms in my other 9 loaded runs. All other tests of run 7 ran at the speed of the other loaded runs: per-test ratio p10 ×0.90, median ×1.03, p90 ×1.22; only this test was ×17.6. The run itself took 89.9 s, within the 84.9–91.4 s of the batch. In the implementer's preserved results this test ran 116 times and never took more than 1.5 s, so the stall is rare.
   - This test is the third item in the slice's race hypothesis. Its helper `openMenuWithIdleWarning` (`AppLayout.test.tsx`, about line 370) clicks the menu button, which counts as activity, and right after that advances the fake clock by 125 s with `installTestClock` (`src/test/sessionTestServer.ts`, `shouldAdvanceTime: true`). The stack trace names only the `it` line, so I could not see which step hung.
   - Smallest correction boundary: find which step of this test hangs (a step-timing probe or a deterministic probe of the click-then-advance order); if it is the shared race shape, fix it once where it originates, by waiting for a concrete observable condition as in UI-restyle slice 01a; then repeat the 20-run after-fix batch. Limits and assertions stay unchanged.

2. **P2 — Verification gap: the proven cause explains only one of the recorded failure types, but the record marks "Cause proven" as PASS.**
   - Requirement: "Cause proven" asks for the cause of the recorded failures, with evidence.
   - Evidence from the record and the earlier records:
     - Proven: with 11 workers the suite fills the CPU on its own. Any other load slows every test by about the same factor, and the user-list test crosses 5 s at about ×2. This explains the single `UsersPage.test.tsx` timeouts at 100–134 s.
     - Not explained:
       - UI-restyle 03a, Pass 2, run 1: 9 timeouts, 6 of them in `PasswordChangePage.test.tsx`, in a run only ×1.56 slower than normal (141.9 s against about 91 s). In my runs the slowest `PasswordChangePage.test.tsx` test takes about 0.9 s at idle; an even slowdown of ×1.56 cannot bring it to 5 s.
       - Pass 5, runs 2 and 3 of this slice: 12 failures across files at 53–66 % average CPU, while the sampler itself stalled. They happened with the fix in place.
     - The record's Pass 2 notes "another, unidentified source", and Pass 6 lists the Pass 5 stall as unexplained. But the criterion status says PASS.
   - Smallest correction boundary: state in the record what the proven cause covers and what it does not, and set the criterion to match. If finding 1 shows that a test-specific hang explains these patterns too, record that evidence.

#### Open decisions

- **Repeating an after-fix batch.** The first 20-run batch failed (2 runs), and the second passed. Counting all after-fix runs under backend load: 2 of 40 runs failed in the implementer's batches and 1 of 10 in mine. Decision needed: whether the pass criterion means "one batch of 20 without a timeout" or "no timeout in any after-fix run". With finding 1 open, the question arises again after the correction.

#### Optional improvements

- `vite.config.ts` comment: "(6 of 12 here)" describes this machine; on another machine `"50%"` gives a different number. No effect on behavior.

### Acceptance criteria

| Criterion | Status | Evidence and limitation |
|---|---|---|
| Cause proven | NOT VERIFIED | Proven for even CPU slowdown (record Passes 1–4; numbers match the preserved per-run files). Not proven for the multi-file failures (03a; Pass 5 runs 2–3) or for the single-test stall in my run 7 (findings 1, 2). |
| Race hypothesis checked separately | FAIL | The record concludes "no evidence" from the absence of failures and ran no probe. My run 7 shows a race-shaped test stalling while the rest of the run was normal (finding 1). |
| Fixed where it originates | PASS (for the proven cause) | `maxWorkers: "50%"` in the shared Vitest configuration. Vitest 5.0.3 turns it into `round(0.5 × 12) = 6` (`getWorkersCountByPercentage`); my `createVitest` probe in the copy reported `resolved maxWorkers: 6`. Not a fix for finding 1. |
| Limits unchanged | PASS | Diff: no `testTimeout`, test-level limit, or `asyncUtilTimeout` change. |
| What tests check is unchanged | PASS | Diff: no test file changed. |
| Pass criterion | NOT VERIFIED | Implementer's second batch: 20 of 20 passed, which the preserved summary supports. My batch under the same load: 1 of 10 failed (finding 1). |

### Tests and verification

- **What the evidence proves:** with 6 workers the suite has enough headroom under backend load for the slow user-list test: 3.1 s median and 3.3 s max in my batch, against 4.5 s median and 4.9 s max with 11 workers in Pass 2. At idle, all 10 of my runs passed: Vitest duration 28.5 s once (the first run), then 44.0–46.6 s.
- **What it does not prove:** that no test-specific hang remains. One exists (finding 1). It also leaves the slow period of Pass 5 unexplained.
- **Independently reproduced:**
  - 10 full runs at idle: 0 failures.
  - 10 full runs with `dotnet test TransportManager.sln --no-build` running alongside (as in the record): 1 run with 1 timeout (finding 1). Vitest duration 84.9–91.4 s, median about 88 s.
  - The worker count resolved from the config: 6.
  - The record's batch results, checked against the implementer's preserved per-run summaries in the session scratchpad: they match.
  - The after-fix batches used the config file, not `VITEST_MAX_WORKERS`: the batch script sets no variable, and `vite.config.ts` was last written at 19:10, before both batches.
- **Supported by preserved output, not rerun:** `npm run lint` and `npm run build`; their logs are dated 20:00, after the last code change at 19:10.
- **Conditions:** the user confirmed an idle machine (Chrome with 18 tabs open, as in the implementer's batches). Power plan Balanced. The C# Dev Kit build host was running, as in the implementer's batches.
- **Where my checks ran:** a copy of `TransportManager-fe` (without `node_modules`) in the review session's scratchpad, upper-case drive letter, with a directory junction to the real `node_modules`. The backend load ran from the repository with the existing build.
- **Artifacts created or changed:**
  - `TransportManager-fe/node_modules/.vite/vitest/.../results.json` (Vitest's result cache, ignored by Git) was rewritten.
  - Stopping the backend runs part-way left 19 temporary test databases, each with `-wal` and `-shm` files (57 files), in `%TEMP%`. I deleted exactly these 57 files.
  - The copy and the junction were removed; the real `node_modules` was checked to be intact. Result files and scripts remain in the review session's scratchpad.
  - `git status` before and after: unchanged.

### Scope assessment

Within the slice:

- the shared Vitest setting;
- the `AGENTS.md` rule, which the stop condition for overlapping runs names as the fix (text given by the user).

No app code, backend test, or test file was changed. The temporary instrumentation was restored; `git diff` shows no test file.

### Completion-report assessment

- **Accurate:**
  - the measured numbers (checked against the preserved files);
  - the changed-file list and the Git state;
  - the disclosure of the failed first after-fix batch and of the unexplained slow period;
  - the statement that no deterministic race probe was run.
- **Overstated:**
  - "Cause proven: PASS" (finding 2);
  - "Race hypothesis checked separately: PASS": the record's own text says that only the absence of failures was observed;
  - "Over all batches there is no evidence that the race contributes" (contradicted by finding 1).
- **Incomplete:** the record does not explain why the earlier multi-file failures fit the proven cause.

### Handoff

Return to implementation with these corrections:

1. Find which step of the AppLayout test "stays open, with the warning, when Escape is pressed in the session warning" hangs, and fix the hang where it originates. If it is the activity-then-clock-advance race that the slice names, fix it in the shared place, with a wait for an observable condition, without changing limits or assertions.
2. Correct the record's statements on the cause and on the race hypothesis.
3. Repeat the 20-run after-fix batch under the agreed load, announced to the user before it starts, and decide the open question about repeated batches.

## Review 2 - 2026-11-26 - ACCEPT

- Base commit: `6f2c3df` (`master`); HEAD: `6f2c3df`. Reviewed: the uncommitted working tree (`AGENTS.md`, `TransportManager-fe/vite.config.ts`, `TransportManager-fe/src/test/sessionTestServer.ts`, `AppLayout.test.tsx`, `DialogSessionInteraction.test.tsx`, `SessionLifetimeMonitor.test.tsx`, the implementation record).
- Implementation-record pass reviewed: Pass 7 (correction for Review 1), with Passes 1–6 as history.

### Verdict

**ACCEPT.** Both findings of Review 1 are resolved.

- **The race:** the session-renewal race that caused Review 1's timeout is real. A test clicks or types, which renews the idle period, then moves the fake clock while the renewal answer is still on its way. I reproduced it on demand on `master`: 20–44 failures in the three session test files. The new shared helper removes it: 0 failures under the same forcing, apart from one test that the forcing itself breaks in both versions. When I deliberately broke the helper, the forcing caught it.
- **The record:** it now separates what the proven causes explain from what stays unexplained.
- **Full runs:** my independent 20 runs on the final code (10 idle, 10 with the backend tests running alongside) had 0 failures and no sign of a machine-wide stall.
- **Limitation:** the race fix rests on forced runs, not on natural failures. The race was rare before the fix: about 1 failure in more than 100 natural runs of the affected test.

### Findings

#### Required

None.

#### Open decisions

None. Review 1's open decision (how to count a repeated after-fix batch) was decided by the user on 2026-11-26 and is recorded in Pass 7.

#### Optional improvements

1. **The helper's comment says a little more than it does.** `holdNextRenewal()` in `TransportManager-fe/src/test/sessionTestServer.ts` says `release()` "resolves once the held answer has been delivered". It actually resolves once the fake server has produced the answer. If a test also set `server.state.latencyMs`, the fake adapter would still wait that long before delivering, and the helper's `act` could end first. No test combines the two today; my probe that delays the server's answer passes. A comment wording fix, or awaiting the adapter's delivery, would close it.
2. **No permanent guard for new tests of the same shape.** A future test that clicks and then advances the clock without `renewedBy` can bring the race back, and only rare full-run failures would show it. The slice excludes new tests beyond the evidence, so this is not required.
3. **The `vite.config.ts` comment** still says "(6 of 12 here)", which describes this machine (left open since Review 1).
4. **The spy stays installed in `AppLayout.test.tsx`.** That file calls no `vi.restoreAllMocks()`, so the `document.addEventListener` spy stays for its later tests. The spy passes calls through and is cleared on each `trackActivityRenewal()`; no effect today.

### Acceptance criteria

| Criterion | Status | Evidence and limitation |
|---|---|---|
| Cause proven | PASS | Two causes, each with evidence. (1) With 11 workers the suite fills the CPU on its own, and any other load slows every test evenly (Passes 1–4; checked against preserved files in Review 1). (2) The race between click-then-clock-advance and the renewal answer (Pass 7; reproduced independently here, same failure counts per forcing mode). What is left unexplained is stated: the Pass 5 stall, classified by the user as a machine-wide stall, and the UI-restyle 03a run before the fix, recorded as unexplained. |
| Race hypothesis checked separately | PASS | Separate forced probe, kept apart from the load evidence. My independent reproduction is below. Review 1's run-7 test (AppLayout "stays open, with the warning, when Escape…") fails on `master` under every forcing and passes with the fix. |
| Fixed where it originates | PASS | Load: `maxWorkers: "50%"` in the shared Vitest configuration (resolves to 6 here, Review 1). Race: one shared helper, `trackActivityRenewal()` in `src/test/sessionTestServer.ts`, used by the shared steps `openMenuWithIdleWarning`, `openDialog` and `failAtZero`, and by the two tests with their own steps. The 01a local helper `holdFirstRenewal` was folded into the shared one. |
| Limits unchanged | PASS | Diff: no `testTimeout`, test-level timeout, or `asyncUtilTimeout` change. `src/test/setup.ts` is unchanged. |
| What tests check is unchanged | PASS | Diff: no assertion changed or removed, no test removed or skipped. Only steps before a clock advance changed, to wait for observable conditions: the monitor's `pointerdown` listener is registered, the renewal request was sent, and its answer was released and applied inside `act`. "leaves Tab and Escape…" now has its click renewal answered before it goes offline; before the change that was timing-dependent. The scenario it checks (offline at local zero, inert layout) and its assertions are the same. |
| Pass criterion (user's definition, 2026-11-26) | PASS | The final batch of 20 under backend load had 0 failures (implementer-reported). My independent 10 loaded runs and 10 idle runs: 0 failures. Every after-fix failure is accounted for: Review 1's run 7 by the proven race, and Pass 5 runs 2–3 by the recorded stall evidence. Limitation: the implementer's final batch and mine ran with Chrome closed; the before-fix baseline and Review 1 ran with Chrome open (18 tabs). |

### Tests and verification

- **What the evidence proves:**
  - With the forcing that reliably breaks the race-shaped tests on `master`, the fixed tests pass.
  - The helper's two key waits are each necessary: removing either one brings failures back.
  - With 6 workers, the suite has headroom under backend load. The slowest test with the 5 s limit took 3.43 s at most.
- **What it does not prove:**
  - That the race can no longer happen naturally. It was too rare to measure directly, so the forced runs stand in for that.
  - The source of the Pass 5 stall (accepted as recorded stall evidence by the user's decision).
- **Independently reproduced (2026-11-26, 01:27–02:14):**
  - **Forced-race probe:** the three session test files, run in copies of `master` and of the working tree. An environment-switched delay was added to the copies' fake server, active only while the fake clock is installed. "Token" delays `GET /auth/antiforgery`; "answer" delays `POST /auth/session/activity`. Both delays are in fake time, before the server answers.

    | Forcing | `master` | Fixed |
    |---|---|---|
    | none | 0 of 130 failed | 0 of 130 failed |
    | token 100 ms | 20 failed | 1 failed |
    | token 1000 ms | 21 failed | 1 failed |
    | answer 100 ms | 35 failed | 0 failed |
    | answer 1000 ms | 44 failed | 0 failed |

    - The one failure in the fixed version is "renews on the first interaction after each throttle window and not otherwise" (`SessionLifetimeMonitor.test.tsx`, about 95 ms). It counts the renewal requests right after the interaction, and the token delay holds back the request itself. It fails the same way on `master`, does not move the clock, and is not a timeout risk, as the record says.
    - On `master`, the failures are in all three files. Under answer forcing at 1000 ms: 32 `DialogSessionInteraction`, 9 `SessionLifetimeMonitor` and 3 `AppLayout` tests failed. All failures are "Unable to find" the warning or check screen, at 4.8–5.2 s.
    - The counts equal those in the record's Pass 7 table.
  - **Mutations of the fixed helper (probe copy, restored; hash matched afterwards):**
    - Releasing the held answer without awaiting it inside `act`: 44 failures under answer forcing at 1000 ms, the same as `master`.
    - Removing the wait for the renewal request to be sent: 10 failures under token forcing at 1000 ms.
  - **10 full runs, idle:** 490 of 490 passed each time. Wall time 49–59 s. Slowest test at most 1.63 s. Average CPU 52–57 %. No CPU-sampler gap over 3 s.
  - **10 full runs with `dotnet test TransportManager.sln --no-build` looping alongside:** 490 of 490 passed each time. Wall time 113–118 s. Average CPU 91–95 %.
    - `UsersPage` "requests the list with each changed control…": median 2.99 s, max 3.43 s.
    - Race-shaped tests (median / max): AppLayout "stays open… Escape" 0.29 / 0.34 s; "adds the warning's controls…" 0.45 / 0.59 s; "leaves Tab and Escape…" 0.32 / 0.34 s; "hides but keeps private content…" 0.84 / 0.91 s.
    - CPU-sampler gaps over 3 s: one each in runs 3 (6 s) and 4 (3.6 s). Available memory 4,019–5,947 MB. Hard page reads at most 3,396 per second (run 1), otherwise at most 457. Disk queue at most 3. No sign of a stall.
  - `npm run lint` and `npm run build` (including `check:api` and `tsc -b`): PASS.
- **Samplers:** the same kinds as the implementation's batches, in every run.
  - CPU, once per second: machine total and the five busiest processes.
  - Memory and disk, every 1.5 s: available memory, page reads and pages input per second, disk busy %, bytes per second, queue length, Chrome and SQL Server working sets, and the six largest processes.
- **Conditions:** the user confirmed the machine was idle, Chrome closed, nothing else running. Power plan Balanced (`381b4222-f694-41f0-9685-ff5bb260df2e`). The C# Dev Kit `dotnet` host was running (started 2026-11-25), as in earlier batches.
- **Implementer-reported, not independently confirmed:** Pass 7's 20-run final batch (I did not re-read its preserved files), and the byte comparison of the tested files with the repository.
- **Required checks not run:** none.
- **Where my checks ran:** copies in the review session's scratchpad: the working tree, `master` (from `git archive master`), and probe versions of both. Each copy had a directory junction to the real `node_modules` and ran from an upper-case drive letter. The working-tree copy was checked identical to the repository's `TransportManager-fe/src` before the runs.
- **Artifacts created or changed:**
  - `TransportManager-fe/node_modules/.vite/vitest/…` (Vitest result cache, ignored by Git) was rewritten.
  - 6 backend log files, `log-20261126_009.txt` to `_014.txt`, in `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/` (ignored build output) were written by the backend load runs. They were left in place.
  - 30 temporary test database files created by the stopped backend runs in `%TEMP%` were deleted. The 408 older files were left alone.
  - The build output of `npm run build` went into the scratchpad copy, not into the repository's `wwwroot`.
  - The copies and junctions were removed, and the real `node_modules` is intact. Scripts and result files remain in the review session's scratchpad. No backend test process was left running.
  - `git status --untracked-files=all` was the same before and after.

### Scope assessment

The work stayed within the slice:

- the shared Vitest setting;
- the `AGENTS.md` rule named by the stop condition, in the user's own text;
- one shared test helper;
- steps before clock advances in the three test files that have the race shape.

The fix covers more tests than the eight the slice listed. The probe shows they share the same shape, so that is necessary supporting work, not scope creep. No app code and no backend file changed.

### Completion-report assessment

- **Accurate:**
  - the mechanism and the forced-probe numbers (reproduced exactly);
  - the changed-file list and the Git state;
  - the scope statement;
  - the disclosure that the evidence for the fix is forced, not natural;
  - the classification of the earlier failures per the user's decisions;
  - the Chrome-closed limitation;
  - lint and build.
- **Imprecise:**
  - "the eight tests that use `openDialog`" means eight tests per dialog kind (32 tests over four kinds).
  - `release()` "resolves once the held answer is delivered" holds only while `latencyMs` is 0 (optional improvement 1).
- **Unsupported or contradicted:** none.

### Handoff

Ready to accept and proceed. Nothing to check by hand: the change touches only the test setup, and no part depends on a real browser.

#### Commit proposal — Slice 05, Review 2

Paths that belong to the slice:

```text
AGENTS.md
TransportManager-fe/vite.config.ts
TransportManager-fe/src/test/sessionTestServer.ts
TransportManager-fe/src/layouts/AppLayout.test.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx
docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md
docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.review.md
```

Not to include (all ignored by Git, none shown by `git status`):

- `TransportManager-be/TransportManager.Api/wwwroot/` and `TransportManager-be/TransportManager.Api/openapi/`: build output;
- `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/`: logs from the backend load runs;
- `TransportManager-fe/node_modules/.vite/`: Vitest cache.

Unexpected items: none.

Suggested commit message:

```text
test(infrastructure): fix the frontend test timeouts

Limit Vitest to half the logical processors: the default filled the CPU
on its own, so any other load slowed every test until the slowest one
crossed its 5 s limit.

Add trackActivityRenewal() to the shared session test server: tests
that click or type and then move the fake clock now wait until the
activity renewal is sent and its answer applied, instead of racing it.

Add the AGENTS.md rule not to run the frontend tests alongside other
runs, and to rerun and report a slow failed run.
```
