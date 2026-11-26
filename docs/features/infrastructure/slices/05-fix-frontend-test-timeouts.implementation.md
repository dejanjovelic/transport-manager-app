# Implementation record — Infrastructure slice 05: Find and fix the cause of the frontend test timeouts

## Pass 1 - 2026-11-25 - initial (stopped)

### Stop condition

**The baseline shows no timeout.** 10 full runs on unchanged `master` code, under normal conditions, finished with 490 of 490 tests passing every time. The slice says that implementation then stops and the user decides whether to measure under a defined load.

### Conditions of the baseline batch

- The user confirmed before the batch that the machine was idle, plugged in, and that no other test run, build, or development server of this repository was running.
- Power plan: Balanced (`381b4222-f694-41f0-9685-ff5bb260df2e`).
- CPU: Intel Core i5-12450H, 8 cores (4 performance, 4 efficient), 12 logical processors. Node 26.5.1, Vitest 5.0.3.
- Parallel workers: Vitest's default for `vitest run` is `availableParallelism() - 1` (`node_modules/vitest/dist/chunks/index.DpLw24bj.js`, `getEffectiveMaxWorkers`), so 11 workers. `vite.config.ts` sets no `maxWorkers`.
- Each run started from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter) with `npx vitest run --reporter=default --reporter=json --outputFile.json=<run file>`. A sampler recorded total CPU and the five busiest processes once per second during each run. Scripts and result files are in the session scratchpad, not in the repository.

### Baseline results (10 runs, unchanged code)

| Run | Failed | Vitest duration (s) | Average CPU |
|---|---|---|---|
| 1 | 0 | 58.5 | 90 % |
| 2 | 0 | 50.8 | 87 % |
| 3 | 0 | 52.7 | 90 % |
| 4 | 0 | 53.4 | 88 % |
| 5 | 0 | 49.3 | 85 % |
| 6 | 0 | 49.0 | 85 % |
| 7 | 0 | 50.3 | 87 % |
| 8 | 0 | 53.5 | 88 % |
| 9 | 0 | 52.5 | 88 % |
| 10 | 0 | 49.8 | 86 % |

- Vitest duration: min 49.0 s, median 51.7 s, max 58.5 s. A preceding single check run (same script) took 77.2 s, also without failure.
- Share of the reported duration: tests 47–50 %, environment (jsdom) set-up 32–33 %, import 9–11 %, setup 6–7 %, transform 2–3 %.
- Timeout failures: 0 of 4,900 test executions.

Slowest files (median / max seconds, from first to last test of the file):

| File | Median | Max |
|---|---|---|
| `DialogSessionInteraction.test.tsx` | 30.5 | 33.3 |
| `UsersPage.test.tsx` | 29.9 | 33.5 |
| `SessionLifetimeMonitor.test.tsx` | 23.8 | 26.8 |
| `SessionLoss.test.tsx` | 18.8 | 20.3 |
| `ChangeUserRoleDialog.test.tsx` | 18.8 | 20.8 |
| `PasswordChangePage.test.tsx` | 10.0 | 10.5 |
| `App.test.tsx` | 9.5 | 10.1 |
| `DriversPage.test.tsx` | 3.6 | 3.9 |

Slowest tests (median / max seconds; limit 5 s):

| Test | Median | Max |
|---|---|---|
| `DialogSessionInteraction` — create dialog keeps the idle warning visible and "Nastavi sesiju" operable | 2.9 | 3.2 |
| `UsersPage` — requests the list with each changed control and returns to the first page | 2.5 | 2.8 |
| Icon-circle tests of the seven user dialogs and the one-time password dialog | 1.9–2.0 | 2.2–2.5 |

### Load observed

- The suite itself keeps the CPU at 85–90 % on average; `node` was among the five busiest processes in 888 of the samples.
- Windows Defender (`MsMpEng`) was among the five busiest processes in 154 samples, with a median of 180 % (about 1.8 logical processors) and a maximum of 468 %. No run with Defender activity failed.
- No other heavy process appeared.

### Race hypothesis

Not yet checked: no failure occurred to attribute to it. None of the eight race-shaped session tests failed in the baseline. The race probe and the timing-log batch were planned after the baseline, and the stop condition comes before them.

### Comparison with the recorded failing runs

The recorded runs with timeouts took 134–271 s. That is 2.3 to 5.5 times the slowest baseline run here. The baseline's slowest test needed 3.2 s of its 5 s limit. On this idle machine the suite has enough headroom, so the recorded failures needed considerably less CPU per test than was available here.

### Changed files

- `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md` — this record.

No code or test file was changed.

### Verification performed

- 10 baseline full runs plus 1 script check run: PASS (0 failures).
- `npm run lint`, `npm run build`: NOT RUN (no code changed).
- After-fix runs: NOT RUN (no fix).

### Acceptance criteria status

- Cause proven: NOT VERIFIED (no timeout in the baseline).
- Race hypothesis checked separately: NOT VERIFIED.
- Fixed where it originates: NOT VERIFIED.
- Limits unchanged: PASS (no change).
- What tests check is unchanged: PASS (no change).
- Pass criterion: NOT VERIFIED.

### Git state

- Branch `claude/infrastructure-fix-frontend-test-timeouts`, based on `master` at `6f2c3df`; HEAD `6f2c3df`.
- Working tree: only this record is new.
- No commit, push, or merge was done.

### Handoff

Not ready for review-slice. Blocker: the user has to decide whether to measure under a defined load and, if so, which one.

## Pass 2 - 2026-11-25 - initial, continued: measurement under load (stopped)

### Decision taken after Pass 1

- Question: the idle baseline showed no timeout; measure under a defined load, under another load, or close the slice?
- Options offered: A — the backend tests running at the same time; B — another load named by the user; C — close as not reproducible.
- Recommendation: A, the only situation in which a failure was recorded (infrastructure slice 04).
- User's choice: A. Condition: for each failing run, show whether all tests slowed down by a similar factor or only some, and list the tests that crossed the 5 s or 3 s limit with their idle-baseline durations.

### Load batch conditions

- The user confirmed the machine was idle apart from the load. Power plan Balanced, as before.
- The backend was built once (`dotnet build TransportManager.sln`, 0 errors). Before each frontend run, a background job started `dotnet test TransportManager.sln --no-build` and repeated it until the frontend run ended; the running backend test process tree was then stopped. One backend run was always still going when the frontend run ended (a backend run lasts longer than a loaded frontend run), so the load lasted the whole frontend run.
- The idle MSBuild server left by the build was shut down before the batch. The C# Dev Kit process of VS Code was left running, as in the idle baseline.
- Same capture as the idle baseline: JSON reporter per run, CPU sampler once per second.

