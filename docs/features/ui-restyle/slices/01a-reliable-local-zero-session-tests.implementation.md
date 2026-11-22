# Slice 01a — Make the local-zero session tests reliable: implementation record

## Pass 1 - 2026-11-22 - initial

### Implemented

Slice 01a, "Make the local-zero session tests reliable". The start-up step shared by the eight local-zero tests in `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx` (`failAtZero`) now waits for two concrete conditions:

1. Before typing, it waits until the session monitor listens for activity.
2. Before the 26-minute clock advance, it waits until the renewal that typing triggered has been sent. It then releases that renewal's answer inside `act`, so React has applied the renewed deadlines before the clock moves.

The eight tests are the three server-error cases (500, 400, 403) and the five connectivity-failure cases (no response, a timeout, 502, 503, 504).

### Confirmed cause

Typing into the password field counts as activity, so the monitor sends one renewal (`GET /auth/antiforgery`, then `POST /auth/session/activity`). The step then advanced the fake clock by 26 minutes in one `act` scope.

If React had not yet applied the renewal's deadlines when that advance started, the following happened:

1. The monitor's timer from the deadlines received at start-up was still scheduled, for the warning point at 25:00.
2. Inside an async `act` scope, React holds every update until the callback ends. This is `recursivelyFlushAsyncActWork` in `react/cjs/react.development.js`, which flushes the queue only after the callback has resolved. So the timer fired at 25:00, but React applied its update only at the end of the advance, at 26:00, together with the renewed deadlines.
3. The renewed deadlines put the warning point a few milliseconds after 25:00, for example 25:00.020. The monitor evaluated the phase at the stored time, 25:00, and got "active".
4. It then scheduled its next evaluation from the current time, 26:00. The renewed warning point had already passed, so the next evaluation was the expiry, four minutes later.
5. The idle warning therefore did not appear within the 3-second wait. That is the reported failure: `Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"`, close to the 5-second limit.

**How it was confirmed.** I forced the race in a copy of the frontend in the scratchpad. The copy's `node_modules` was a link to the repository's `node_modules`. I delayed the renewal answer by a fake-clock timer, so that it arrived after typing, inside the advance.

- On the unchanged start-up step, a delay of 100 ms and a delay of 1000 ms both failed, with exactly the reported message, after 4.7–5.1 s across two runs.
- A delay of 30 s also failed.
- A final run of the recorded file below gave the same results: 100 ms, 1000 ms and 30 s failed with the reported message, and 61 s passed.
- A delay of 61 s passed. With that delay the renewed warning point falls after 26:00, so the next timer is the warning itself. This is consistent with the cause.

The code used to force it, as a temporary test file `src/components/forceLocalZeroRace.test.tsx` in the copy, so the review can repeat it:

```ts
import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, it, vi } from "vitest";
import { api } from "../api/api";
import { renderApp } from "../test/renderApp";
import { createSessionServer, installTestClock } from "../test/sessionTestServer";

const minute = 60_000;
const idleWarningTitle = "Sesija uskoro ističe zbog neaktivnosti";

describe("forced local-zero race", () => {
  const originalAdapter = api.defaults.adapter;
  let clock: ReturnType<typeof installTestClock>;
  beforeEach(() => {
    clock = installTestClock();
  });
  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    clock.uninstall();
    vi.restoreAllMocks();
  });

  // The unchanged start-up step of failAtZero, with the renewal answer delayed by `delay`
  // ms of fake time. Expected: 100, 1000 and 30000 fail with the reported message; 61000 passes.
  it.each([100, 1000, 30_000, 61_000])("renewal answer delayed %i ms", async (delay) => {
    const server = createSessionServer();
    api.defaults.adapter = server.adapter;
    server.on("post /auth/session/activity", (config) =>
      new Promise((resolve) => setTimeout(resolve, delay)).then(() => server.handle(config)));
    renderApp("/lozinka");
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    await user.type(await screen.findByLabelText("Trenutna lozinka"), "NacrtUnosa1!");
    await clock.advance(26 * minute);
    await screen.findByRole("alertdialog", { name: idleWarningTitle });
  });
});
```

Run it from the copy with `npx vitest run src/components/forceLocalZeroRace.test.tsx`. Use a path whose drive letter is upper case.

**Not reproduced naturally.** I instrumented the unchanged step in the scratch copy and ran the full suite 15 times, which is 120 starts of the local-zero tests. All passed. Every time, the monitor already listened before typing, and the renewal was answered 20 ms after sign-in, before the advance. The race therefore needs a slower machine than these runs had. The forced runs are the evidence for the cause.

