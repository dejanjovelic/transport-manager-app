# Testing rigor

Read this when the slice touches security or authorization, limits,
deadlines, rounding, time, concurrency, non-trivial lifecycle rules, an order
of steps, an all-or-nothing write or rollback, test infrastructure or shared
fixtures, behavior that depends on culture or locale or on an order the
environment decides, or when a test fails intermittently.
Apply only the sections whose trigger matches the slice.

General rule for all sections: use non-interactive commands, redirect output
to a file, and read the summary and the failures rather than the full log.

## Boundary values

Trigger: behavior depends on a threshold, limit, deadline, rounding, or time.

Test exact boundary inputs: the value equal to the threshold, one unit on each
side, zero or empty while still valid, and the effect of rounding or
truncation in the contract. Test doubles must be able to return these values;
clean, round values alone are not sufficient evidence.

## Environment-dependent behavior

Trigger: a result depends on culture or locale (sorting, case conversion,
formatting), on the order in which a database or collection returns items, or
on another property of the environment.

Include cases where a plausible wrong implementation gives a different result
(for example names whose order differs between the project culture and an
invariant or ordinal comparison, or the same data supplied in both orders),
and show by mutation that the test fails for that wrong implementation.

## Tests that can tell right from wrong

Trigger: a criterion requires an order of steps (something happens before or
after a step), an all-or-nothing write or rollback, that nothing else changes,
or behavior that applies only under a condition.

A test is evidence only if a plausible wrong implementation fails it:

- Order of steps: observe the step itself (for example, record the call that
  reads the data), not only its visible result.
- Rollback: make the failure happen after the earlier writes succeeded, inside
  the same transaction, and check that every one of them was undone. A
  failure before the first write proves nothing about rollback. Keep this as
  a permanent test, not only a temporary probe.
- Nothing else changes: start every checked field at a value different from
  the one the operation would write, so a wrong write is visible.
- A condition: test both branches, and mutate the condition itself.

## Mutation evidence

Trigger: high-consequence behavior, namely security or authorization, limits,
concurrency, time, or a state transition whose wrong outcome would corrupt
data or bypass a rule. A field update that no rule constrains does not
qualify.

Scope: mutate at least the key rule of each such criterion. Add mutations
where a single one would leave an important branch of the rule untested.

1. Apply a temporary mutation to production code.
2. Run only the targeted tests. Confirm that tests actually executed and the
   targeted test failed. A run that executes no tests, fails during setup, or
   waits for input is not evidence: fix the command and rerun.
3. Restore the file exactly and verify the restore by diff or hash.
4. Report each mutation and the test that caught it, or that it survived.

Mutation runs can write artifacts the final code never would (log entries
with test secrets, leftover databases). After restoring, list such artifacts;
delete them only when they are ignored by Git and contain only test data. Any
claim about artifact content (for example "logs contain no secrets") must come
from searching every relevant file in full, with a search command, not from
reading the newest entries.

## Races and intermittent failures

Trigger: a test fails intermittently, or the defect is a race.

- Find the race. Fix it by waiting for a concrete observable condition (a
  state, a call count, an attached listener, a rendered element), never by a
  fixed delay or a fixed advance of a fake clock.
- When the race cannot be made to fail deterministically, test its
  deterministic precondition instead (for example, that one test's cleanup
  destroys another test's resource), show that this test fails on the unfixed
  code, and state that the race itself is covered only indirectly.
- Report every such fix. Mark fixes to pre-existing tests explicitly and state
  what the test still asserts.

## Shared test state

Trigger: the slice adds or changes test setup, cleanup, or fixtures.

Setup and cleanup must not reset process-wide shared state (global connection
pools, static caches, environment variables, the current directory, console
encoding) while tests can run in parallel. Scope cleanup to the test's own
resources, or run the test without parallelism and restore the state even when
the test fails.

## Repeated runs

Trigger: the slice changes test infrastructure, shared fixtures, concurrency,
or timing, or fixes an intermittent failure.

- Run the full suite repeatedly on one build: 10 runs, or 20 for a fix to an
  intermittent failure.
- Before starting, set up per-run output capture (for example a test-results
  file per run). Use a small script that loops the runs and prints only a
  summary line per run plus the assertion message and stack trace of each
  failure.
- Report the number of runs and every failure with its captured message. A
  failure whose message was not captured proves nothing: rerun with capture
  before calling it unrelated, environmental, or load-related.
- Before attributing timing-related failures to pre-existing flakiness or to
  the environment, compare the failing tests' durations with normal runs. A
  control run on the base commit proves nothing if it ran under the same slow
  or throttled conditions; restore normal conditions (for example, disable
  sleep or power saving) and rerun before concluding.
- Do not repeatedly run expensive unrelated suites when they add no useful
  confidence.