### Results under load (unchanged code)

One trial run of the script (`smoke-load`) and then 10 batch runs.

| Run | Failed | Vitest duration (s) | Average CPU | Test slowdown vs idle median: p10 / median / p90 / max |
|---|---|---|---|---|
| trial | 1 | 114.8 | 97 % | ×1.14 / ×1.71 / ×2.28 / ×3.04 |
| 1 | 0 | 95.1 | 92 % | ×1.00 / ×1.44 / ×1.95 / ×2.55 |
| 2 | 0 | 97.8 | 94 % | ×1.07 / ×1.46 / ×1.95 / ×2.38 |
| 3 | 0 | 93.1 | 93 % | ×1.09 / ×1.43 / ×1.80 / ×2.25 |
| 4 | 0 | 96.0 | 94 % | ×1.02 / ×1.48 / ×1.91 / ×2.36 |
| 5 | 0 | 97.6 | 93 % | ×1.09 / ×1.47 / ×1.83 / ×2.53 |
| 6 | 0 | 95.9 | 95 % | ×1.08 / ×1.45 / ×1.87 / ×2.39 |
| 7 | 0 | 96.3 | 94 % | ×1.08 / ×1.48 / ×1.90 / ×2.35 |
| 8 | 0 | 96.1 | 93 % | ×1.11 / ×1.42 / ×1.79 / ×2.32 |
| 9 | 0 | 100.5 | 95 % | ×1.06 / ×1.44 / ×1.92 / ×2.69 |
| 10 | 0 | 92.9 | 95 % | ×1.04 / ×1.40 / ×1.89 / ×2.34 |

Slowdown is computed per test as duration under load divided by the test's median over the 10 idle runs, for tests with an idle median of at least 100 ms.

- Vitest duration under load: min 92.9 s, median 96.0 s, max 100.5 s (batch); idle: min 49.0 s, median 51.7 s, max 58.5 s.
- Timeout failures: 1 of 11 runs (the trial run); 0 of the 10 batch runs.

### The failing run

- All tests slowed down by a similar factor; there is no single outlier: median ×1.71, 80 % of the tests between ×1.14 and ×2.28; the failing test slowed by ×2.09, close to the median.
- Tests that crossed a limit:
  - 5 s test limit: `UsersPage.test.tsx` — "requests the list with each changed control and returns to the first page": 5.1 s (`Test timed out in 5000ms`); idle median 2.4 s, idle max 2.8 s.
  - 3 s wait limit (`findBy…`/`waitFor`): none.
- Nine further tests ran between 3.1 and 3.9 s without failing (the user-dialog icon-circle tests, "create dialog forgets the unknown outcome", "change role dialog reads the account again", and the create-dialog session test); idle medians 1.4–2.8 s.

### Closest to the limit under load

The same `UsersPage.test.tsx` test is the slowest in every loaded run: 3.7–4.9 s in the 10 batch runs (idle 2.4 s median). It is also the test that failed in UI-restyle slice 03a, Pass 5 (run of 133.8 s). The next-slowest is the `DialogSessionInteraction.test.tsx` create-dialog session test: 3.4–4.5 s under load, 2.8 s idle.

### Cause, as far as measured

- The suite alone keeps the CPU 85–90 % busy with 11 workers on 12 logical processors. Any additional CPU load slows every test by about the same factor.
- A slowdown of about ×2 is enough for the slowest test to cross 5 s; the backend tests running at the same time give ×1.4–×1.7.
- The recorded failing runs (134–271 s) were 2.6 to 5.2 times the idle median run. That is more load than the backend tests alone produced here (×1.9 at most), so another, unidentified source added to it in those runs.
- No test-specific defect was found: the failing test slowed down like all others.

### Race hypothesis

None of the eight race-shaped session tests failed under load or idle. The `DialogSessionInteraction` create-dialog test slowed down by ×1.20–×1.62, less than the median, and never failed. No evidence that the race contributes to the recorded timeouts. A deterministic probe was not run.

### Stop condition

**The cause is load outside the suite, including our own overlapping runs, on a suite that already fills the CPU.** Every fix trades something away or is a rule outside test code: fewer parallel workers, or a rule in `AGENTS.md`. The slice requires the user to decide.

### Changed files

- `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md` — this record. No code or test file changed.

### Git state

Branch `claude/infrastructure-fix-frontend-test-timeouts` at `6f2c3df` (base `master` `6f2c3df`); only this record is new; no commit, push, or merge.

### Handoff

Not ready for review-slice. Blocker: the user's decision on the fix.

## Pass 3 - 2026-11-25 - initial, continued: rule added, step breakdown (stopped)

### Decision taken after Pass 2

- Question: fix by a rule in `AGENTS.md` (A), by first measuring fewer workers (B), or both (C)?
- Recommendation: C.
- User's choice: C, with the user's own rule text, placed after approval of the location; and before the worker measurement, a step breakdown of the slowest test, a proposal if a change to that test or its helper gives headroom without changing what it checks, an explanation of the dialog session test, and a renewed judgement whether the worker measurement is needed.
- Recorded in `AGENTS.md` section 37 "Commands", new paragraph after the upper-case drive-letter paragraph (location approved by the user).

### Changed files

- `AGENTS.md` — section 37: the rule not to run the frontend tests together with other runs, and to rerun a failed run of more than about 2 minutes on an idle machine and report both durations. Text as given by the user.
- `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md` — this record.
- Temporarily: `TransportManager-fe/src/pages/UsersPage.test.tsx` and `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx` got timing marks (wall time and worker CPU time per step, written to a file outside the repository). No assertion or wait was changed. Both files were restored from a backup afterwards: SHA-256 matches the backup, and `git diff master` on both files is empty.

### Measuring batch

After the user confirmed the machine was idle: 3 full runs at idle, then 3 full runs with the backend tests running alongside (as in Pass 2), with the marks in place.

- Idle: 3 of 3 passed; Vitest duration 35.0, 50.0, 50.7 s.
- Backend load: 2 of 3 runs failed, each with one timeout, both in `UsersPage.test.tsx` "requests the list with each changed control and returns to the first page" (`Test timed out in 5000ms`); Vitest duration 102.8, 95.1, 104.6 s.

