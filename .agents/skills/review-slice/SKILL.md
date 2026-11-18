---
name: review-slice
description: Independently review one implemented vertical slice against its approved acceptance criteria, authoritative project decisions, implementation, tests, scope, and completion report. Use after implementation and before accepting, committing, or continuing to the next slice. Do not use for implementing fixes or for a general repository-wide audit.
---

# Review Slice

Perform an independent, evidence-based review of exactly one implemented vertical slice.

The objective is to determine whether the slice is correct, sufficiently verified, consistent with authoritative project decisions, and contained within its approved scope.

Review the implementation as it exists. Do not redesign the application, implement fixes, or expand the requested scope unless the user explicitly asks for a separate correction pass.

## 1. Preserve independence

Treat the implementation completion report as a claim to verify, not as authoritative evidence.

Do not assume that:

- a reported command was executed merely because it is listed;
- a passing test proves the behavior named by the test;
- separate unit tests prove end-to-end integration;
- compilation proves runtime behavior;
- an acceptance criterion is satisfied merely because related code exists;
- a conventional pattern is required when the project has not required it.

Prefer primary evidence from:

- the approved slice;
- applicable project instructions;
- confirmed design documents and ADRs;
- the actual implementation;
- migrations and configuration;
- relevant automated tests;
- executable verification results when available;
- the complete diff and Git state when available.

Clearly distinguish independently verified evidence from implementer-reported evidence.

## 2. Default to read-only review

Do not modify source code, tests, configuration, documentation, Git state, or generated artifacts during the review. The only permitted write is the review record described in section 14, after the review has concluded.

Read-only inspection and non-mutating verification commands are allowed when available and appropriate.

If verification would create or modify project files, require additional authorization or use an isolated disposable environment when permitted.

Before running build, test, migration, formatting, application, or other
verification commands, determine whether they can create or overwrite build
outputs, databases, logs, caches, generated files, or other artifacts. Prefer an
isolated copy, worktree, or temporary directory when review must remain
read-only. Record where the verification ran, what it created or changed, and
whether temporary artifacts were cleaned up. Do not claim that no files were
modified solely because `git status` is clean; ignored files may still have
been created or overwritten.

If the user asks for fixes, finish or clearly conclude the independent review before beginning a separate implementation pass.

## 3. Establish the review contract

Before judging the implementation, identify:

- the exact slice identifier and title;
- its goal;
- every acceptance criterion;
- affected boundaries;
- explicit out-of-scope behavior;
- required verification;
- applicable project instructions;
- relevant confirmed design decisions and ADRs;
- the claimed changed-file set;
- the claimed verification and completion report.

When the user does not supply the completion report, read the latest entry of the implementation record `docs/features/<feature>/slices/NN-<behavior>.implementation.md`. Use the base commit SHA it reports to inspect the diff (`git diff <base>` plus untracked files). If no base SHA is available, treat diff completeness as a review-state limitation.

Do not invent missing requirements.

If an essential source is unavailable, continue with the evidence that is available and mark affected conclusions `NOT VERIFIED`. Ask for missing material only when it prevents a meaningful review.

If the review request contains unfilled template placeholders (such as
`<result>`) or statements that contradict the records or the code, say so at
the top of the report, treat that information as not supplied, and continue.

## 4. Resolve authority by responsibility

Do not apply a simplistic rule that one document always overrides every other document.

Interpret each source according to its responsibility:

- the slice defines the approved behavior and scope of the current change;
- design documents and ADRs define confirmed cross-slice behavior and material decisions;
- project instructions define engineering rules, technologies, architecture, and workflow;
- existing binding contracts define behavior that must remain compatible;
- implementation and tests provide evidence, not authority over requirements;
- the completion report describes claims made by the implementer.
- implementation and review records are historical snapshots of past passes; they are evidence of what was claimed or found, never authority over requirements or design. Do not edit earlier entries.

If authoritative sources give incompatible instructions with real implementation consequences, report the exact conflict and mark the affected conclusion blocked or not verified. Do not silently choose the more convenient source.

Harmless wording differences are not authority conflicts.

## 5. Build an acceptance-evidence map

Review every acceptance criterion individually.

For each criterion, identify:

- implementation evidence;
- persistence, configuration, migration, security, or integration evidence when relevant;
- automated test evidence;
- manual or executable verification evidence when required;
- missing evidence or contradictory behavior.

Use only these statuses:

- `PASS` — the required behavior exists and the available evidence is adequate;
- `FAIL` — the implementation contradicts or does not satisfy the requirement;
- `NOT VERIFIED` — the implementation may exist, but required evidence is missing, unavailable, or insufficient.

Do not use `PASS` solely because a test has a matching name.

A criterion may be implemented correctly while its runtime behavior remains `NOT VERIFIED`. Explain that distinction rather than hiding it.

## 6. Inspect the complete implementation surface

Inspect every changed, created, deleted, and generated file when the diff is available.

Also inspect unchanged files that materially affect the slice, such as:

- dependency registration and startup;
- configuration and environment handling;
- authentication and authorization setup;
- entities and persistence configuration;
- migrations and model snapshots;
- transaction boundaries;
- logging configuration;
- public contracts and consumers;
- test infrastructure and shared fixtures.

Do not limit the review to files named in the completion report.

When Git history or the diff is unavailable, state that changed-file completeness and unrelated modifications cannot be independently verified.

Files ending in `.implementation.md` or `.review.md` beside the slice are workflow records of the slice, not implementation scope creep.

Do not classify an item as slice scope creep merely because it is currently
present or modified in the working tree. First determine whether the available
diff, base revision, completion report timing, or other evidence attributes it
to the reviewed slice. A later review-support change, pre-existing user change,
or item of unknown origin may contradict a claim that the working tree contains
only slice changes, but it is not automatically part of the slice
implementation. When attribution cannot be established, report it as a
review-state limitation and keep it separate from implementation scope.

## 7. Review by consequence, not aesthetics

Look for defects and violations in the following areas when relevant:

### Correctness

- required successful behavior;
- rejected and invalid behavior;
- state transitions;
- boundary conditions;
- error handling;
- cancellation and failure paths.

#### Defect hunt beyond the criteria

Acceptance criteria name what must work; defects usually hide where no
criterion looks. Actively try to break the changed code. Check, when relevant:

- empty, null, missing, very long, or duplicate input, and values at type limits;
- repeated or concurrent requests: double submit, two users editing the same
  record, a request arriving after the state it relied on changed;
- async mistakes: missing `await`, `async void`, blocking calls, unobserved
  failures, cancellation ignored;
- data access: queries inside loops, loading more data than needed, tracked
  entities changed unintentionally, missing filter for soft-deleted or
  inactive records;
- frontend state: stale data after a mutation (missing query invalidation),
  loading and error states, a form submitted twice, a response from an older
  request overwriting a newer one, private data left after sign-out;
- callers and consumers of changed code outside the diff that now behave
  differently.

Report a suspected defect only with a concrete scenario: the input or
sequence of steps, the expected result, and the actual result. Confirm it
when possible with a temporary test or probe in an isolated copy, and remove
it afterwards. A scenario you could not confirm is reported as `NOT VERIFIED`
with the reason, not as a confirmed `Defect`.

### Persistence and transactions

- schema alignment with confirmed design;
- required constraints and nullability;
- atomicity;
- rollback behavior;
- provider-specific requirements;
- concurrency and retry behavior;
- migration/model-snapshot consistency.

### Security and privacy

- authentication and authorization boundaries;
- credential handling;
- secret exposure through arguments, configuration, environment, output, exceptions, or logs;
- secure framework APIs instead of custom credential storage;
- unsafe defaults or bypasses.

### Logging

- required events are recorded;
- secrets and unnecessary personal data are excluded;
- structured logging is used where required;
- events are not misleadingly duplicated;
- failure logs contain useful but safe context.

### Architecture

Report an architectural problem only when the implementation violates an applicable project rule or creates a concrete maintainability, ownership, security, testing, or dependency problem.

Do not require a repository, Unit of Work, interface, DTO, mapper, domain type, layer, or design pattern merely because it is conventional.

Judge abstractions semantically:

- framework services may already provide the required boundary;
- an ORM or data-access context may already provide unit-of-work behavior;
- explicit mapping may be clearer for security-sensitive or business-significant construction;
- not every request or result object is an API DTO;
- not every enum represents a domain concept;
- folder and suffix choices are findings only when they create an actual contract or ownership problem.

If project rules appear to require an unnecessary abstraction, report the tension instead of mechanically demanding a redesign.

### Scope

Identify:

- behavior unrelated to the slice;
- new public endpoints or contracts not required by the slice;
- speculative infrastructure;
- premature abstractions;
- unrelated refactoring;
- implementation of adjacent planned slices.

Small supporting changes required for the approved behavior are not automatically scope creep.

## 8. Evaluate the tests as evidence

Inspect what each relevant test actually arranges, executes, and asserts.

Determine whether tests prove:

- observable behavior rather than implementation details;
- persisted state rather than only returned values;
- rejected operations leave state unchanged;
- transaction rollback when failure can occur after partial work;
- security and authorization boundaries;
- absence of secrets from relevant outputs;
- real integration across boundaries when the slice requires it.

Do not treat separate mocked command tests and isolated persistence tests as proof of their complete integration.

Identify misleading test names, incomplete assertions, false positives, and important untested paths.

Where behavior depends on thresholds, limits, deadlines, rounding, or time,
check that tests use exact boundary values and that test doubles can produce
them.

For high-consequence behavior, run your own mutations instead of relying on
reported ones. Confirm that each run executed tests and that the targeted test
failed, and restore files exactly. A run with no executed tests or a setup
failure is not evidence.

Check every fix to an intermittent test: it must wait for a concrete condition
and must not weaken assertions. Compare changed pre-existing tests with the
base.

When the slice changes test infrastructure, shared fixtures, concurrency, or
timing, run the full suite repeatedly in an isolated copy (at least 10 runs)
and capture every failure message. A nondeterministic failure in a test the
slice adds or changes is a required finding.

In any run you make, for any reason, capture the names and messages of
failing tests before rerunning.

Treat test setup or cleanup that resets process-wide shared state while tests
run in parallel as a verification gap, even when the suite currently passes.

When a rule that the slice's criteria or the confirmed design require for
this behavior (for example "a failed audit write rolls the change back") has
no permanent test that would fail if the rule were broken, report it as a
required finding, even when your own temporary probe shows that the current
code is correct. When the project's test setup cannot express such a test
(for example real browser navigation or layout), report it instead as a
verification gap with the manual steps that cover it.

Do not demand arbitrary coverage percentages or tests for behavior outside the slice.

## 9. Assess verification claims

For every reported verification command or manual check, classify it as:

- independently reproduced;
- supported by preserved output or another verifiable artifact;
- reported by the implementer but not independently confirmed;
- not run;
- failed.

Do not convert an implementer-reported `PASS` into an independently verified result.

If a required manual check was not run, determine whether code inspection and automation provide sufficient evidence. If not, use `NOT VERIFIED`.

When tests only simulate the real environment for behavior that depends on
real rendering, timing, browser, operating-system, console, or process
behavior, state which part remains unverified and list the manual steps the
user must run before committing. Mention this limitation in the verdict
explanation, even when the verdict is `ACCEPT`.

Check that reported verification ran on the final code: compare it with the
last code change and with artifacts (for example, a build output older than the
latest source edit). When in doubt, rerun the checks yourself in an isolated
copy.

## 10. Assess the completion report

Compare the completion report with the actual implementation.

Check whether it:

- identifies the exact slice;
- lists the complete changed-file set;
- describes why each change was needed;
- accurately describes tests;
- reports only verification actually performed;
- provides evidence for every acceptance criterion;
- discloses verification limitations;
- identifies scope expansion;
- identifies remaining issues;
- accurately describes Git state;
- justifies readiness for review.

Report unsupported, overstated, incomplete, or contradicted claims separately from implementation defects.

## 11. Classify findings precisely

Every finding must be classified as one of:

- `Defect` — required behavior is wrong or missing;
- `Authoritative violation` — implementation contradicts an applicable project instruction, design decision, ADR, or binding contract;
- `Verification gap` — the implementation may be correct, but required evidence is insufficient;
- `Scope creep` — the change introduces unrelated behavior or work;
- `Review-state limitation` — repository or environment state prevents reliable attribution or verification and is not, by itself, an implementation defect;
- `Open decision` — behavior that the authoritative sources do not define and
  that has a user-visible or operational consequence, such as an unhandled
  error or HTTP 500 reachable through a realistic concurrent or repeated
  request; the user must decide whether and when to change it;
- `Optional improvement` — a non-required improvement with no current correctness or compliance impact.

Do not present optional improvements as blocking findings.

Classify an unintended outcome as a `Defect` when an authoritative source
defines the intended outcome. Otherwise classify it as an `Open decision`, not
as an optional improvement. An open decision does not block `ACCEPT` by itself.

Use severity according to consequence:

- `P0 Critical` — immediate severe security, data-loss, or system-wide failure;
- `P1 High` — required behavior or a material confirmed decision is violated;
- `P2 Medium` — meaningful correctness, integration, maintainability, or verification problem;
- `P3 Low` — contained rule violation or minor scope issue with limited consequence.

Severity is independent of code size.

## 12. Avoid redesign during review

For each required finding, explain:

- what is wrong;
- why it matters;
- the authoritative requirement or observable consequence;
- exact evidence;
- the smallest correction boundary.

Do not prescribe a broad architecture unless the existing design requires it.

When several fixes are possible, describe the required outcome and relevant constraints. Do not silently turn one preferred implementation into a requirement.

## 13. Final review report

Return the result in this order.

### Verdict

State one:

- `ACCEPT` — no blocking defects, authoritative violations, or material verification gaps remain;
- `CHANGES REQUIRED` — one or more blocking findings must be corrected;
- `INCONCLUSIVE` — essential evidence or authority is unavailable or conflicting.

Briefly explain the decision.

### Findings

List required findings first, ordered by severity.

For every finding include:

- severity and classification;
- concise title;
- requirement or consequence;
- exact file and location where possible;
- concrete evidence;
- smallest correction boundary.

Then list open decisions, each with the observed behavior, its consequence,
and the decision needed. Then list optional improvements. State `None` for an
empty group.

### Acceptance criteria

List every criterion individually with:

- `PASS`, `FAIL`, or `NOT VERIFIED`;
- implementation evidence;
- test or verification evidence;
- remaining limitation, if any.

### Tests and verification

State:

- what tests actually prove;
- important behavior they do not prove;
- independently reproduced checks;
- implementer-reported checks not independently confirmed;
- required checks not run;
- where independently reproduced checks ran;
- files or artifacts those checks created or overwrote, including ignored files;
- whether isolated or temporary verification artifacts were cleaned up.

### Scope assessment

State whether the implementation stayed within the approved slice. Separate necessary supporting work from real scope expansion.

### Completion-report assessment

Identify accurate, unsupported, incomplete, or contradicted claims.

### Handoff

State one:

- ready to accept and proceed;
- return to implementation with the exact required corrections;
- blocked pending specified evidence or authority.

When the verdict is `ACCEPT`, also provide a commit proposal headed with the
slice identifier and review number (for example `Commit proposal — Slice 07,
Review 3`):

- the exact repository-relative paths that belong to the slice, including its implementation and review records and any confirmed design-record update, based on `git status --untracked-files=all` (an untracked directory hides its files) and listed one path per line;
- items present in the working tree that must not be included, with the reason (preserved unrelated user changes, items of unknown origin, ignored build or runtime artifacts);
- anything unexpected, including ignored files that appeared during the slice, flagged explicitly;
- a suggested commit message.

Do not stage, commit, merge, or push. The user performs those actions.

Do not implement the corrections inside this review unless the user explicitly requests a separate implementation pass.

## 14. Persist the review record

After the review concludes, write the complete final review report to `docs/features/<feature>/slices/NN-<behavior>.review.md` beside the slice document.

- If the file does not exist, create it with a title naming the slice.
- Add each review as a new entry headed `## Review N - <date> - <verdict>`.
- At the top of the entry, state the base commit SHA and HEAD SHA reviewed, and which implementation-record pass was reviewed.
- Never rewrite or delete earlier entries.

This file is the only file the review may write. If it cannot be written, say so and do not claim that the record exists.
