# Slice 01a — Make the local-zero session tests reliable

## Goal

The session test "still reports the connection at local zero on 502" in `TransportManager-fe/src/components/SessionLifetimeMonitor.test.tsx` no longer fails intermittently. Local zero is the moment the application's own countdown says the session has expired. This is a corrective slice that follows Slice 01 and comes before the remaining restyle slices.

## What to build

Find the confirmed cause of the intermittent failure in the start-up sequence of the local-zero tests and remove it, so each test waits for a concrete observable condition before it advances the fake clock.

Known facts (Slice 01 review, Review 2, finding 1):

- The test failed once in 15 full runs with `Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"`, taking 4790 ms of its 5-second limit. The idle warning did not appear within the 3-second wait.
- The test opens `/lozinka`, which renders inside the shared layout since Slice 01; the local-zero tests became noticeably slower on the branch.
- The cause is not proven. The review's plausible cause is a race in the test: the fake clock is advanced before the session monitor's idle timer is started from the latest activity. One candidate path: typing into the password field counts as activity and sends an activity request; if its answer arrives after the 26-minute clock advance, the idle deadline is restarted and the warning does not appear in time.

The local-zero tests share one start-up step (reach local zero on the password page with unsaved input). Its fix applies to all of them: the three server-error cases and the five connectivity-failure cases, 502 among them. The `server errors` group already waits for the monitor to listen for activity before advancing the clock; follow that kind of concrete wait.

## Acceptance criteria

- The confirmed cause is identified and stated in the implementation record, with how it was confirmed (for example, by forcing the race deliberately and showing the unfixed start-up step then fails). If the race cannot be made to fail deterministically, the record shows a test of its deterministic precondition failing on the unfixed code and states that the race itself is covered only indirectly.
- Before each clock advance whose outcome depends on it, the local-zero start-up step waits for a concrete observable condition (for example, the answer to the activity request has arrived, or a listener is attached), never a fixed delay or an extra fixed clock advance.
- The per-test limit (5 s) and the shared Testing Library wait limit (3 s) are unchanged; no test-specific limit is raised.
- What each local-zero test asserts, and the order of its steps, is unchanged apart from the added wait.
- The production code of the session monitor is unchanged. If the cause turns out to be a defect in production code, implementation stops and returns it as a decision before changing behavior.

## Affected boundaries

- Frontend tests (session lifetime tests)

This is not an implementation checklist.

## Blocked by

- Slice 01 — Show every normal-session page in the shared layout with the side menu

## Out of scope

- Other session tests that have not been seen failing
- Making the shared layout render faster
- Any change to session rules, texts, timers, or dialog behavior

## Verification

- At least 20 full runs of the frontend test suite in a row on one build, with per-run output capture, and no failure of the local-zero tests; report every failure with its captured message.
- Compare the local-zero tests' durations with the runs reported in Review 2.
- Run `npm run lint` and `npm run build`.

## Source decisions

- `docs/features/ui-restyle/slices/01-shared-layout-with-side-menu.review.md` — Review 2, finding 1 (non-blocking verification gap) and "User decision on finding 1 (2026-11-22)": fix later as a separate small slice, before the next restyle slice
- `docs/DESIGN.md` — session rules (idle warning, local deadline, check at local zero), which this slice does not change