Worker CPU time comes from `process.cpuUsage()`; on Windows it moves in steps of about 16 ms, so single steps are approximate and the sums are reliable. "Wait" is wall time minus CPU time: time in which the worker did not compute, either waiting for a timer or a promise, or waiting for a free processor. Medians over 3 runs.

#### `UsersPage.test.tsx` — "requests the list with each changed control and returns to the first page"

| Step | Idle wall / CPU (ms) | Load wall / CPU (ms) |
|---|---|---|
| Render and first list row | 228 / 203 | 382 / 234 |
| Each of 11 control actions (click, select, clear, Enter) | 116–224 / 78–265 | 260–472 / 93–234 |
| Typing 7 search characters | 238 / 110 | 687 / 125 |
| Each of 11 waits for the next request (`waitFor`) | 4–28 / 0–31 | 20–70 / 0–31 |
| **Sum** | **2,319 / 2,046** | **5,146 / 1,998** |

- At idle, the test computes for almost all of its time (2.0 of 2.3 s). The time is spread evenly over the 11 actions; each one re-renders the user page. No debounce, no real timer delay, and no slow request: waiting for the requests takes 4–28 ms each.
- Under load, the CPU time is the same (2.0 s); the wait grows from 0.3 s to 3.1 s. The test does not do more work; it gets the processor less often.
- In the Pass 2 check run with only two files, the same test took about 1 s of wall time and 0.75 s of CPU time. In a full idle run its CPU time is about 2.7 times higher. With 11 workers on a CPU with 4 performance and 4 efficient cores, each worker computes more slowly (efficient cores, lower clock with all cores busy).

#### `DialogSessionInteraction.test.tsx` — create dialog, "keeps the idle warning visible and Nastavi sesiju operable"

| Step | Idle wall / CPU (ms) | Load wall / CPU (ms) |
|---|---|---|
| Render and list loaded | 684 / 703 | 1,105 / 609 |
| Open the create dialog and type 26 characters | 1,788 / 1,938 | 2,496 / 1,719 |
| Advance the fake clock 125 s | 119 / 141 | 272 / 110 |
| Warning, click, wait until it is gone | 200 / 172 | 249 / 124 |
| **Sum** | **2,799 / 2,969** | **4,129 / 2,562** |

- This test has its own 20 s limit (the `describe` of the file sets `timeout: 20_000`), so it was never near a limit.
- Its idle time is mostly typing 26 characters into the create form (1.8 s); the first render of the file adds 0.7 s.
- Under load it slowed down by ×1.2–×1.6 in Pass 2 (median ×1.35), within the range of the whole suite (p10 ×1.0 to p90 ×1.9, median ×1.45). It slowed down like most tests. The `UsersPage` test slowed down more than most (×1.5–×2.1).
- The difference in the wait is consistent with how the two tests give up the processor: `UsersPage` uses `userEvent.setup()`, which waits for a real timer (`setTimeout(0)`) between the parts of every action; under load, each such pause can cost a wait for a free processor (typing 7 characters: wait 128 ms idle, 562 ms under load, with the same CPU time). The dialog test runs user-event on fake timers (`advanceTimers: vi.advanceTimersByTime`), so its pauses do not wait for real time. This explanation fits the numbers but was not tested separately.

### Race hypothesis

No new evidence: none of the race-shaped session tests failed in this batch.

### State

- Both test files identical to `master` (see above). The timing logs are only in the session scratchpad.
- Branch `claude/infrastructure-fix-frontend-test-timeouts` at `6f2c3df`; changed: `AGENTS.md`, this record (new); no commit, push, or merge.

### Handoff

Not ready for review-slice. Open: the user's decision on the worker measurement and on the proposed `UsersPage` test change.

## Pass 4 - 2026-11-25 - initial, continued: worker counts and the `delay: null` variant (stopped)

### Decisions taken after Pass 3

- The user chose to run the worker measurement (8 and 6 workers, 5 runs idle and 5 under backend load each) and confirmed about 40 minutes of idle machine.
- The user also asked to measure `userEvent.setup({ delay: null })`, applied temporarily to the user-list test only, with 11 workers, 5 runs idle and 5 under backend load, and to restore and confirm by `git diff` afterwards.
- On the user's statement that the slice allows this change: the slice's acceptance criterion "What tests check is unchanged" contains "A test may change only to wait for a concrete observable condition, as in UI-restyle slice 01a." Whether the variant may stay is therefore a decision about the slice text, not settled by it. The measurement itself is a temporary probe.

### Method

- Worker count set only through the environment variable `VITEST_MAX_WORKERS`, which Vitest reads into `maxWorkers` (`node_modules/vitest/dist/chunks/index.DpLw24bj.js`, line 14592). No file changed for these batches.
- Variant: `TransportManager-fe/src/pages/UsersPage.test.tsx`, only the `userEvent.setup()` line of "requests the list with each changed control and returns to the first page" changed to `userEvent.setup({ delay: null })` by a script. Afterwards the file was restored from the backup: SHA-256 matches, and `git diff master` on `UsersPage.test.tsx` and `DialogSessionInteraction.test.tsx` is empty.
- Same capture, sampler, and backend load as in the earlier batches; Power plan Balanced.

### Results

Vitest duration (s) and the slowest test with the 5 s limit, "requests the list with each changed control and returns to the first page" (median / max s):

| Batch | Runs | Timeouts | Duration min / median / max | User-list test | Average CPU |
|---|---|---|---|---|---|
| 11 workers, idle (Pass 1) | 10 | 0 | 49.0 / 51.7 / 58.5 | 2.4 / 2.8 | 85–90 % |
| 11 workers, backend load (Pass 2; trial run and Pass 3 runs not included) | 10 | 0 | 92.9 / 96.0 / 100.5 | 4.5 / 4.9 | 92–95 % |
| 11 workers, backend load, all loaded runs (trial, Pass 2, Pass 3) | 14 | 3 | — | failed at 5.0 three times | — |
| 8 workers, idle | 5 | 0 | 41.8 / 55.0 / 63.6 | 1.9 / 2.1 | 71–79 % |
| 8 workers, backend load | 5 | 0 | 98.4 / 101.8 / 106.2 | 3.9 / 4.6 | 93–94 % |
| 6 workers, idle | 5 | 0 | 54.2 / 55.0 / 56.0 | 1.4 / 1.5 | 50–56 % |
| 6 workers, backend load | 5 | 0 | 108.5 / 109.3 / 110.4 | 3.3 / 3.5 | 89–92 % |
| 11 workers + `delay: null`, idle | 5 | 0 | 49.3 / 51.1 / 55.8 | 2.0 / 2.2 | 85–92 % |
| 11 workers + `delay: null`, backend load | 5 | 0 | 95.1 / 98.0 / 98.7 | 3.4 / 3.7 | 94–96 % |

