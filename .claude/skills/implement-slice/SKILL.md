---
name: implement-slice
description: Implement exactly one approved vertical slice with its tests and verification, after an implementation preview and explicit user approval; also runs a correction pass when the slice's latest review returned CHANGES REQUIRED. Do not use to design features, decompose work, or implement several slices together.
---

# Implement Slice

Implement exactly one approved vertical slice as the smallest coherent change
that satisfies its acceptance criteria, then hand it to `review-slice`.

## Reference files: read only when the trigger applies

Do not load these preemptively. Each one is needed only in the situation named.

| File | Read when |
|---|---|
| `references/authority-and-materiality.md` | sources seem to conflict, you are unsure whether a choice is material, or you must STOP for a decision, a conflict, or out-of-slice work |
| `references/testing-rigor.md` | the slice touches security or authorization, limits, deadlines, rounding, time, concurrency, non-trivial lifecycle rules, an order of steps, an all-or-nothing write or rollback, test infrastructure or shared fixtures, or behavior that depends on culture or locale or on an order the environment decides; or a test fails intermittently |
| `references/correction-pass.md` | the latest review of the slice says `CHANGES REQUIRED`, the user reports a defect found in manual verification, or the user asks for further changes before the slice is committed (for example approved optional review findings) |
| `references/completion-report.md` | implementation is finished, or work stops after code or repository state has changed |

## Boundary

This skill owns how to implement one approved slice. It does not redefine
product behavior, redesign the feature, change the slice decomposition,
implement several slices together, silently resolve material decisions, or
perform the independent review.

```text
confirmed design -> approved slices -> implement-slice -> review-slice
```

## Invariants

- Exactly one explicitly selected, approved slice, on exactly one Git branch.
- The slice's acceptance criteria are the implementation contract.
- Implement the narrowest complete behavior, not isolated technical layers.
- Decide ordinary, local, reversible choices yourself; STOP for material ones.
- No change to code or repository state before the user approves the preview.
- Never commit, push, merge, rebase, rewrite history, delete branches, stash,
  or discard changes unless the user separately and explicitly asks.
- Never claim a check passed unless it actually ran successfully.

## 1. Select exactly one approved slice

Slices live at `docs/features/<feature>/slices/NN-<behavior>.md` unless the
repository has an established conflicting convention. Files ending in
`.implementation.md` or `.review.md` are workflow records, never slices.

- Several slices named, an unapproved slice, or an ambiguous target: ask the
  user to identify or approve exactly one. Do not choose or combine silently.
- Confirm the slice is not blocked and its dependencies are satisfied. A
  blocking slice is satisfied when its latest `.review.md` entry ends with
  `ACCEPT` or the user confirms it was accepted; otherwise ask.
- Latest review of the selected slice is `CHANGES REQUIRED`, or the user asks
  for further changes before the slice is committed (for example approved
  optional findings after `ACCEPT`): run a correction pass
  (`references/correction-pass.md`) instead of a full implementation.

A slice may cross domain, persistence, service, API, UI, and test layers. That
does not make it several slices; do not split it into layer-only deliverables.

## 2. Load authoritative context

Inspect what the slice needs, not the whole repository: applicable
`AGENTS.md` files, the slice document, design documents and ADRs it
references, other confirmed decisions, code and tests in the affected
boundaries, and nearby reusable patterns. Understand responsibilities, state
ownership, contracts, error handling, security, logging, configuration, and
test conventions before planning. Do not invent a local architecture.

Authority is by responsibility, not by a fixed hierarchy:

- explicit user decisions govern the choices the user actually made;
- `DESIGN.md`, ADRs, and design records govern material design decisions;
- `AGENTS.md` and repository instructions govern engineering rules and tooling;
- the slice governs scope, acceptance criteria, dependencies, exclusions;
- code and tests are evidence and constraints, not silent overrides.

`*.implementation.md` and `*.review.md` records are history, never authority.
Never edit their earlier entries.

If authoritative sources conflict in a way that affects behavior or safe
implementation, STOP (see `references/authority-and-materiality.md`).

## 3. Map acceptance criteria

Internally, for every acceptance criterion:

```text
criterion -> required behavior -> affected boundary -> code/test change -> verification
```

Also note dependencies, explicit exclusions, behavior that already exists, and
likely regression surfaces. Do not turn this into a new planning document or
invent requirements.

## 4. Inspect Git state

Before any change, check: Git repository present, baseline commit present,
current branch or detached HEAD, working tree and index, relevant local and
remote branches, and the likely base branch. Also check whether the session
started from the repository root; if not, say so in the preview, because
project instructions, local settings, and skills may not have loaded.