**Fixed step under the same forcing.** The fixed step installs its own hold on the first renewal answer, which replaces the delay above, so this forcing cannot be applied to it unchanged. Instead it decides the order directly: the answer is released only inside `act`, after typing and before the advance.

A preliminary variant only waited until the fake server had answered the renewal with 200. It passed under the 100 ms and 1000 ms forcing, but it was rejected for two reasons:

- It proves only that the answer arrived, not that React applied it.
- It succeeds only because Vitest's `shouldAdvanceTime` (set by `installTestClock`) moves the fake clock with real time, which makes it a disguised delay.

### Helper behavior: only the first renewal answer is held

`holdFirstRenewal()` holds the answer to the first `POST /auth/session/activity` only:

- While that answer is held, any further renewal request is answered at once by the fake server, as before.
- `release()` removes the override, then answers the held request with the fake server's normal answer.
- Every renewal after the release goes to the fake server's normal handling, as before the change.

This was checked with a temporary test in the scratch copy, which passed:

1. A second renewal sent while the first was held got 200 at once, and the first was still pending.
2. After the release, the first got 200.
3. A third renewal got 200.
4. All three were logged with status 200.
5. A further renewal still extended the server's idle deadline.

The application never sends a second renewal while one is in flight (`renewSession` joins the running one). So in the local-zero tests the hold affects exactly the one renewal that typing triggers.

### Observation: the monitor evaluates the phase with a stored time

This is recorded as an observation, not a defect, by the user's decision of 2026-11-22.

`SessionLifetimeMonitor` computes the phase from its stored `now`, but schedules the next evaluation from the current monotonic time. If new deadlines are applied while `now` lies before a phase boundary of those deadlines that has already passed, that boundary is skipped until the next one.

In a browser, React applies a renewal immediately, and a renewal's new warning point lies about 25 minutes after its receipt. The skip shows here only because React holds all updates during one long fake-clock advance. No production code was changed.

### Other session tests that type or click and then move the clock right away (not changed)

The slice excludes tests that have not been seen failing, so these are listed only:

- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`, "local deadline" › "hides but keeps private content and unsaved input until the server answers". It types on `/lozinka`, sets the server offline, then advances 31 minutes.
- `TransportManager-fe/src/components/DialogSessionInteraction.test.tsx`. The shared `openDialog` step types into the create or edit dialog, or chooses a role, then:
  - "keeps the idle warning visible…" advances 125 s;
  - the test at line 164 advances 26 minutes;
  - the test at line 175 advances 181 s;
  - the tests at lines 220, 239 and 258, among them "ignores Escape while focus is in the session warning…", each advance 125 s.
- `TransportManager-fe/src/layouts/AppLayout.test.tsx`, "menu on a narrow screen with the session warning" › "stays open, with the warning, when Escape is pressed in the session warning". It clicks the menu button, which is activity, then advances 125 s.

`TransportManager-fe/src/context/SessionLoss.test.tsx` types but does not advance the clock afterwards, so it is not listed.

### Decisions

- **Is the monitor's evaluation with a stored time a production defect?** Options: stop and decide it as a defect, or record it as an observation. Recommendation: an observation, because it cannot occur when React applies updates immediately. The user's choice (2026-11-22): not a production defect; continue, and record it as an observation (above). No design record changes.
- **Which wait to use before the clock advance?** The approved preview proposed waiting for the 200 answer. The user asked whether that guarantees React has applied the deadlines. It does not, so the approach was revised to holding the first renewal answer and releasing it inside `act`. The user approved the revision, with the condition that only the first renewal answer is held and later ones are answered normally (above).

### Changed files

- `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx`: the start-up step `failAtZero` gains the two waits and the release inside `act`. The new helper `holdFirstRenewal` is added next to it. Nothing else in the file changed.
- `docs/features/ui-restyle/slices/01a-reliable-local-zero-session-tests.implementation.md`: this record.

### Tests added or changed

- Changed: the start-up step of the eight local-zero tests, the existing pre-existing tests.
- Each test still asserts the same things, in the same order, except for the added waits. It reaches local zero on `/lozinka` with unsaved input, and the check at zero fails with the given outcome. The server-error cases check:
  - the server-error text;
  - Retry;
  - that the content is hidden and inert;
  - that the input is kept;
  - that no automatic follow-up is sent, and that Retry, `online` and visibility each send one check;
  - the restore after a renewal elsewhere;
  - exactly one renewal in total.

  The connectivity cases check the connection text, the absence of the server-error text, and that the input is kept.
- No test was added. The forcing test and the helper check were temporary and are recorded above.

### Verification performed

All checks below ran on the final code, in the repository working tree unless a scratch copy is named.

- **Focused:** the session test file, `SessionLifetimeMonitor.test.tsx`: PASS, 62 of 62.
- **Full frontend suite, 20 consecutive runs on one build:** PASS, 438 of 438 in every run, 38.6–42.5 s per run.
  - Each run's console output and JSON report were saved separately in the scratchpad.
  - There were no failures to report.
- **Durations of the local-zero tests:** the slowest of the eight per run took 664–767 ms. Review 2 measured 755–875 ms on the Slice 01 branch and 384–506 ms on the base commit. So the added waits do not make these tests slower than the branch was.
- **Aborted earlier batch, reported for completeness.** A first batch of 20 runs on the same code ran at about twice the normal duration (84–95 s per run instead of about 41 s).
  - In its runs 2, 3, 4 and the partial run 5, the same unrelated test timed out: `TransportManager-fe/src/pages/UsersPage.test.tsx` › "user list page" › "requests the list with each changed control and returns to the first page", with `Error: Test timed out in 5000ms.` Its durations were 4988–5084 ms.
  - No local-zero test failed in that batch; their slowest took 459–582 ms.
  - I stopped the batch and ran one control run each in the scratch copy (44.9 s) and in the repository (44.0 s). Both had normal duration and passed, so the batch had run on a temporarily slowed machine.
  - The slice does not touch `UsersPage.test.tsx`. In the 20 runs at normal speed, that test always passed.
- **Earlier diagnostic runs, before the change:**
  - In the instrumented 15 runs, runs 7 and 8 each picked up a temporary probe file in the copy: one failed to load, the other contained the two deliberately failing forcing tests. These were artifacts of the probing.
  - The other runs passed.
- **`npm run lint`:** PASS.
- **`npm run build`:** PASS. This includes `check:api` and `tsc -b`.
- **Artifacts:**
  - `npm run build` overwrote `TransportManager-be/TransportManager.Api/wwwroot/`, which Git ignores.
  - Vitest may have updated its cache inside `node_modules`.
  - The scratch copy, probes and run outputs are in the scratchpad.

### Acceptance criteria status

| Criterion | Status | Evidence |
|---|---|---|
| Confirmed cause identified and stated, with how it was confirmed | PASS | "Confirmed cause": the race was forced. The unchanged step failed deterministically with the reported message at 100 ms and 1000 ms delays; the code is recorded above. |
| Before each clock advance whose outcome depends on it, the step waits for a concrete observable condition, never a fixed delay or extra fixed clock advance | PASS | Wait for the activity listener; wait for one renewal request; release its answer inside `act`, whose flush applies the deadlines before it returns. No delay; the only clock advances are the step's original ones. |
| Per-test limit (5 s) and shared wait limit (3 s) unchanged; no test-specific limit raised | PASS | The diff touches only the start-up step and adds the helper; `src/test/setup.ts` and the Vitest configuration are unchanged. |
| What each local-zero test asserts, and the order of its steps, unchanged apart from the added wait | PASS | The diff is limited to `failAtZero` plus the helper. The test bodies are unchanged, and the one-renewal assertion still holds. |
| Production code of the session monitor unchanged; a production defect returns as a decision | PASS | No production file changed. The monitor's stored-time evaluation was raised as a decision; the user ruled it is not a defect, and it is recorded as an observation. |
| Verification: at least 20 full runs in a row on one build, with capture, no local-zero failure | PASS | 20 of 20 passed, each run's output captured. |
| Verification: compare durations with Review 2 | PASS | 664–767 ms against 755–875 ms. |
| Verification: `npm run lint`, `npm run build` | PASS | Both passed. |

### Scope check

The change stays inside the slice: one start-up step and its helper, in one test file.

- Other session tests with the same shape are listed but not changed, as the slice requires.
- No session rule, text, timer, dialog behavior, layout speed or time limit was changed.

### Remaining issues

- The race cannot occur naturally on this machine at normal load. The fix is evidenced by the forced runs and by how `act` works, plus 20 passing runs. There is no permanent test that forces the race.
- `UsersPage.test.tsx` › "requests the list with each changed control and returns to the first page" is close to its 5-second limit when the machine is slow (4988–5084 ms in the slowed batch). This is outside this slice, and it was already noted as close to its limit on the base commit in the Slice 01 record.
- The monitor's stored-time evaluation is recorded as an observation (above).

### Git state

- Working branch: `claude/ui-restyle-reliable-local-zero-session-tests`.
- Base: `master`, at `6df981c880b6143f89e3987bd9436e7f64f35ba8`. HEAD is the same commit.
- The working tree contains only this slice's changes: the test file and this record.
- No commit, push or merge was done.

### Handoff

Ready for review-slice.