- All 490 tests passed in every run of the variant batches (10 of 10 runs).
- Nine test files already set their own 20 s limit for all their tests (`describe(..., { timeout: 20_000 })`): the seven user-dialog files, `DialogSessionInteraction.test.tsx`, and `TemporaryPasswordContext.test.tsx`. Among tests with the 5 s limit, the user-list test is the only one above 2.5 s under backend load with 11 workers; the next ones are 2.0–2.5 s.
- With 6 workers, every test computes faster: at idle the slowest tests take 1.4 s instead of 2.4–2.9 s, and the run takes about as long as with 11 workers (median 55.0 s against 51.7 s). Under backend load the run takes 109 s instead of 96 s (+14 %).
- With `delay: null`, only the user-list test gains: 3.4–3.7 s under load instead of 3.7–5.1 s.

### Where `delay: null` would go at a shared source

There is none today. Seven test files call `userEvent.setup()` themselves; ten others use user-event's direct functions (`userEvent.click(...)`), which also pause between steps by default. A shared setting would need a new helper in `TransportManager-fe/src/test/` that all those files use.

### Handoff

Not ready for review-slice. Open: the user's choice of fix (worker count, `delay: null` on the user-list test, both, or neither).

## Pass 5 - 2026-11-25 - initial, continued: fix and after-fix runs (stopped)

### Decision taken after Pass 4

- Question: which fix: 6 workers (A), `delay: null` on the user-list test (B), or both (C)?
- Recommendation: A, because it acts on the shared cause (every test slows down when the suite alone fills the CPU), costs about 3 s on a normal run, and changes no test.
- User's choice: A. The user asked that the record document the basis for 50 %, including the 8-worker results and the measured effect of `delay: null`.

### Basis for `maxWorkers: "50%"`

From the measurements in Pass 1, 2 and 4 (table in Pass 4):

- **11 workers (default):** normal run median 51.7 s; under backend load the user-list test took 4.5 s median, 4.9 s max in the 10-run batch, and failed at 5 s in 3 of the 14 loaded runs.
- **8 workers:** normal run median 55.0 s, but spread 41.8–63.6 s; under load the user-list test 3.9 / 4.6 s, 0 timeouts in 5 runs. Less headroom than 6 workers for a similar normal run time.
- **6 workers:** normal run median 55.0 s (54.2–56.0 s, the steadiest of all); under load 109 s instead of 96 s (+14 %); the user-list test 3.3 / 3.5 s under load, 1.4 s at idle instead of 2.4 s; every other test with the 5 s limit at most 1.7 s under load; 0 timeouts in 10 runs.
- **`delay: null` on the user-list test, 11 workers:** all 490 tests passed in 10 of 10 runs; the user-list test 2.0 s idle and 3.4 / 3.7 s under load; run times unchanged (51.1 s idle, 98.0 s under load); no effect on any other test, so no headroom for the other tests that failed in the recorded heavier-load runs (for example `PasswordChangePage.test.tsx`, `SessionLoss.test.tsx`).
- `"50%"` is half of the logical processors, which is 6 on this machine (12 logical processors). Vitest resolved it to 6 (`createVitest` probe: `resolved maxWorkers: 6`).

### Changed files

- `TransportManager-fe/vite.config.ts` — `test.maxWorkers: "50%"`, with a comment giving the reason.
- `AGENTS.md` — section 37, the rule from Pass 3.
- `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md` — this record.

### After-fix runs (20, one build, backend load as in the before runs)

The user confirmed about 40 minutes of idle machine. Same capture, sampler, and backend load as in Pass 2.

- **18 of 20 runs: 0 failures.** Vitest duration 105.9–131.9 s, median about 110 s; the user-list test 3.1 s median, 3.5 s max; the next tests with the 5 s limit at most 1.8–1.9 s.
- **Run 2: 4 failures** (309.3 s, average CPU 53 %):
  - `SessionLifetimeMonitor.test.tsx` "shows the idle warning with a countdown five minutes before idle expiry" — `Test timed out in 5000ms`;
  - `SessionLifetimeMonitor.test.tsx` "stops after four automatic checks that all answer zero seconds and then checks only on request" — `Test timed out in 5000ms`;
  - `UsersPage.test.tsx` "sends a normal Operator session to the home page without a message" — `Unable to find an element with the text: Dobro došli, Petar.`;
  - `UsersPage.test.tsx` "requests the list with each changed control and returns to the first page" — `Test timed out in 5000ms`.
- **Run 3: 8 failures** (264.3 s, average CPU 66 %), all in `UsersPage.test.tsx` except the first:
  - `SessionLifetimeMonitor.test.tsx` "shows the idle warning with a countdown five minutes before idle expiry" — `Test timed out in 5000ms`;
  - "sends a normal Operator session to the home page without a message" — `Unable to find an element with the text: Dobro došli, Petar.`;
  - "shows every column, the role and status labels, the flags and the invalid-role marker", "requests the next page and hides the controls on a single page", "requests the list with each changed control and returns to the first page", "sends no request when the already selected status button is clicked" — `Test timed out in 5000ms`;
  - "applies typed but unsubmitted search text, trimmed, when a select changes" — `AssertionError: expected [ Array(2) ] to have a length of 1 but got 2`;
  - "never shows the previous list under a newly selected status whose read fails with 500" — `expect(element).toHaveAttribute("aria-pressed", "true")` failed.

### Runs 2 and 3 compared with the normal loaded runs