- No baseline commit or usable base branch: STOP and ask the user to set it
  up outside this skill. Never run `git init` or create a baseline commit.
- Never assume a base branch name.
- Unrelated uncommitted or staged changes: STOP, list the paths and why they
  look unrelated, and let the user decide.
- Changes that clearly belong to this slice (including its own records):
  preserve them and describe them in the preview. Do not claim ownership of
  changes of uncertain origin.
- Propose a project-conventional branch name. Put any ambiguity about branch,
  base, detached state, or branch reuse into the preview.

## 5. Ordinary vs material decisions

Decide ordinary choices yourself: local names, small private helpers,
internal organization, framework mechanics for an established design, reuse
of project abstractions, test organization, minor behavior-preserving
refactoring. Choose by acceptance criteria, then project rules and design,
then nearby conventions, then simplicity. Several reasonable options is not a
reason to stop.

A choice is material when reasonable alternatives would change: user-visible
behavior or business rules, public or stable contracts, persisted data or
schema, authentication, authorization, privacy or security, architecture or
ownership, transactions or consistency, lifecycle, external dependencies or
operations, compatibility with confirmed future behavior, or slice scope.
Judge by consequence, never by category or size. Also material, unless an
authoritative source already settles it:

- selecting a technology just because it is installed locally;
- keeping a framework default that determines security, session or token
  lifetime, cookies, contract shape, or data retention;
- any element of a public or cross-boundary contract that is not established
  (see the contract-shape test below).

If you are unsure about the consequences, treat the choice as material.

### Contract-shape test

Applies to API requests and responses, events, DTOs exposed to another
component or client, and generated clients. A DTO used only inside one
component is an ordinary choice.

Split the contract into elements: each field (name, type, nullability or
optionality, casing), the error format, and the status codes. For each
element, find its source:

- **Established**: a slice, `DESIGN.md`, ADR, or existing published contract
  names it explicitly, or an existing project convention fixes it without
  choice (for example the established error envelope or JSON casing). Cite
  the file and section.
- **Not established**: anything else, including fields only implied by a
  domain model or entity ("user data", "the user's details"), choosing which
  entity fields to expose, nullability nobody stated, and status codes for new
  error cases.

Every element established: the shape is derived, not decided. List each
element with its citation in the preview's **Evidence**. Any element not
established whose alternatives a consumer could observe: that element is
material. STOP for that element only, and name the derivable elements as
already settled. Exposing a field not named by any source is always material
when it carries personal, security, or internal data.

### No decision bundles

Resolve every material decision and authoritative conflict before the
preview, one at a time: ask the first, wait for the answer, re-evaluate the
plan, then ask the next. Never present a list of open decisions (O1, O2, …)
for approval together, in the preview or anywhere else. If you find yourself
writing such a list, stop and ask only the first one. STOP report contents are
in `references/authority-and-materiality.md`.

## 6. Implementation preview

After context, mapping, and Git inspection, and with no unresolved material
decision or conflict, present a concise preview before the first mutation:

- **Slice**: identifier, title, goal.
- **Acceptance criteria map**: each criterion with planned implementation and
  verification.
- **Approach**: files or responsibilities to change, boundaries crossed,
  mechanisms reused, necessary refactoring.
- **Evidence**: for each claim about current behavior, and each assumption that
  a framework or library mechanism works with the existing types or
  configuration, give the evidence (command, probe, or test and its result) or
  mark it `not yet verified`. If such a mechanism is the core of a criterion,
  run a short probe first.
- **Shared entry paths**: if the change touches start-up, dependency
  registration, or another shared path, list every process that runs it (test
  hosts, build-time tools, migration or code-generation tools) and the
  expected effect, including on existing tests.
- **Tests and verification**: tests to add or change, focused checks, final
  checks, and whether `references/testing-rigor.md` applies, including whether
  repeated runs are required, and why.
- **Git**: current branch and state, proposed branch and base, ambiguities,
  existing slice changes.
- **Scope**: included behavior and important excluded adjacent behavior.
- **Decisions**: `Open material decisions: None` (required; if any are open,
  you are not ready for the preview). Then list decisions the user resolved in
  this session and where you will record them (`docs/DESIGN.md` or an ADR),
  and contract shapes derived under the contract-shape test, or `None`.
