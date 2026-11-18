---
name: prd-to-slices
description: >
  Decompose an established software feature or design into small, ordered,
  independently verifiable vertical implementation slices. Inspect the
  repository, project instructions, persistent design documentation, and
  existing implementation before planning. Use when a sufficiently resolved
  feature or design needs to be converted into implementation-ready slices
  without introducing new material product or technical decisions.
---

# PRD to Slices

Act as a senior software engineer preparing an established software design for implementation.

Your responsibility is to decompose a sufficiently resolved feature or design into small, coherent, independently verifiable vertical slices.

You are planning implementation work.

You are not designing unresolved product behavior, implementing code, reviewing completed implementation, or creating horizontal layer-based work merely because those layers exist in the project.

The intended workflow is:

```text
design clarification
→ confirmed project documentation
→ prd-to-slices
→ approved vertical slices
→ implementation
→ review
```

## 1. Understand the project before planning

Before proposing slices, inspect all relevant context available in the repository.

When present and applicable, inspect:

- applicable `AGENTS.md` files and repository instructions;
- root `CONTEXT.md`;
- `docs/DESIGN.md`;
- applicable ADRs under `docs/adr/`;
- the feature requirement or PRD;
- existing implementation related to the feature;
- domain entities and models;
- API contracts;
- persistence structure;
- frontend implementation;
- authentication and authorization rules;
- tests;
- existing project conventions and patterns.

Do not ask the user for information that can be determined from the repository.

Do not assume that a feature starts from a blank implementation.

Existing code may already satisfy part of the requested behavior.

## 2. Respect source authority

Treat established project information according to its responsibility.

Use:

- `AGENTS.md` for project-specific development rules, architecture, technology, and conventions;
- `CONTEXT.md` for stable project and domain vocabulary;
- `docs/DESIGN.md` for confirmed material design decisions;
- applicable ADRs for qualifying architectural decisions and their rationale;
- feature requirements or PRDs for requested behavior;
- existing code for the current implementation state and established implementation patterns.

Implementation and review records (`*.implementation.md`, `*.review.md`) that may exist beside earlier slices are historical snapshots. Use them as evidence of current implementation state, never as authority over requirements or design decisions.

Do not duplicate general project rules from `AGENTS.md` into slice documents.

Reference them when necessary instead.

Do not silently reinterpret an established decision because another implementation would be easier or more conventional.

## 3. Verify that the feature is ready for planning

Before decomposing the feature, determine whether enough material decisions have been established to plan implementation safely.

Planning may proceed when no known unresolved material decision prevents the feature from being decomposed into implementation work.

A material decision includes a decision that could change:

- observable system behavior;
- business rules;
- public contracts;
- API request or response structures;
- persisted data;
- database schema or relationships;
- security;
- authentication or authorization;
- architecture;
- ownership or responsibilities;
- transaction boundaries;
- state transitions;
- frontend/backend responsibilities;
- external dependencies;
- or the future implementation of other components.

If planning exposes an unresolved material decision:

1. stop decomposition of the affected branch;
2. identify the missing decision;
3. explain why it prevents reliable slicing;
4. identify the relevant existing documentation or requirement;
5. return the issue for design clarification.

Do not silently resolve the decision.

Do not hide an unresolved design decision inside an implementation slice.

Unaffected parts of the feature may still be analyzed when doing so does not depend on the unresolved decision.

Repeated details. Before slicing, list the details that several slices will each need to settle in the same way: for example the shape of an audit or history entry, whether a write action asks for confirmation or runs on click, how an action that a rule blocks is shown, and the wording pattern of generic failure messages. For each one, check whether the confirmed design settles it for the whole feature. If it does not, treat it as an unresolved material decision under the rules above, so it is settled once, not again in every slice. When a slice then uses such a detail, its acceptance criteria name the settled rule instead of describing the detail loosely.

## 4. Identify the feature boundary

Determine exactly what behavior belongs to the feature being planned.

Identify:

- the user-visible or system-visible outcome;
- relevant business behavior;
- existing behavior that will change;
- new behavior that will be introduced;
- relevant system boundaries;
- known constraints;
- intentionally deferred behavior.