- Duration: 309 s and 264 s against 106–132 s for the other 18 runs under the same load, so 2.4–2.9 times longer.
- Slowdown per test against the 6-worker idle medians: run 2 median ×5.4, p90 ×10.4, max ×28.1; run 3 median ×2.9, p90 ×12.8, max ×28.4. A normal loaded run with 6 workers: median ×1.95, max ×3.3 (run 1). In run 3 the slowdown was concentrated: file median ×1.56 but p90 ×8.2, so a limited period slowed the files that ran in it.
- Average CPU was lower than in normal loaded runs (53 % and 66 % against 89–96 %), so the slowdown was not a CPU shortage.
- The once-per-second CPU sampler itself missed 4–6 s many times in both runs (22 gaps in run 2, 28 in run 3; one gap in run 1, none in run 4). The whole machine was slow, not only the suite.
- Processes in the top five during runs 2 and 3 that were rare in the other runs: the two SQL Server Express instances (`sqlservr`, Windows services `MSSQL$SQLEXPRESS` and `MSSQL$SQLEXPRESS01`, start mode Auto; not used by this repository), the WMI provider host (`WmiPrvSE`), and Chrome (32 processes, about 3 GB, open during all batches).
- The System, Application, Windows Defender, Task Scheduler, and thermal event logs show nothing that explains the period (two Software Protection service entries in Application only).
- Power: plugged in, not discharging, Balanced plan, as in every batch.
- The cause of the slow period is not identified. Following the `AGENTS.md` rule added in Pass 3, the two runs are reported with their durations and failing tests; they are not explained.
- The two assertion failures in run 3 came right after timeouts in the same file. A test that ran out of time can still be running while the next test starts; that would explain them, but it was not proven.

### Race hypothesis

None of the eight race-shaped session tests failed in the 18 normal runs. In runs 2 and 3, the two failing `SessionLifetimeMonitor.test.tsx` tests are not among the race-shaped tests listed in the slice. There is still no evidence that the race contributes.

### Verification performed

- 20 after-fix runs: FAIL — 2 of 20 runs had failures (10 timeout failures and 2 assertion failures), during an unexplained slow period of the whole machine; 18 of 20 passed with 490 of 490.
- `npm run lint`: PASS.
- `npm run build` (including `check:api` and `tsc -b`): PASS. It rewrote `TransportManager-be/TransportManager.Api/wwwroot/` (build output, as always).
- All checks ran on the final code in the working tree.

### Acceptance criteria status

- Cause proven: PASS — Pass 1–4: the suite fills the CPU on its own with 11 workers; any other load slows every test by about the same factor, and the slowest test with the 5 s limit crosses it at about ×2.
- Race hypothesis checked separately: PASS — separate sections in Pass 2–5; no evidence that it contributes. No deterministic probe was run.
- Fixed where it originates: PASS — `vite.config.ts`, the shared Vitest configuration.
- Limits unchanged: PASS — no limit changed.
- What tests check is unchanged: PASS — no test file changed (both temporarily changed files were confirmed identical to `master`).
- Pass criterion (0 timeouts in 20 after-fix runs): FAIL — 2 runs with timeouts, during a slow period of the machine that also slowed the sampler.

### Git state

Branch `claude/infrastructure-fix-frontend-test-timeouts`, base `master` at `6f2c3df`, HEAD `6f2c3df`. Changed: `AGENTS.md`, `TransportManager-fe/vite.config.ts`, this record (new). No commit, push, or merge.

### Handoff

Not ready for review-slice. Blocker: the pass criterion is not met; the user decides how to proceed.

## Pass 6 - 2026-11-25 - initial, continued: repeated after-fix runs (complete)

### Decision taken after Pass 5

- Question: the after-fix batch had 2 failing runs during an unexplained slow period; repeat the 20 runs (A), accept 18 of 20 (B), or first look for what stalls the machine (C)?
- Recommendation: A.
- User's choice: A. Conditions: machine idle apart from Chrome with 18 tabs (open during all earlier batches as well); the user did not use the computer between 19:13 and 19:23 (the slow period of Pass 5). For this batch, also sample available memory, hard page faults, disk activity, and the memory of the largest processes (Chrome as a total) once per second; report total RAM; confirm that the SQL Server Express instances are not used by the backend tests.

### Machine and SQL Server

- RAM: 15.7 GB installed and visible to Windows; page file `C:\pagefile.sys` 19,456 MB allocated, 671 MB in use, peak 1,865 MB.
- SQL Server Express is not used by this repository: the only Entity Framework provider referenced by any project is `Microsoft.EntityFrameworkCore.Sqlite` (plus `Microsoft.EntityFrameworkCore.Design`); no source, configuration, or project file in `TransportManager-be/` or `Tests/` mentions SQL Server, `SQLEXPRESS`, or `mssql`; every connection string in the tests is a SQLite `Data Source`.

### Method

- Same build as Pass 5 (no code change since), same capture, the same CPU sampler, and the same backend load.
- Added for this batch only: a second, separate sampler (so the CPU sampler stays as in all earlier batches) that recorded, about every 1.5 s, available memory (MB), memory page reads per second (hard page faults) and pages input per second, disk busy percentage, bytes per second and queue length (all disks), Chrome's and SQL Server's total working set, and the six largest processes by working set. It adds a small load of its own that the earlier batches did not have.
- A first start of this batch stopped before any run because of an error in the batch script (a variable name that PowerShell treats as the same as a switch name). No test ran; the script was fixed and checked with zero runs, then the batch was started again.

### Results (20 runs, 6 workers, backend load)

- **20 of 20 runs passed, 490 of 490 tests each. 0 timeout failures.**
- Vitest duration: min 107.6 s, median 109.5 s, max 116.6 s.
- Slowest test with the 5 s limit, "requests the list with each changed control and returns to the first page": median 3.1 s, max 3.7 s. Next: 1.4 / 1.5 s and 1.3 / 1.7 s.
- No slow period occurred: the CPU sampler missed more than 3 s only once each in 2 of the 20 runs (22 and 28 times in the failing runs of Pass 5).
- Memory and disk over 1,354 samples: available memory 2,511–6,139 MB; hard page reads on average 14 per second, at most 476; disk queue at most 6; Chrome 2,143–3,272 MB. No sign of memory shortage. Because no slow period occurred, these samples do not explain the Pass 5 stall; they show the normal state for comparison if one happens again.

### Before / after comparison

| | Before: 11 workers | After: 6 workers (`maxWorkers: "50%"`) |
|---|---|---|
| Idle run, Vitest duration min / median / max | 49.0 / 51.7 / 58.5 s (10 runs) | 54.2 / 55.0 / 56.0 s (5 runs, Pass 4) |
| Backend-load run, min / median / max | 92.9 / 96.0 / 100.5 s (10-run batch) | 107.6 / 109.5 / 116.6 s (20 runs, this pass) |
| User-list test, idle (median / max) | 2.4 / 2.8 s | 1.4 / 1.5 s |
| User-list test, backend load (median / max) | 4.5 / 4.9 s; failed at 5 s in 3 of 14 loaded runs | 3.1 / 3.7 s |
| Slowest file, backend load (median) | `UsersPage.test.tsx` 43.4 s | `UsersPage.test.tsx` 33.3 s (Pass 5, normal runs) |
| Timeout failures, backend load | 3 in 14 runs | 0 in 20 runs (this pass); 10 in 2 of 20 runs during the unexplained slow period of Pass 5 |