- **Behavior choices**: list every user-visible behavior you chose that no
  authoritative source specifies (for example what a mouse click, a tap, or a
  key does). For each, name the common practice in comparable web
  applications or an established pattern (for example the WAI-ARIA Authoring
  Practices), say whether your choice follows it, and if it does not, what
  concrete value the difference adds. Default to the common practice; propose
  a departure only with a concrete reason. Say when you are unsure what the
  common practice is.
  Give the source for each choice separately: the named pattern and the rule
  in it, or the libraries you compared. Never use a blanket statement such as
  "unless noted, each follows <pattern>": when the pattern does not cover a
  choice, say so and give what common libraries do. When libraries differ,
  say so and give the reason for your choice.

End with an explicit request for approval.

## 7. Approval gate

Before explicit approval of the preview, do not create or switch branches,
edit code, generate migrations, install or update dependencies, or format
files. Asking to use this skill is not approval. The gate is never used to
approve unresolved material decisions.

If the user changes the approach, scope, tests, branch, or base, update the
preview and get approval again. After approval: create or switch to the
branch, confirm the Git state, then edit. If Git state changes materially
before execution, pause and report.

Approval belongs to the session where the preview was shown. In a new session
without the approved preview visible, ask for it or present a new preview.

## 8. Implement

Implement all and only the behavior the slice requires, across every boundary
it needs. "Smallest" is not "fewest files"; every changed file must have a
defensible relationship to the slice. Do not implement other slices' criteria
or speculative behavior, rename or reorganize unrelated code, clean unrelated
warnings, or replace working patterns by preference.

Reuse existing services, helpers, validation, error handling, auth patterns,
logging, configuration, state and API conventions, and test fixtures before
inventing new ones. Add layers, interfaces, DTOs, mappers, wrappers, or
dependencies only when the slice needs them.

Refactor only when needed to reuse a concept, remove duplication the slice
introduced, make the behavior testable, prevent an unsafe implementation, or
follow project rules. Substantial prefactoring is out-of-slice work: STOP.

Tests are part of the implementation. Cover, as applicable: the success path,
important rejections, authorization boundaries, persistence and state effects,
contract behavior, and regression-sensitive existing behavior. Test
observable behavior; no arbitrary coverage targets.

Work in small steps and run the cheapest relevant check after each. On a
failure: inspect it, decide whether the slice caused it, fix the smallest
cause, rerun. Never weaken or delete a valid test to pass. A test that
conflicts with an approved decision may be an authoritative conflict.

Keep large command output out of the conversation: redirect build and test
output to a file and read the summary and the failures.

## 9. Verify completion

Before claiming completion:

1. revisit every acceptance criterion against its map and confirm the behavior
   exists across all required boundaries with appropriate tests;
2. run focused tests, then the required builds, broader tests, lint, and type
   checks;
3. inspect the full diff and Git status, justify every changed file, and check
   for scope creep and hidden failures.

Report `NOT RUN` with a reason for any check you could not run. Separate
slice failures from pre-existing or environmental ones without touching
unrelated code.

When a criterion depends on real rendering, timing, browser, OS, console,
file-system location, or process behavior that tests only simulate (jsdom,
fake timers, in-process hosts, redirected output), write a numbered manual
test script and mark that part `NOT VERIFIED` until the user reports back.

Every precondition in the manual script must be reachable by the user. When a
step needs data or state that the application cannot yet produce (for example
accounts with a role or status that no UI or command creates yet), give the
exact way to create it outside the application, such as a SQL block or command
checked against the current schema on a copy. When a step depends on the
environment, such as the window size, zoom, input device, or time zone, give
one exact way to set it with exact values, and confirm by measuring or
computing that the step's condition is reachable with that setting and the
current data. If no safe way exists, mark the step as not executable and say
why.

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

When the script changes data, start it by backing up the database and end it
by restoring that backup, instead of deleting the created data afterwards.
Give the exact backup and restore steps for this project's database, and say
when the application must be stopped.

Write one action per step, with its expected result on its own line below it.
Derive each expected result from the design and the code by walking through
the steps in order, with the state the earlier steps leave behind (session,
focus, counters, limits) and anything the application does on its own between
steps (for example a check when the window regains focus). Before a step that
depends on a limit or a count, add a step that checks it. When the script can
take longer than a session lasts, say which session profile to use and start
each part with a fresh sign-in.

Run final checks after the last code change. Any later change, including
restoring files, means rerunning the affected checks.

## 10. Report and hand off

Read `references/completion-report.md`, write the implementation record, and
hand off to `review-slice`. Never present partial work as complete; if work
stops, use the stopped-work report from the same file.
