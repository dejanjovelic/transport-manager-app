---
name: implement-slice
description: Implement exactly one approved vertical slice, including its tests and verification, after a mandatory implementation preview and explicit user approval. Use when an approved slice is ready to be implemented; do not use to design features, decompose work, or implement multiple slices together.
---

# Implement Slice

This is the first testable version of the workflow. Treat it as a working v1
to be exercised on real slices and refined from observed behavior, not as a
finished or immutable process.

## Purpose and boundary

Implement exactly one approved vertical slice as the smallest coherent change
that satisfies its acceptance criteria.

This skill owns how to implement that slice. It does not:

- redefine product behavior;
- redesign the feature;
- change the approved slice decomposition;
- implement several slices together;
- silently resolve new material decisions;
- perform the independent review that follows implementation.

The expected workflow is:

```text
confirmed design decisions
          |
          v
approved vertical slices
          |
          v
implement-slice
          |
          v
working implementation + tests + exact report
          |
          v
review-slice
```

## Core invariants

- Work on exactly one explicitly selected, approved slice.
- Treat its acceptance criteria as the implementation contract.
- Implement the narrowest complete behavior, not isolated technical layers.
- Make ordinary implementation decisions autonomously.
- Judge materiality by consequence, not by technical category or code size.
- Reuse suitable project mechanisms before creating new ones.
- Include tests and verification in the implementation.
- Use one Git branch for one slice.
- Do not change code or repository state before the user approves the
  implementation preview.
- Do not commit, push, merge, rewrite history, or delete branches unless the
  user separately and explicitly requests it.

## 1. Select exactly one approved slice

Require a single identifiable slice whose scope and acceptance criteria have
already been approved. Confirm that the slice is not marked blocked and that
its declared dependencies are satisfied.

If the request names several slices, asks for an unapproved slice, or leaves
the target materially ambiguous, do not choose or combine slices silently.
Ask the user to identify or approve exactly one slice before implementation.

Slice documents live at `docs/features/<feature>/slices/NN-<behavior>.md`
unless the repository has an established conflicting convention. Companion
files ending in `.implementation.md` or `.review.md` are workflow records,
not slices; never select them as the slice to implement.

A blocking slice counts as satisfied when its latest review record
(`NN-<behavior>.review.md`) ends with verdict `ACCEPT`, or when the user
explicitly confirms that it was accepted. Otherwise treat the dependency as
unsatisfied and ask before proceeding.

If the latest review record of the selected slice has verdict
`CHANGES REQUIRED`, or the user supplies such a review, run a correction pass
(section 21) instead of a full implementation.

A slice may cross several technical boundaries. That does not make it multiple
slices. Do not split implementation into layer-only deliverables such as
domain, persistence, service, API, UI, and tests when those layers together
form one approved behavior.

## 2. Load authoritative context

Before modifying code, inspect the context relevant to the selected slice:

- applicable repository and directory-level instructions such as `AGENTS.md`;
- the approved slice document;
- design documents and ADRs referenced by the slice;
- other applicable confirmed project or user decisions;
- existing implementation in the affected boundaries;
- existing tests and verification conventions;
- nearby reusable components, abstractions, and patterns.

Inspect enough of the repository to understand affected responsibilities,
state ownership, public and persistence contracts, error handling, security,
logging, configuration, and test conventions. Do not mechanically read the
entire repository when narrower inspection is sufficient.

Do not invent a local architecture before inspecting the existing one.

## 3. Apply authority by responsibility

Do not use a blind hierarchy such as `AGENTS > design > slice > code`.
Different sources are authoritative for different responsibilities:

- Explicit user decisions govern the choices the user has actually made.
- `DESIGN.md`, ADRs, and confirmed design records govern established material
  product, domain, security, data, and architecture decisions.
- Applicable `AGENTS.md` files and repository instructions govern engineering
  rules, architectural constraints, tooling, and local working conventions.
- The approved slice governs the behavior to implement now, its scope,
  acceptance criteria, dependencies, exclusions, and verification intent.
- Existing code and tests show current behavior, integrations, and established
  implementation patterns. They are evidence and constraints, but they do not
  silently overrule an approved material decision.