### Race hypothesis

None of the eight race-shaped session tests failed in this batch. Over all batches there is no evidence that the race contributes to the timeouts.

### Verification performed

- 20 after-fix runs under backend load: PASS (20 of 20, 0 failures).
- `npm run lint`: PASS; `npm run build`: PASS (Pass 5, after the last code change; no code changed since).
- Earlier after-fix batch (Pass 5): 2 of 20 runs failed during an unexplained slow period of the whole machine; reported there, not explained.
- All checks ran on the final code in the working tree. Artifacts outside the repository: scripts, result files, and logs in the session scratchpad. Inside the repository: `TransportManager-be/TransportManager.Api/wwwroot/` rebuilt by `npm run build`; `TransportManager-be/TransportManager.Api/openapi/` rewritten by `dotnet build` (both ignored by Git).

### Acceptance criteria status

- Cause proven: PASS — Pass 1–4 (per-test and per-file durations idle and under load, 11 workers on 12 logical processors, step breakdown of the slowest tests, CPU sampling).
- Race hypothesis checked separately: PASS — separate sections in every pass; no evidence that it contributes; no deterministic probe run.
- Fixed where it originates: PASS — `TransportManager-fe/vite.config.ts`, `test.maxWorkers: "50%"`.
- Limits unchanged: PASS — no test limit, global timeout, or the 3 s wait limit changed.
- What tests check is unchanged: PASS — no test file changed; the two temporarily instrumented files were confirmed identical to `master`.
- Pass criterion: PASS — 0 timeout failures in 20 after-fix runs under the same load as the before runs (this pass). The earlier after-fix batch with 2 failing runs is reported in Pass 5.

### Scope check