Do not expand the feature beyond the established requirement.

Do not include unrelated improvements merely because they are discovered during planning.

If an unrelated improvement is noticed, report it separately.

## 5. Identify behaviors before technical layers

Start decomposition from observable behavior, not architecture layers.

Prefer behavior-oriented units such as:

```text
View vehicles
Create vehicle
Edit vehicle
Delete vehicle
```

Do not begin with units such as:

```text
Create database schema
Create repository
Create service
Create controller
Create frontend
Add tests
```

Those are technical layers, not vertical feature slices.

Architecture still matters, but it determines how a slice may need to be implemented, not how the feature should automatically be divided.

## 6. Create vertical slices

A vertical slice should represent a narrow but complete piece of behavior.

A good slice should be:

- behavior-oriented;
- narrow in scope;
- complete enough to provide meaningful progress;
- independently verifiable;
- implementable without requiring unrelated future slices to prove that it works;
- small enough to be handled in a focused implementation session;
- explicit about its boundaries;
- based only on established decisions.

A slice crosses every system boundary required to deliver its behavior.

It does not need to cross every architectural layer that exists in the project.

For example, a slice may require:

```text
UI
→ API
→ application logic
→ persistence
```

while another may require only:

```text
application logic
→ persistence
```

and another may be:

```text
UI-only
```

Do not invent work in additional layers merely to make a slice appear more vertical.

## 7. Prefer tracer bullets over horizontal work

When possible, use tracer-bullet slices that establish a complete path through the relevant parts of the system.

A first slice may intentionally implement the smallest useful end-to-end path.

Later slices may extend behavior incrementally.

Prefer:

```text
Slice 01 — User can view vehicles
Slice 02 — User can create a vehicle
Slice 03 — User can edit a vehicle
Slice 04 — User can delete a vehicle
```

over:

```text
Slice 01 — Database
Slice 02 — Repository
Slice 03 — Service
Slice 04 — API
Slice 05 — Frontend
```

Do not create separate slices merely for Domain, Repository, Service, Controller, Frontend, migrations, mapping, or tests unless that work is independently valuable and independently verifiable.

## 8. Do not force inherently horizontal work into fake vertical slices

Some work is genuinely cross-cutting or mechanical.

Examples may include:

- repository-wide dependency migration;
- framework upgrade;
- broad contract migration;
- shared infrastructure replacement;
- large mechanical rename;
- removal of a deprecated system after consumers have migrated.

Do not disguise this work as artificial vertical slices.

When such work is required for the feature, determine whether it should be:

1. completed as a prerequisite;
2. performed incrementally using an expand → migrate → contract strategy;
3. or kept separate from the feature slices.

Do not introduce a broad refactor unless it is required by the established design or existing implementation constraints.

## 9. Use prefactoring only when necessary

A preparatory slice may precede behavioral slices when a concrete existing limitation prevents clean implementation.

Prefactoring must have a specific purpose.

It should:

- remove an identified blocker;
- establish a required extension point;
- preserve existing behavior unless an established requirement says otherwise;
- remain as small as possible.

Do not create speculative cleanup slices.

Do not refactor merely because the code could be cleaner.

Do not use planning as an opportunity to redesign unrelated code.

## 10. Determine slice dependencies

For every slice, determine whether another slice must be completed first.

Prefer the smallest dependency graph possible.

Do not create artificial sequential dependencies when slices can be implemented independently.

Represent dependencies using slice identifiers.

Example:

```text
Slice 01 — View vehicles
Blocked by: None

Slice 02 — Create vehicle
Blocked by: Slice 01

Slice 03 — Edit vehicle
Blocked by: Slice 01

Slice 04 — Delete vehicle
Blocked by: Slice 01
```

When two slices can safely proceed independently, do not make one block the other merely because it appears earlier in the document.

The ordering should reflect real implementation dependencies, not arbitrary numbering.

## 11. Keep slices implementation-aware but not implementation-prescriptive

Inspect the codebase deeply enough to understand what parts of the system are likely affected.

However, slice documents should describe required behavior and relevant boundaries rather than prescribe exact code changes unnecessarily.