Use each source within its responsibility. A newer or more local file does not
automatically win a conflict outside its responsibility.

Implementation and review records (`*.implementation.md` and `*.review.md`
beside a slice document) are historical snapshots of past workflow passes.
They are evidence, not authority: they never establish requirements, design
decisions, or constraints. If a record disagrees with the slice, design
documentation, ADRs, or current code, the authoritative source wins. Never
edit earlier record entries to make them match current state.

If two applicable authoritative sources are incompatible in a way that affects
behavior or safe implementation, use the authoritative-conflict STOP rule.

## 4. Map acceptance criteria before implementation

Create an internal implementation map for every acceptance criterion:

```text
acceptance criterion
  -> behavior that must exist
  -> affected responsibility or boundary
  -> planned code/test change
  -> verification that will demonstrate completion
```

Also identify:

- the slice goal;
- explicit dependencies;
- explicit out-of-scope behavior;
- existing behavior that already satisfies part of the criterion;
- likely regression surfaces.

Use this map to control implementation and the final report. Do not rewrite the
approved slice into a new planning document or invent requirements while
mapping it.

## 5. Inspect Git state before any change

Before editing code or changing repository state, inspect at least:

- whether the working directory is a Git repository;
- whether the session was started from the repository root; if not, say so in
  the preview, because project instructions, local settings, and skills may
  not have loaded;
- whether the repository has an established baseline commit;
- the current branch or detached-HEAD state;
- the working tree and index status;
- relevant local and remote branch information when available;
- the likely base branch, whether it is usable, and whether it is unambiguous
  from repository context.

Git initialization and baseline establishment are outside this skill. Do not
run `git init` or create an initial or baseline commit as part of slice
implementation. The base branch name is project-specific; do not assume or
hard-code any specific base branch name.

If the repository has no established baseline commit or no usable base branch,
STOP and ask the user to establish the baseline outside this skill before
continuing.

Do not stash, discard, overwrite, move, or absorb existing changes merely to
start the slice.

If unrelated uncommitted or staged changes exist, STOP before implementation.
Report the affected paths and why they appear unrelated. Let the user decide
how those changes should be handled.

If existing changes are clearly part of the selected slice, describe them in
the preview and preserve them. The selected slice's own implementation and review
records (`*.implementation.md`, `*.review.md`) count as slice-related changes. Do not claim ownership of changes whose origin
or relationship to the slice is uncertain.

One approved slice uses one Git branch. If the slice branch does not exist,
propose a concise project-conventional branch name. If the correct base branch,
current branch relationship, detached state, existing branch reuse, or other
Git condition is ambiguous, propose the branch and base rather than silently
deciding. Include the ambiguity in the approval gate.

## 6. Mandatory pre-code implementation preview

During inspection and preparation, resolve STOP conditions before presenting
the implementation preview. If one or more unresolved material decisions are
found, do not bundle them into the preview for implementation approval. STOP
the affected work and resolve material decisions one at a time under the
material-decision rules. After each resolution, reload or re-evaluate any
implementation boundary, acceptance-criteria mapping, authority, Git plan, or
other context that the decision could have changed.

Apply the same pre-preview requirement to authoritative conflicts. Only after
there are no unresolved material decisions or authoritative conflicts, and
after reading the context, inspecting relevant code and tests, mapping the
acceptance criteria, and inspecting Git state, present a concise preview before
the first code edit or branch mutation.

The preview must contain:

### Slice

- slice identifier and title;
- concise implementation goal.

### Acceptance criteria map

- every acceptance criterion;
- the planned implementation and verification for each.

### Proposed implementation

- the implementation approach;
- expected files, components, or responsibilities to change;
- boundaries the behavior must cross;
- existing mechanisms to reuse;
- any limited refactoring that appears necessary;
- every claim about current behavior, and every assumption that a framework or
  library mechanism works for the existing types or configuration, that the
  plan or a recommendation depends on: give the evidence for each (the
  command, probe, or test and its result) or mark it `not yet verified`. When
  such a mechanism is the core of an acceptance criterion, run a short probe
  before presenting the preview;
