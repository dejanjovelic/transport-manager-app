# Slice 05 — Find and fix the cause of the frontend test timeouts

## Goal

A full frontend test run (`npm test`) under normal conditions no longer fails with timeouts. The cause is proven with measurements, and the test limits are unchanged.

**Normal conditions** means: no other test run, build, or development server of this repository is running at the same time (in particular not the backend tests); no other heavy process is started on purpose; the machine is plugged in, does not go to sleep, and uses its usual power plan. The user leaves the machine idle during each batch of runs (see Verification).

This is a corrective infrastructure slice. It changes only the frontend test setup, unless the evidence leads to one of the stop conditions below.

## What to build

Measure the frontend suite, find what makes tests run out of time in full runs, and fix that cause in the place where it originates. If several tests share the cause, fix it once in the shared place (for example the Vitest configuration, `src/test/setup.ts`, `src/test/renderApp.tsx`, or `src/test/sessionTestServer.ts`), not test by test.

### Known facts

From the implementation records of UI-restyle slices 01a, 03 and 03a and infrastructure slice 04:

- Timeouts happen only in full runs. The same files pass when run alone.
- A normal full run takes 46–95 s. Runs with timeouts took 134–271 s, about 1.5 to 4 times longer.
- It is getting worse: 2 of 5 full runs failed in UI-restyle slice 03, 5 of 9 in 03a, and one run had 9 timeouts. It also happens on `master` (03a ran `master` and the branch alternately).
- Two kinds of limits run out:
  - the 5-second limit for each test (`Test timed out in 5000ms`);
  - the shared 3-second wait limit for `findBy…` and `waitFor` (set in `src/test/setup.ts`), for example when the welcome text `Dobro došli, Petar.`, the sign-in heading `Prijava`, or a list row never appears.
- Failures were seen in these test files:
  - `DriversPage.test.tsx`, `UsersPage.test.tsx`, `PasswordChangePage.test.tsx`;
  - `SessionLifetimeMonitor.test.tsx`, `SessionLoss.test.tsx`, `App.test.tsx`.
- Infrastructure slice 04 recorded one failed frontend run that happened while the backend tests ran at the same time. Some of the "load" may therefore come from our own runs overlapping.
- The setup has these traits:
  - 26 test files;
  - Vitest 5 with its default number of parallel workers;
  - `css: true`, so every test file compiles the real SCSS;
  - jsdom;
  - every app-page test renders the whole application through `renderApp`.
- **Session-test race hypothesis.** The UI-restyle 01a implementation record lists session tests that type or click, which counts as activity, and then advance the fake clock immediately. These are the same shape as the race that 01a fixed for the local-zero tests:
  - one test in `SessionLifetimeMonitor.test.tsx`;
  - six tests in `DialogSessionInteraction.test.tsx`, through the shared `openDialog` step;
  - one test in `AppLayout.test.tsx` ("stays open, with the warning, when Escape is pressed in the session warning").

  `installTestClock` in `src/test/sessionTestServer.ts` uses `shouldAdvanceTime: true`, so the fake clock also advances with real time. On a slow machine this can change the order of events and the outcome of these tests.

## Acceptance criteria

- **Cause proven.** The implementation record names the cause and shows the evidence:
  - per-test and per-file durations in normal runs and in slow runs;
  - the number of parallel workers used and the machine's CPU core count;
  - for the slowest tests, which steps take the time (for example render, CSS compilation, waiting for a request, fake-clock advances);
  - whether the slowness comes from the suite itself or from other processes on the machine.
- **Race hypothesis checked separately.** The record states whether the session-test race contributes to the failures, with its own evidence. That evidence is kept apart from the general-load evidence, so one is not mistaken for the other.
- **Fixed where it originates.** The cause is fixed in the shared place when several tests share it.
- **Limits unchanged.** The 5-second test limit, any global test timeout, and the shared 3-second wait limit stay as they are. One exception is allowed: a single test whose normal duration, measured on an idle machine, shows it is legitimately slow may get its own limit. Its measured durations go in the record.
- **What tests check is unchanged.** No assertion is changed or removed, and no test is removed or skipped. A test may change only to wait for a concrete observable condition, as in UI-restyle slice 01a.
- **Pass criterion.** 0 timeout failures in the 20 after-fix runs, under the same conditions as the baseline.

## Stop conditions

Implementation stops, reports, and waits for the user's decision when:

- **The baseline shows no timeout.** The 10 baseline runs under normal conditions show no timeout. The user then decides whether to measure under a defined load, for example the backend tests running at the same time. Whatever load is chosen is used for both the before and the after runs.
- **The cause is our own overlapping runs.** For example, the frontend and backend tests run at the same time. The fix is then a rule in `AGENTS.md`, not test code. Implementation proposes the rule text, and the user decides.
- **The cause is in app code.** Then app code would have to change.
- **The fix trades something away.** Examples:
  - fewer parallel workers, which makes a normal run slower;
  - turning off `css: true`, which would stop the style tests from checking the real compiled CSS;
  - running some files one after another instead of in parallel.

## Affected boundaries

- Frontend test setup (Vitest configuration, shared test helpers and setup)
- Possibly individual frontend tests, only to add a wait for an observable condition

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- The backend tests.
- Any change to what a test checks.
- Making the application itself render faster.
- New tests, beyond what is needed as evidence for the cause.
- Any app code change (see Stop conditions).

## Verification

Follow `.agents/skills/implement-slice/references/testing-rigor.md`, "Repeated runs".

- **Announce each batch.** Before each batch of runs, tell the user and wait for confirmation that the machine is idle. This covers the baseline, the after-fix batch, and any extra measuring batch.
- **Baseline before the fix.**
  - 10 full runs on unchanged `master`, under normal conditions.
  - Each run writes its own result file with per-test durations (for example Vitest's JSON reporter).
  - A small script loops the runs and prints one summary line per run, plus the message and stack trace of each failure.
- **After the fix.** 20 full runs on one build, with the same capture and the same conditions as the baseline. Every failure is reported with its captured message.
- **Comparison.** A before/after table with:
  - total run time (min, median, max);
  - the slowest tests and files;
  - the number of timeout failures.
- **Conditions.** Each batch records what else was running and the power plan. A slow run is not attributed to load without comparing its durations to normal runs.
- **Frontend checks.** Run `npm run lint` and `npm run build`.
- **Drive letter.** Run the tests from a path with an upper-case drive letter (`C:\...`), as `AGENTS.md` section 37 requires.

## Source decisions

- The user's decision for this slice (2026-11-25): raising the per-test or global timeout, or the shared wait limit, is not an acceptable fix by itself. It is allowed only for a specific test, and only with evidence that the test is legitimately slow on an idle machine.
- `.agents/skills/implement-slice/references/testing-rigor.md` — "Repeated runs" (20 runs for a fix to an intermittent failure; per-run capture; duration comparison before attributing failures to load)
- `docs/features/ui-restyle/slices/01a-reliable-local-zero-session-tests.md` and its implementation record — the earlier race fix and the list of session tests with the same shape
- `docs/features/ui-restyle/slices/03-user-list-in-new-look.implementation.md`, `docs/features/ui-restyle/slices/03a-application-frame.implementation.md`, `docs/features/infrastructure/slices/04-api-exception-handling-and-validation-keys.implementation.md` — the recorded timeout runs
- `AGENTS.md` sections 32, 37 and 40 — frontend verification, the upper-case drive-letter rule, the shared frontend test helpers
