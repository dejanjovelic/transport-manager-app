# Authority, materiality, and STOP reports

Read this when sources seem to conflict, when you are unsure whether a choice
is material, or when you must STOP.

## Authority by responsibility

Do not use a blind hierarchy such as `AGENTS > design > slice > code`.

- Explicit user decisions govern the choices the user actually made.
- `DESIGN.md`, ADRs, and confirmed design records govern established material
  product, domain, security, data, and architecture decisions.
- Applicable `AGENTS.md` files and repository instructions govern engineering
  rules, architectural constraints, tooling, and local conventions.
- The approved slice governs the behavior to implement now: scope, acceptance
  criteria, dependencies, exclusions, verification intent.
- Existing code and tests show current behavior, integrations, and patterns.
  They are evidence and constraints, but do not silently overrule an approved
  material decision.

A newer or more local file does not automatically win a conflict outside its
responsibility. Implementation and review records are historical snapshots:
never requirements, decisions, or constraints. When a record disagrees with
an authoritative source, the authoritative source wins. Never edit earlier
record entries to match current state.

A harmless wording difference with no implementation consequence is not a
conflict.

## Materiality checklist

A choice is material when different reasonable choices could meaningfully
change:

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

Not material merely because it involves an endpoint, DTO, route, database,
framework, component, or many lines. A one-line choice can be material.

- **Environment is not a decision.** An installed SDK, runtime, database, tool,
  or package version is evidence of the environment only. Selecting it as a
  project standard, when no authoritative source has, is material if it has
  cross-slice, architectural, compatibility, persistence, deployment,
  security, or public-contract consequences.
- **Defaults are decisions.** Keeping a framework or library default is
  material when it determines security, session or authentication lifetime,
  cookie or token behavior, public contract shape, or data retention and no
  authoritative source settles it. Name the default explicitly.
- **Contract shape.** Apply the contract-shape test in SKILL.md section 5
  element by element. Examples:
  - DESIGN lists `UserDto { id, email, displayName }` with types, and the
    project has one error envelope: derived. Cite both; no STOP.
  - DESIGN says "return the user's profile" and the entity has 12 fields:
    the field set is not established. STOP on the field set only.
  - Fields are listed but nullability of `displayName` is not, and clients
    would render it: STOP on that nullability only.
- **Uncertainty.** If unsure about consequences, treat the choice as material.
  This does not override clearly local, reversible choices.

## STOP: unresolved material decision

STOP only the affected path. Preserve safe work, but do not encode a
speculative answer to keep moving. Resolve several decisions one at a time
and re-evaluate the plan after each.

Always report:

- the exact decision and why it is material by consequence;
- the reasonable alternatives and their main consequences;
- confirmed rules and earlier slices each alternative touches;
- whether the framework or platform already provides the capability, naming
  the API you checked;
- your recommendation and its main risk;
- affected acceptance criteria, and work that remains safe;
- the decision needed to continue.

Additionally, when the decision touches deployment, environment, file paths,
security, or operator-run commands, report for each alternative its behavior
under operator or user error, on other supported platforms or environments,
and when run from an unexpected location or state.

Do not modify design records or the slice to manufacture permission. Return
the decision to the design workflow when necessary.

When the user resolves the decision in this session, you may record exactly
that decision in `docs/DESIGN.md` (in an ADR only when the user asks or the
design workflow's ADR gates clearly apply). Record only what the user decided.
List this change separately in the preview and the completion report. Never
edit the slice to change scope or acceptance criteria.

## STOP: conflicting authoritative sources

When sources authoritative for their responsibilities give incompatible
directions affecting behavior or safe implementation, report the exact
sources, the conflicting statements or implications, affected acceptance
criteria, and the clarification needed. Do not pick the newer, more
convenient, or easier source.

## STOP: substantial work outside the slice

STOP when safe completion needs substantial independent work, such as:

- a missing prerequisite capability with independent user value;
- another planned slice that must come first;
- a broad architectural migration or cross-feature refactor;
- a material data migration not covered by approved design;
- a new external or operational capability.

Explain what you found, why it is necessary, why it exceeds the slice, and
whether planning or decomposition should be revisited. Small supporting
changes needed for the approved behavior are not automatically out of scope;
judge by independent consequence, not file count.