- when the change touches start-up or another shared entry path (for example
  the program entry point or dependency registration): every process that
  executes that path, such as test hosts, build-time tools, and migration or
  code-generation tools, and the expected effect on each, including on
  existing tests.

### Tests and verification

- tests to add or change;
- focused checks planned during implementation;
- final build, test, lint, type-check, or manual verification expected by the
  slice and project instructions;
- whether the repeated-runs rule in section 15 applies, and why.

### Git

- current branch and working-tree state;
- proposed slice branch;
- proposed base branch;
- any ambiguity or existing slice-related changes.

### Scope

- behavior included in this slice;
- important adjacent or future behavior that remains out of scope.

### Material issues

- explicitly state `Material issues: None` or an equivalent unambiguous clean
  status. An unresolved material decision or authoritative conflict must have
  been handled before this preview rather than included here for approval.
- report substantial out-of-slice prerequisites separately when they prevent a
  clean preview, following the applicable STOP rule.

End with an explicit request for approval to proceed with this implementation.

## 7. Hard approval gate

Do not create or switch branches, edit code, generate migrations, install or
update dependencies, format files, or otherwise mutate the project before the
user explicitly approves the preview.

The implementation approval gate is not a mechanism for approving unresolved
material decisions or authoritative conflicts. Resolve those issues first,
re-evaluate the implementation context, and only then present the final preview
for approval to begin code changes.

A request to use this skill or implement the slice is not itself approval of
the preview. Approval must follow the preview and apply to the proposed
implementation and Git plan.

If the user changes the approach, scope, tests, branch, or base, update the
preview as needed and obtain explicit approval for the revised plan.

Only after approval:

1. create or switch to the approved slice branch, if needed;
2. confirm that the resulting Git state is the approved one;
3. begin editing code and tests.

If Git state changes materially between preview and execution, pause and report
the change instead of proceeding on stale approval.

Approval belongs to the session in which the preview was shown. If the approved
preview is not visible in the current session (for example, work resumes in a
new session), do not rely on an earlier approval: ask the user to supply the
approved preview, or present a new preview and wait for explicit approval.

## 8. Implement the smallest coherent vertical change

Implement all and only the behavior required to satisfy the selected slice.

"Smallest" does not mean the fewest files. "Coherent" means the behavior works
completely across every boundary the slice requires. A valid implementation
may include domain, persistence, service, API, UI, authorization, logging,
configuration, migration, and test changes when the approved behavior needs
them.

Every changed file must have a defensible relationship to the slice. Do not:

- implement acceptance criteria assigned to another slice;
- implement speculative future behavior;
- rename or reorganize unrelated code;
- clean unrelated warnings;
- replace working patterns merely because another design is preferred;
- expand the feature while solving a local implementation problem.

## 9. Exercise ordinary implementation autonomy

Make local, reversible, non-material implementation decisions independently.
Do not ask the user to choose between implementation-equivalent alternatives.

Ordinary decisions commonly include:

- local and private names;
- a small private helper;
- internal code organization or component decomposition;
- concrete framework mechanics needed to realize an established design;
- reuse of an established project abstraction;
- test organization consistent with nearby tests;
- minor behavior-preserving refactoring.

Choose using, as applicable:

1. the established requirement and acceptance criteria;
2. project engineering constraints and confirmed design decisions;
3. nearby code and test conventions;
4. the simplest maintainable implementation consistent with the above.

The existence of multiple reasonable implementations is not itself a reason
to stop.

## 10. Determine materiality by consequence

A decision is material when different reasonable choices could meaningfully
change one or more of:

- confirmed user-visible behavior or business rules;
- public or intentionally stable contracts;
- persisted data, schema, or data semantics;
- authentication, authorization, privacy, or security;
- established architecture or ownership boundaries;
- transaction or consistency semantics;
- important state transitions or lifecycle;
- external dependencies or operational responsibilities;
- compatibility with confirmed dependent or future behavior;
- approved slice scope or decomposition.

Do not classify a choice as material merely because it involves an endpoint,
DTO, route, database, framework, component, or many lines of code. Conversely,
a one-line choice can be material if its consequences cross these boundaries.