- Inside the slice: the shared Vitest configuration and the `AGENTS.md` rule that the slice names as the fix for overlapping runs.
- Left out: test changes (`delay: null` was measured but not applied, by the user's choice), app code, backend tests.

### Remaining issues

- The slow period of Pass 5 (19:13–19:23, runs 2 and 3) is not explained. The whole machine slowed down at low CPU use; the event logs show nothing. Under the new `AGENTS.md` rule, such a run is reported with its duration and failing tests and rerun on an idle machine.
- With the backend tests running at the same time, a full frontend run takes about 110 s instead of about 96 s before the fix. The new rule says not to run them together.

### Changed files

- `TransportManager-fe/vite.config.ts` — `test.maxWorkers: "50%"` with the reason as a comment.
- `AGENTS.md` — section 37: the rule about overlapping test runs and reruns (user's text).
- `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md` — this record.

### Git state

Branch `claude/infrastructure-fix-frontend-test-timeouts`, base `master` at `6f2c3df`, HEAD `6f2c3df`. The working tree contains only the three files above. No commit, push, or merge.

### Handoff

Ready for review-slice.

## Pass 7 - 2026-11-26 - correction (Review 1)

### Implemented

Correction pass for Review 1 (`CHANGES REQUIRED`) of infrastructure slice 05, "Find and fix the cause of the frontend test timeouts". The race that the slice names (a test clicks or types, which renews the idle period, and then moves the fake clock at once) was reproduced on demand and fixed once in a shared test helper. The `maxWorkers: "50%"` fix and the `AGENTS.md` rule from earlier passes are unchanged.

### Decisions

- **Pass criterion.** Question (Review 1, open decision): does the criterion mean one clean batch of 20, or no timeout in any after-fix run? User's decision (2026-11-26): the slice closes when the final batch of 20 after-fix runs is clean **and** every after-fix failure has either a proven cause or recorded evidence of a machine-wide stall. A repeated batch does not cancel a failed one. Failures before the fix do not count toward this criterion.
- **Classification of earlier failures** (user's decision, same date):
  - Pass 5, runs 2 and 3 (first after-fix batch): recorded as a machine-wide stall with an unknown source.
  - UI-restyle 03a, Pass 2, run 1 (before the fix): recorded as unexplained and as a candidate for later investigation.
- **Probe before the fix** (user's requirement): reproduce the race deterministically, show the proposed test change before applying it, and show that the same probe passes after the fix. The proposed change was shown and approved before any repository file changed.

### Confirmed cause of the review's failure (finding 1)

**Mechanism.** A click or key press makes the session monitor send a renewal (`GET /auth/antiforgery`, then `POST /auth/session/activity`). If its answer is applied while `clock.advance(…)` runs, React holds the update until the advance's `act` scope ends. The monitor then evaluates the phase with its stored time, finds "active", and schedules its next evaluation for the expiry instead of the warning. This is the mechanism recorded in UI-restyle slice 01a; there it affected only the local-zero tests.

**Forcing (on-demand reproduction).** It ran in a copy of `TransportManager-fe` in the session scratchpad, with a directory junction to the real `node_modules`, from an upper-case drive letter. The repository was not changed. Two probe-only forcings were added to the copy's `src/test/sessionTestServer.ts`, each switched on by an environment variable and active only while the fake clock is installed:

- **Token forcing:** the answer to `GET /auth/antiforgery` is delayed by D ms of fake time, so the renewal request is sent and answered during the clock step.
- **Answer forcing:** the answer to `POST /auth/session/activity` is delayed by D ms of fake time after the request arrived.

A first version also delayed answers in tests without the fake clock. Its real-time delays outlived those tests and disturbed later tests in the same file, so it was limited to fake-clock tests; the results below come from the limited version.

**Unchanged code under forcing.**

- The reviewer's test, AppLayout "stays open, with the warning, when Escape is pressed in the session warning", failed in every forced run (answer forcing at 100 ms, 1 s and 30 s; token forcing at 100 ms and 1 s) with `Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"` after 4.7 s. Without forcing it passed.
- That matches the review's natural failure (`Test timed out in 5000ms` at 5,036 ms, stack trace naming only the `it` line). A failing run reaches the end of the 3 s wait only about 0.3 s before the 5 s test limit. A slightly slower run hits the test limit first, which reports a timeout instead of the lookup failure.
- Three files run with forcing (130 tests):

| Forcing | Unchanged code | Fixed code |
|---|---|---|
| none | 130 passed | 130 passed |
| token, 100 ms | 20 failed | 1 failed (see below) |
| token, 1000 ms | 21 failed | 1 failed (see below) |
| answer, 100 ms | 35 failed | 0 failed |
| answer, 1000 ms | 44 failed | 0 failed |

- **Tests that fail under forcing on the unchanged code** (all with "Unable to find" the idle warning, the absolute warning, or the `Provera sesije` check screen, after 4.7–5.1 s). These are more than the eight tests listed in the slice:
  - `TransportManager-fe/src/layouts/AppLayout.test.tsx`: the two tests that use `openMenuWithIdleWarning`, and "leaves Tab and Escape to the session check screen while the layout is inert" (answer forcing only).
  - `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx`: the eight tests that use `openDialog`, for the create, edit, and role dialogs. The temporary-password dialog fails only at 1000 ms, because its steps after the first click take longer than 100 ms. The two tests that go offline before the clock step fail only under answer forcing.
  - `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`: "hides but keeps private content and unsaved input until the server answers" (answer forcing). Under answer forcing, the eight local-zero tests fixed in 01a also fail: 01a's helper released the held answer without waiting for its delivery.
- **One failure that the forcing causes in both versions:** `SessionLifetimeMonitor.test.tsx` "renews on the first interaction after each throttle window and not otherwise" fails under token forcing only (`expected +0 to be 1`, at about 90 ms). It counts the renewal requests right after the interaction, and the forcing delays the request itself. It does not move the clock after the interaction and is not a timeout risk; it is unchanged.
- **Whole suite with forcing at 100 ms** (unchanged code): no test outside these three files failed, apart from the probe's own file. No other test in the suite has the race shape.

**Not reproduced naturally.** Without forcing, the race occurred once in the review (1 of 10 loaded runs) and never in the implementer's 116 earlier runs of that test. The forced runs are the evidence for the cause; the review's failure has the same message timing and the same test.

### Fix

New shared helper `trackActivityRenewal()` in `TransportManager-fe/src/test/sessionTestServer.ts`, created before the app renders. It returns `renewedBy(server, activity)`, which:

1. waits until the session monitor listens for activity: a spy on `document.addEventListener`, installed before rendering, has recorded the monitor's capture-phase `pointerdown` listener;
2. holds the answer to the next renewal (`server.holdNextRenewal()`, the 01a helper moved to the shared fake server);
3. runs the click or typing;
4. waits until exactly one renewal request has been sent;
5. releases the held answer inside `act` and waits for its delivery, so React has applied the renewed deadlines, and the monitor has replaced its timer, before the test moves the clock.

The steps add no fixed delay and no extra clock advance. If an activity sends no renewal, the step fails at the wait in step 4 instead of racing.

### Changed files

- `TransportManager-fe/src/test/sessionTestServer.ts`: `holdNextRenewal()` on the fake server (moved from `SessionLifetimeMonitor.test.tsx`; `release()` now resolves once the held answer is delivered); new `trackActivityRenewal()`.
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`: the click in `openMenuWithIdleWarning` and in "leaves Tab and Escape to the session check screen while the layout is inert" runs through `renewedBy`.
- `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx`: `openDialog` runs its unchanged steps (now `openDialogSteps`) through `renewedBy`; the tracker is created in `start()` before rendering.
- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`: "hides but keeps private content and unsaved input until the server answers" types through `renewedBy`. `failAtZero` uses `renewedBy` instead of its own listener spy, `holdFirstRenewal`, request wait, and `act` release; its steps and clock advances are unchanged. The local `holdFirstRenewal` is removed.
- Unchanged from earlier passes: `TransportManager-fe/vite.config.ts` (`maxWorkers: "50%"`), `AGENTS.md` (section 37 rule).
- Implementation record: `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.implementation.md` (this entry).

### Tests added or changed

No test was added, removed, or skipped, and no assertion or limit changed. Only steps before a clock advance changed, to wait for concrete observable conditions (the monitor listens; the renewal was sent; its answer was delivered and applied inside `act`), as in UI-restyle slice 01a.

### After-fix runs (20, final code, backend load as in the earlier batches)

**Conditions.**

- The user confirmed the machine was idle and that nothing else would run.
- **Chrome was closed for this batch, unlike all earlier batches** (18 tabs then). No Chrome window was open; 10 Chrome background processes remained (744 MB at the start, 663–744 MB during the batch).
- The C# Dev Kit build host (`dotnet`, VS Code extension) was running, as in earlier batches.
- Power: plugged in, battery 100 %, Balanced plan (`381b4222-f694-41f0-9685-ff5bb260df2e`).
- Time: 2026-11-25 23:50 to 2026-11-26 00:30.

**Method.** The batch script from Pass 6, unchanged: `dotnet test TransportManager.sln --no-build` looping alongside each run, a once-per-second CPU sampler, and the memory and disk sampler. Each run used `npx vitest run` with the JSON reporter from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter), 6 workers.

**Results.**

- **20 of 20 runs passed, 490 of 490 tests each. 0 timeout failures, 0 other failures.**
- Vitest duration: min 76.6 s, median 103.7 s, max 113.2 s.
  - Runs 1–9 median 92.0 s; runs 10–20 median 108.9 s.
  - In the later runs, the tests themselves were not slower (per-test median ratio, later to earlier, ×0.85; p90 ×1.03). The added time was in environment setup (Vitest's "environment" share rose from about 24 % to about 38 %).
  - Average CPU was about the same (90–92 % against 92–96 %). The cause of this shift is not identified; it brought no test closer to its limit.
- Slowest tests:
  - `UsersPage.test.tsx` "requests the list with each changed control and returns to the first page": median 3.02 s, max 3.43 s (5 s limit).
  - `DialogSessionInteraction.test.tsx` create dialog "keeps the idle warning visible…": median 2.97 s, max 3.42 s. It is the first test of its file and pays for the first render; the file's limit is 20 s.
  - Every other test: at most 2.7 s.
- The race-shaped tests with the fix:
  - AppLayout "stays open, with the warning, when Escape…": median 0.32 s, max 0.38 s.
  - AppLayout "adds the warning's controls to the Tab cycle…": 0.51 / 0.63 s.
  - AppLayout "leaves Tab and Escape…": 0.36 / 0.46 s.
  - `SessionLifetimeMonitor.test.tsx` "hides but keeps…": 0.84 / 1.02 s.
- No machine-wide stall: the CPU sampler missed more than 3 s once each in runs 1, 10, and 18 (longest gap 7 s, in run 10), against 22 and 28 gaps in the failing runs of Pass 5.
- Memory and disk over 1,234 samples: available memory 3,675–6,685 MB; hard page reads 19 per second on average, at most 2,012; disk queue at most 5.

### Earlier failures and the race

| Failure | Fits the race? | Recorded as |
|---|---|---|
| Review 1, loaded run 7: AppLayout "stays open, with the warning, when Escape…" (after the `maxWorkers` fix) | Yes: the same test fails on demand under forcing, with the same timing | Proven cause; fixed in this pass |
| Pass 5, runs 2 and 3 (after the `maxWorkers` fix): `SessionLifetimeMonitor.test.tsx` "shows the idle warning with a countdown five minutes before idle expiry" and "stops after four automatic checks…"; the `UsersPage.test.tsx` failures | No. The two session tests have no click or typing before their clock step, and `UsersPage.test.tsx` uses no fake clock. None of them failed under either forcing. | Machine-wide stall with an unknown source (user's decision). Evidence in Pass 5: 22 and 28 sampler gaps of 4–6 s, average CPU 53 % and 66 % against 89–96 % in normal loaded runs, and all failures inside the same period. |
| UI-restyle 03a, Pass 2, run 1 (before the fix): 6 `PasswordChangePage.test.tsx` tests, 1 `DriversPage.test.tsx` test, 2 `UsersPage.test.tsx` tests, all `Test timed out in 5000ms` at 5.0–6.0 s, run 141.9 s | No. None of these files uses the fake clock; the password-change tests use `userEvent.setup()` with real timers. None failed under either forcing. | Unexplained; a candidate for later investigation. It happened before the fix, so it does not count toward the pass criterion (user's decision). The failing tests were read from the preserved log of that run. |

### Verification performed

- Forced reproduction and the fixed code under the same forcing (copy in the scratchpad): see the table above. PASS for the fix; the remaining failure under token forcing is caused by the forcing itself and is the same in both versions.
- The approved change was copied into the repository from the version that was tested; a byte comparison confirmed that the four files are identical to the tested ones.
- `npm run lint`: PASS.
- `npm run build` (including `check:api` and `tsc -b`): PASS. It rewrote `TransportManager-be/TransportManager.Api/wwwroot/` (ignored build output).
- Focused: `npx vitest run` on the three changed test files: PASS, 130 of 130.
- 20 full after-fix runs under backend load: PASS, 20 of 20, 0 failures.
- All checks ran on the final code in the working tree; no code changed after them.
- Artifacts:
  - Outside the repository: the probe copies (`fe-probe`, `fe-unfixed`, each with a junction to the real `node_modules`), the batch script, result files, and logs, all in the session scratchpad.
  - Stopping the backend runs at the end of each frontend run left 147 temporary test database files (`transport-manager-auth-tests-*.db`, `-wal`, `-shm`) in `%TEMP%`. Exactly the files created during this batch were deleted. 408 older files of the same name pattern, from earlier sessions, were left alone.
  - Vitest's result cache in `TransportManager-fe/node_modules/.vite/` was rewritten (ignored by Git).

### Acceptance criteria status

- **Cause proven:** PASS.
  - Two causes are proven.
    - With 11 workers, the suite fills the CPU on its own, so any other load slows every test evenly; Passes 1–4.
    - Clicking or typing and then moving the clock at once races the renewal; this pass, by forcing.
  - Not covered by these causes:
    - the Pass 5 stall, recorded as a machine-wide stall with an unknown source;
    - the UI-restyle 03a run before the fix, recorded as unexplained.
  - By the user's decision, the stall meets the criterion, and failures before the fix do not count toward it. Review finding 2 asked that the record state this split; it is stated here.
- **Race hypothesis checked separately:** PASS. The race was reproduced on demand, separately from the load evidence, and it contributes: it caused the review's run-7 failure. The statement "no evidence that the race contributes" in Passes 5 and 6 was wrong.
- **Fixed where it originates:** PASS.
  - Load: `TransportManager-fe/vite.config.ts`, shared Vitest configuration.
  - Race: the shared helper in `TransportManager-fe/src/test/sessionTestServer.ts`, used by the shared steps `openMenuWithIdleWarning` and `openDialog`, by `failAtZero`, and by the two tests that have their own steps.
- **Limits unchanged:** PASS. No test limit, global timeout, or the 3 s wait limit changed.
- **What tests check is unchanged:** PASS. No assertion changed or was removed, and no test was removed or skipped. Only waits for observable conditions were added before clock advances.
- **Pass criterion** (user's definition of 2026-11-26): PASS.
  - The final batch of 20: 0 failures.
  - Every after-fix failure is accounted for:
    - the review's run 7 has a proven cause, fixed;
    - Pass 5 runs 2 and 3 have recorded evidence of a machine-wide stall.
  - Limitation: this batch ran with Chrome closed, unlike the earlier batches.

### Scope check

- Inside the slice: the shared test helper and the steps before clock advances in three test files.
- The fix covers more tests than the eight that the slice listed, because forcing showed more tests with the same shape. All of them are in the three files named above.
- `failAtZero` now uses the shared helper instead of its own copy; shown in the preview and approved.
- Left out:
  - the optional comment wording in `vite.config.ts` ("6 of 12 here");
  - app code;
  - backend tests.

### Remaining issues

- The source of the machine-wide stall in Pass 5 (2026-11-25, 19:13–19:23) is unknown.
- The UI-restyle 03a failures before the fix (6 `PasswordChangePage.test.tsx` timeouts in a run only ×1.56 slower than normal) are unexplained; a candidate for later investigation.
- In this batch, runs 10–20 took about 17 s longer than runs 1–9, all in environment setup; the cause is not identified. No test was slower.
- The race was not seen naturally after the fix, but it was rare before it (1 failure in more than 100 runs of the test). The evidence for the fix is the forced runs, not the clean batch.

### Git state

Branch `claude/infrastructure-fix-frontend-test-timeouts`, base `master` at `6f2c3df`, HEAD `6f2c3df`. The working tree contains:

- `AGENTS.md`;
- `TransportManager-fe/vite.config.ts`;
- the four test files listed above;
- this record;
- `docs/features/infrastructure/slices/05-fix-frontend-test-timeouts.review.md` (Review 1, untracked).

No commit, push, or merge.

### Handoff

Ready for review-slice.