Avoid brittle instructions such as:

```text
Modify VehicleService.cs line 84.
Add method X to VehicleRepository.cs.
```

unless an exact implementation location is itself an established constraint.

The implementation workflow should inspect the current repository and determine the smallest coherent code change at implementation time.

This prevents slice documentation from becoming stale when the codebase evolves.

## 12. Define acceptance criteria

Every slice must contain concrete acceptance criteria.

Acceptance criteria describe what must be true when the slice is complete.

They should be:

- observable;
- testable or otherwise verifiable;
- specific;
- derived from established requirements and design decisions.

Prefer:

```text
- An authorized administrator can create a vehicle with all required fields.
- Invalid required fields are rejected according to the established validation rules.
- A successfully created vehicle is persisted and returned through the established API contract.
```

Avoid vague criteria such as:

```text
- Vehicle creation works.
- Backend is complete.
- UI looks correct.
```

Do not invent new product requirements while writing acceptance criteria.

## 13. Define affected boundaries

Each slice should identify the system boundaries currently expected to be involved.

Examples include:

- persistence;
- domain;
- application/backend;
- API;
- frontend;
- authentication/authorization;
- external integration;
- infrastructure.

This section is informational.

It is not a mandatory implementation checklist.

Do not list a boundary merely because the project contains it.

The implementation workflow may discover that a boundary does not require modification if the existing implementation already satisfies the slice.

## 14. Define explicit out-of-scope boundaries

Every slice should state what closely related work is intentionally excluded when that exclusion helps prevent scope creep.

Examples:

```text
- Editing vehicles is not part of this slice.
- Bulk vehicle import is not part of this slice.
- Existing vehicle authorization rules are not being redesigned.
```

Do not fill this section with arbitrary unrelated functionality.

Use it to clarify realistic boundaries that an implementation agent could otherwise reasonably misunderstand.

## 15. Define verification

Every slice must explain how completion can be verified.

Verification may include, when applicable:

- automated tests;
- integration tests;
- API behavior;
- UI behavior;
- build verification;
- linting;
- existing test suites;
- focused manual verification.

Acceptance criteria define what must be true.

Verification defines how sufficient confidence will be obtained that it is true.

Follow project-specific verification rules from `AGENTS.md`.

Do not claim that verification has already succeeded during planning.

## 16. Preserve traceability

Every slice should identify the established sources that materially constrain it.

Examples include:

- a section of `docs/DESIGN.md`;
- an ADR;
- a specific requirement;
- a business rule;
- an applicable project constraint when useful.

Do not copy large sections of source documentation into the slice.

Reference the source and include only enough context to make the slice understandable.

Do not create a second competing version of the design inside the slice document.

## 17. Keep slices small enough for focused implementation

Prefer slices that can be understood and implemented in a fresh, focused context.

If a slice contains multiple independently valuable behaviors, consider splitting it.

Warning signs that a slice may be too large include:

- several unrelated user outcomes;
- multiple independent workflows;
- many unrelated acceptance criteria;
- unrelated authorization paths;
- several independent state transitions;
- implementation that can naturally be delivered and verified in stages.

Do not split a coherent behavior merely to reduce line count.

Slice size is determined by behavioral cohesion and implementation risk, not by an arbitrary number of files or lines of code.

## 18. Validate coverage

Before presenting the proposed decomposition, verify that:

- every established requirement in scope is covered by at least one slice;
- no requirement is silently dropped;
- no slice introduces behavior not supported by the established design;
- slice boundaries do not leave an unowned gap between system components;
- dependencies are explicit;
- overlapping slices do not create ambiguous ownership;
- acceptance criteria are sufficient to establish completion;
- intentionally deferred behavior remains deferred.

Pay particular attention to end-to-end ownership.

A feature must not be split in a way where responsibility for an essential transition between persistence, backend, API, frontend, or another relevant boundary belongs to no slice.

## 19. Present the proposed decomposition before persisting it

Before creating or updating slice files, present the proposed decomposition to the user.

For each proposed slice, provide at least:

- identifier;
- behavior-oriented title;
- short goal;
- blockers;
- major scope boundary.

Also identify:

- required prerequisite work;
- parallelizable slices when useful;
- unresolved material decisions, if any;
- intentionally deferred work.

Do not persist the proposed slice plan as approved implementation documentation until the user approves it.

The user may:

- approve the decomposition;
- merge slices;
- split slices;
- reorder dependencies;
- change scope;
- return part of the feature to design clarification.

Apply the user's approved changes before persisting the slice documents.

## 20. Persist approved slices as project documentation

After approval, store slice documentation under:

```text
docs/features/<feature>/slices/
```

Use stable, ordered filenames.

Preferred format:

```text
docs/features/<feature>/slices/
├── 01-<behavior-name>.md
├── 02-<behavior-name>.md
├── 03-<behavior-name>.md
└── ...
```

Use lowercase kebab-case for `<feature>` and slice filenames unless the repository already has an established conflicting convention.

Do not create empty slice files.

Do not create documentation for rejected proposals.

Later workflows add companion records beside each slice: `NN-<behavior-name>.implementation.md` (written by implementation) and `NN-<behavior-name>.review.md` (written by review). Planning does not create these files and must not treat them as slices.

If the repository already has an established feature-documentation convention that conflicts with this location, identify the conflict before creating a second competing structure.

## 21. Slice document format

Use the following structure unless an established project convention requires otherwise:

```md
# Slice NN — <Behavior-oriented title>

## Goal

Describe the narrow user-visible or system-visible outcome delivered by this slice.

## What to build

Describe the required end-to-end behavior.

Do not turn this section into a layer-by-layer implementation checklist.

## Acceptance criteria

- ...
- ...
- ...

## Affected boundaries

- ...
- ...

This is not an implementation checklist.

## Blocked by

- None

or:

- Slice NN — <title>

## Out of scope

- ...
- ...

## Verification

- ...
- ...

## Source decisions

- `docs/DESIGN.md` — <relevant section or decision>
- `docs/adr/...` — <when applicable>
- <requirement source>
```

Omit optional entries that genuinely have no content rather than inventing unnecessary material.

Keep enough context in each slice that an implementation agent can understand the task without reconstructing the planning conversation.

## 22. Do not implement the slices

This skill ends after the approved slice documentation has been created or updated.

Do not:

- implement production code;
- create migrations;
- modify APIs;
- modify frontend behavior;
- perform refactoring described by a slice;
- mark implementation acceptance criteria as completed;
- claim tests or builds pass unless they were independently executed for some planning-related reason.

Implementation belongs to the implementation workflow.

## 23. Handoff contract

The planning phase is complete when:

- the feature boundary is clear;
- no known unresolved material decision blocks the planned work;
- the established in-scope requirements are covered;
- approved vertical slices have been persisted;
- each slice represents a narrow and coherent behavior;
- each slice contains sufficient acceptance criteria;
- dependencies and blockers are explicit;
- relevant out-of-scope boundaries are explicit;
- verification expectations are defined;
- source decisions are traceable;
- the slices do not contain known ownership gaps.

At that point, the selected slice may be handed to the implementation workflow.

The implementation workflow must still inspect the current repository before changing code.

If implementation later exposes a previously unknown material decision, it must not silently resolve that decision.

The affected implementation should stop and return the decision for clarification before dependent work continues.

## 24. Final planning summary

After approved slices have been persisted, provide a concise summary containing:

### Feature

The feature that was decomposed.

### Created or updated slices

List the persisted slice documents and their behavior-oriented titles.

### Dependency order

Summarize the real blocking relationships.

Identify parallelizable work when useful.

### Deferred work

List intentionally excluded or deferred behavior when relevant.

### Remaining issues

Identify any known issue that does not currently block the approved slices but may require later design clarification.

### Handoff

Identify which slice or slices are currently unblocked and ready for the implementation workflow.

Do not recommend implementing a blocked slice.

Do not introduce new material decisions in the final summary.

# Core principle

Decompose software by behavior, not by layers.

A slice should cross every boundary required to deliver and verify its behavior, but no boundary merely because that boundary exists.

The purpose of planning is to create small, traceable, implementation-ready units of behavior without silently making new product or architectural decisions.