Environment availability does not establish a project decision. An installed
SDK, runtime, database, tool, package version, or other locally available
technology is evidence only of the current environment, not authorization to
select it as a project standard. If that selection is not already established
by an authoritative project source and could have cross-slice, architectural,
compatibility, persistence, deployment, security, public-contract, or other
material consequences, treat it as an unresolved material decision and STOP.

Framework and library defaults are also decisions. Leaving a default in place
is material when it determines security, session or authentication lifetime,
cookie or token behavior, public contract shape, data retention, or other
behavior listed above, and no authoritative source has established it. Name
the default explicitly and STOP rather than inheriting it silently.

When the slice or design requires a public or cross-boundary contract (API
request or response, event, DTO exposed to another component, generated
client) but does not establish its exact shape, field set, error format, or
status codes, that shape is a material decision.

If you are uncertain whether a choice has consequences in the areas listed
above, treat it as material. This applies to uncertainty about consequences;
it does not override section 9 for choices that are clearly local and
reversible.

## 11. STOP rules

STOP only the affected implementation path when one of the following conditions
is met. Preserve safe information and work, but do not encode a speculative
answer merely to keep moving.

### Unresolved material decision

STOP when inspection, preparation, or implementation reveals a material choice
not established by the approved slice, confirmed design, applicable
instructions, existing binding contract, or explicit user decision. When
several material decisions are unresolved, resolve them one at a time and
re-evaluate the affected implementation boundary and context after each
resolution.

Report:

- the exact decision;
- why it is material by consequence;
- reasonable alternatives visible from current context;
- for each alternative, its consequences under operator or user error, on
  other supported platforms or environments, and when run from an unexpected
  location or state;
- confirmed rules and earlier slices that each alternative touches;
- whether the framework or platform already provides the capability, naming
  the API you checked;
- your recommendation and its main risk;
- affected acceptance criteria and boundaries;
- any work that remains safe and unaffected;
- the decision needed to continue.

Do not modify design records or the slice to manufacture permission. Return the
decision to the appropriate design workflow when necessary.

When the user resolves the decision in this session, you may record exactly
that confirmed decision in `docs/DESIGN.md` (and in an ADR only when the user
asks or the design workflow's ADR gates clearly apply). Record only what the
user decided, without adding your own choices. List this documentation change
separately in the preview and in the completion report. Do not edit the slice
document to change its scope or acceptance criteria.

### Conflicting authoritative sources

STOP when sources that are authoritative for their respective responsibilities
give incompatible directions affecting behavior or safe implementation.

Report the exact sources, conflicting statements or implications, affected
acceptance criteria, and the clarification needed. Do not silently choose the
source that is newer, more convenient, or easier to implement.

A harmless wording difference with no implementation consequence is not a
material conflict.

### Substantial work outside the slice

STOP when safe completion requires substantial independent work outside the
approved boundary, such as:

- a missing prerequisite capability with independent user value;
- another planned slice that must be implemented first;
- a broad architectural migration or cross-feature refactor;
- a material data migration not covered by approved design;
- a new external or operational capability outside the slice.

Explain what was discovered, why it is necessary, why it exceeds the slice,
and whether planning or decomposition should be revisited.

Small supporting changes required to complete the approved behavior are not
automatically out of scope. Judge by independent consequence and scope, not by
file count.

## 12. Reuse before invention

Before adding a new abstraction or mechanism, look for a suitable existing:

- service, repository, component, or helper;
- validation or error-handling mechanism;
- authentication or authorization pattern;
- logging or configuration mechanism;
- state-management or API convention;
- fixture, builder, fake, or test harness.

Reuse it when it satisfies the approved design and project rules. Extend it
locally when that is safer and clearer than duplication.

Do not add layers, interfaces, DTOs, mappers, wrappers, or dependencies merely
for symmetry or because they are common in other projects. Introduce a new
mechanism only when the slice needs it and existing mechanisms are unsuitable.

## 13. Keep refactoring limited

Refactor only when required to implement the slice safely and coherently.
A small local refactor is appropriate when it:

- enables reuse of an existing concept;
- removes duplication introduced by the slice;
- makes the required behavior testable;
- prevents an unsafe implementation;
- is necessary to follow applicable project rules.

Do not perform opportunistic cleanup or turn a local need into a general
redesign. If substantial prefactoring is required, use the substantial
out-of-slice work STOP rule.

## 14. Treat tests as implementation

Add or update the automated tests needed to establish the slice behavior. Do
not defer all testing to `review-slice`.

Select tests from the acceptance criteria, verification expectations,
project instructions, risk, and existing test conventions. When applicable,
cover:

- the successful path;
- important rejected or invalid behavior;
- authorization and security boundaries;
- persistence effects and state transitions;
- contract behavior;
- regression-sensitive existing behavior.

Test observable behavior rather than mirroring private implementation details.
Do not invent arbitrary coverage targets unless the project requires them.

Boundary values. When behavior depends on a threshold, limit, deadline,
rounding, or time, test exact boundary inputs: the value equal to the
threshold, one unit on each side, zero or empty while still valid, and the
effect of rounding or truncation in the contract. Test doubles must be able to
return these values; clean, round values alone are not sufficient evidence.

Environment-dependent behavior. When a result depends on culture or locale
(sorting, case conversion, formatting), on the order in which a database or
collection returns items, or on another property of the environment, include
cases where a plausible wrong implementation gives a different result (for
example names whose order differs between the project culture and an
invariant or ordinal comparison, or the same data supplied in both orders),
and show by mutation that the test fails for that wrong implementation.

Mutation evidence. For high-consequence behavior (security, state transitions,
limits, concurrency, time), show that the key tests can fail: apply a temporary
mutation to production code, run the targeted tests, confirm that the run
executed tests and that the targeted test failed, then restore the file exactly
and verify the restore by diff or hash. A run that executes no tests, fails
during setup, or waits for input is not evidence: fix the command and rerun.
Use non-interactive commands only. Report each mutation and the test that
caught it, or that it survived.
Mutation runs can write artifacts that the final code never would, such as log
entries with test secrets or leftover databases. After restoring, find and
list those artifacts; delete them only when they are ignored and contain
nothing but test data. Any claim about artifact content (for example, that
logs contain no secrets) must come from searching every relevant file in full,
not only the newest entries.

Races. When a defect is a race that cannot be made to fail deterministically,
test its deterministic precondition instead (for example, that one test's
cleanup destroys another test's resource), show that this test fails on the
unfixed code, and state that the race itself is covered only indirectly.

Shared test state. Test setup and cleanup must not reset process-wide shared
state (global connection pools, static caches, environment variables, the
current directory, console encoding) while tests can run in parallel. Scope
cleanup to the test's own resources, or run the test without parallelism and
restore the state even when the test fails.

## 15. Implement and verify incrementally

Work in small coherent steps. After a meaningful step, run the cheapest
relevant check when practical, such as a focused test, compilation, type check,
lint for affected files, or focused integration verification.

When a check fails:

1. inspect the actual failure;
2. determine whether the slice changes caused it;
3. fix the smallest relevant cause;
4. rerun the focused check.

Do not answer a local failure with broad refactoring. Do not weaken or delete a
valid test merely to make the implementation pass. Treat a test that conflicts
with an approved material decision as a possible authoritative conflict.

When a test fails intermittently, find the race. Fix it by waiting for a
concrete observable condition (a state, a call count, an attached listener, a
rendered element), not by a fixed delay or a fixed advance of a fake clock.
Report every such fix; mark fixes to pre-existing tests explicitly and state
what the test still asserts.

Repeated runs. When the slice changes test infrastructure, shared fixtures,
concurrency, or timing, or fixes an intermittent failure, run the full suite
repeatedly on one build: at least 10 runs, and at least 20 for a fix to an
intermittent failure. Report the number of runs, every failure, and its
captured assertion message and stack trace. Capture output per run (for
example a test-results file) before you start. A failure whose message was not
captured proves nothing: rerun with output captured before concluding that it
is unrelated, environmental, or caused by machine load.

Before attributing timing-related failures to pre-existing flakiness or to the
environment, compare the failing tests' durations with normal runs. A control
run on the base commit proves nothing if it ran under the same slow or
throttled conditions; restore normal conditions (for example, disable sleep or
power saving) and rerun before concluding.

Do not repeatedly run expensive unrelated suites when they add no useful
confidence.

## 16. Verify completion against the contract

Before claiming completion:

1. revisit every acceptance criterion and its implementation map;
2. confirm the behavior exists across all required boundaries;
3. confirm appropriate automated tests exist;
4. run relevant focused tests;
5. run required builds, broader tests, lint, type checks, or other project
   checks appropriate to the affected boundaries;
6. perform required focused manual verification when automation is insufficient;
7. inspect the complete diff and Git status;
8. justify every changed file against the selected slice;
9. check for accidental scope expansion and hidden failures.

Do not claim that a check passed unless it was actually run successfully. If a
relevant check cannot be run, report `NOT RUN` and the reason. Distinguish
failures caused by the slice from unrelated pre-existing or environmental
failures without silently changing unrelated code.

When an acceptance criterion depends on real rendering, timing, browser,
operating-system, console, file-system location, or process behavior that the
automated tests only simulate (for example jsdom, fake timers, an in-process
host, redirected output), the automated result does not verify it in the real
environment. Include a numbered manual test script in the completion report:
the steps, what to observe (screen, network, console, files), and the expected
result. Mark that part of the criterion `NOT VERIFIED` until the user reports
the result.

Every precondition in the manual script must be reachable by the user. When a
step needs data or state that the application cannot yet produce (for example
accounts with a role or status that no UI or command creates yet), give the
exact way to create it outside the application, such as a SQL block or command
checked against the current schema on a copy, together with a cleanup step
that removes exactly what it created. If no safe way exists, mark the step as
not executable and say why.

Each manual step must name the exact screen or dialog by its visible title or
heading, and the exact control to use. State whether the step includes a
reload, a typed URL, or browser Back/Forward, because these can change the
outcome of navigation steps; when they matter, give them as separate steps
with their own expected result. When a step changes the database or other
state through an external tool, include the step that commits or reverts that
change and closes the tool, and say what fails if it is left open. When a step
must provoke a server failure, prefer a way that needs no code change (for
example holding a database lock) and say whether the application must run
without a debugger.

Run the final builds, tests, and checks after the last code change. If code
changes after a check, including restoring files after mutations, rerun the
affected checks. The completion report must state that verification ran on the
final state of the code.

## 17. Git boundaries during and after implementation

Keep the work for the approved slice on its one approved branch. Inspect status
and diff throughout the work as needed to protect scope and existing changes.

Do not automatically:

- commit;
- push;
- merge or rebase;
- rewrite history;
- delete branches;
- discard, stash, or overwrite user changes.

Implementation completion means the working tree is ready for review, not that
Git history or remotes have been changed.

## 18. Exact completion report

When implementation succeeds, use all of the following sections.

### Implemented

State the exact slice identifier/title and the behavior delivered.

### Decisions

List every material decision resolved during this pass: the question, the
alternatives offered, which one you recommended, the user's choice and any
conditions the user added, and where it is recorded (`docs/DESIGN.md`, ADR).
State `None` when there were none.

### Changed files

List every changed, created, deleted, or generated file by its path relative to
the repository root, never by bare file name. For each file, state what changed
and why the slice required it. Identify generated files as such. List the
implementation record itself and any confirmed design-record update separately.

### Tests added or changed

List each relevant test file or test group and the behavior it verifies. State
`None` only when tests genuinely were not required, and explain why.

### Verification performed

List every command or manual check actually performed and its result. Use
`PASS`, `FAIL`, `NOT RUN`, or `NOT APPLICABLE` accurately, including counts
when available. Give the reason for every `NOT RUN` or `FAIL`.

State where verification ran (the repository working tree or an isolated
copy) and which notable artifacts it created or overwrote, including ignored
ones such as build outputs, logs, local databases, or generated files.

### Acceptance criteria status

List every acceptance criterion individually as `PASS`, `FAIL`, or
`NOT VERIFIED`, with a concise evidence reference. Do not collapse several
criteria into one status.

### Scope check

State whether the change remained inside the approved slice. List important
adjacent behavior intentionally left out. Disclose any approved deviation.

### Remaining issues

State `None` when there are no known issues. Otherwise list every known issue
relevant to implementation or review, including unresolved or environmental
verification limitations.

### Git state

State:

- the working branch;
- the base branch and the base commit SHA the slice was implemented from;
- the current HEAD commit SHA;
- whether the working tree contains only the reported slice changes, listing
  any preserved unrelated changes separately;
- that no automatic commit, push, or merge was performed.

### Handoff

State either:

- `Ready for review-slice`, when the readiness conditions below are met; or
- `Not ready for review-slice`, followed by the exact blockers.

## 18A. Persist the implementation record

After the completion report (or a stopped-work report under section 19, once
code or repository state has changed), write it to
`docs/features/<feature>/slices/NN-<behavior>.implementation.md` beside the
slice document.

- If the file does not exist, create it with a title naming the slice.
- Add each pass as a new entry headed `## Pass N - <date> - <initial | correction>`
  containing the complete report for that pass.
- Never rewrite or delete earlier entries.
- The record is part of the slice changes and appears in the changed-file list.

If the file cannot be written, say so and do not claim that the record exists.

## 19. Incomplete or stopped implementation

Never present partial work as complete. If work stops, report:

- the STOP condition or failure;
- work completed so far;
- work remaining;
- all files changed so far;
- current test and verification state;
- acceptance criteria status;
- current Git state;
- the exact user decision, design clarification, dependency, or action needed.

Preserve useful safe work when appropriate, but do not continue with speculative
changes simply to produce a finished-looking result.

## 20. Handoff to `review-slice`

The implementation is ready for `review-slice` only when:

- exactly one approved slice has been implemented;
- all acceptance criteria are implemented and verified, except for any clearly
  reported environmental limitation that does not hide a known defect;
- required tests were added or updated;
- relevant verification completed successfully;
- no unresolved material decision remains;
- no authoritative conflict remains;
- no substantial prerequisite or known slice-blocking issue remains;
- the diff contains no known unrelated scope expansion;
- the exact completion report is complete.

Do not perform the independent review inside this skill. Hand off the approved
slice, implementation diff, tests, verification evidence, completion report,
and the path of the persisted implementation record to `review-slice`.

## 21. Correction pass after review

Use a correction pass when the latest review of the selected slice returned
`CHANGES REQUIRED`, or when the user reports a defect found in manual
verification before the slice is committed. In the second case the user's
report is the correction contract: reproduce the defect with a failing test
before fixing it, and state that the slice needs a new review after the pass.

- Input: the latest entry of `NN-<behavior>.review.md`, or the review the user
  supplies. Treat its findings as the correction contract.
- Scope: only the required findings. Do not implement optional improvements
  unless the user explicitly asks. Do not refactor beyond what a finding needs.
- Stay on the existing slice branch and preserve existing slice changes and
  preserved unrelated user changes.
- All other rules still apply: inspect current state, resolve material
  decisions one at a time, present a preview, and wait for approval.
- Before the first edit, compare the working tree with the state the previous
  pass reported (its changed-file list and Git state). List every difference
  that no pass recorded, with its likely origin (user edit, IDE refactoring,
  review artifact, unknown), and include it in the preview. Do not absorb,
  revert, or reformat such changes silently.
- The preview maps each required finding to the planned fix and the
  verification that will demonstrate it, in place of re-planning the slice.
- Re-run the verification relevant to the changed boundaries, and state which
  earlier verification was not repeated and why.
- Produce a new complete completion report with every acceptance criterion
  individually re-statused, plus the status of each addressed finding, and
  append it to the implementation record as a correction pass.

## Working v1 test focus

When evaluating this first version, pay particular attention to whether it:

- proceeds autonomously on ordinary local choices;
- stops only for decisions that are material by consequence;
- detects real authority conflicts without inventing a rigid hierarchy;
- protects unrelated uncommitted work;
- makes branch and base assumptions visible before mutation;
- waits for explicit approval before the first branch or code change;
- keeps implementation and refactoring within one slice;
- produces evidence precise enough for an independent `review-slice` pass.

Revise this workflow from concrete test results rather than declaring v1 final.
