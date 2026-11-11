# Completion report and implementation record

Read this when implementation is finished, or when work stops after code or
repository state has changed.

## Where the report goes

Write the full report once, to
`docs/features/<feature>/slices/NN-<behavior>.implementation.md` beside the
slice document:

- If the file does not exist, create it with a title naming the slice.
- Append each pass as a new entry headed
  `## Pass N - <date> - <initial | correction>`.
- Never rewrite or delete earlier entries.
- The record is part of the slice changes and appears in the changed-file list.
- If the file cannot be written, say so and do not claim the record exists.

In the conversation, do not repeat the full report. Give a short summary:
the slice, acceptance criteria status (one line each), any `FAIL`,
`NOT RUN`, or `NOT VERIFIED` items with reasons, any manual test script the
user must run, the handoff line, and the record path.

## Full report sections (completed implementation)

### Implemented
Exact slice identifier and title, and the behavior delivered.

### Decisions
Every material decision resolved during this pass: the question, the
alternatives offered, your recommendation, the user's choice and conditions,
and where it is recorded (`docs/DESIGN.md`, ADR). `None` if none.

### Changed files
Every changed, created, deleted, or generated file by path relative to the
repository root, never a bare file name. For each: what changed and why the
slice required it. Mark generated files. List the implementation record and
any design-record update separately.

### Tests added or changed
Each relevant test file or group and the behavior it verifies. `None` only
when tests were genuinely not required, with the reason.

### Verification performed
Every command or manual check actually performed, with `PASS`, `FAIL`,
`NOT RUN`, or `NOT APPLICABLE`, counts when available, and the reason for each
`NOT RUN` or `FAIL`. Include mutation and repeated-run results when
`references/testing-rigor.md` applied. State that verification ran on the
final state of the code, where it ran (working tree or isolated copy), and
notable artifacts it created or overwrote, including ignored ones (build
outputs, logs, local databases, generated files).

### Acceptance criteria status
Every criterion individually as `PASS`, `FAIL`, or `NOT VERIFIED`, with a
concise evidence reference. Never collapse several criteria into one status.
Include the numbered manual test script for any `NOT VERIFIED` part.

### Scope check
Whether the change stayed inside the slice, important adjacent behavior left
out, and any approved deviation.

### Remaining issues
`None`, or every known issue relevant to implementation or review, including
environmental verification limitations.

### Git state
Working branch; base branch and base commit SHA; current HEAD SHA; whether the
working tree contains only reported slice changes (list preserved unrelated
changes separately); confirmation that no commit, push, or merge was done.

### Handoff
`Ready for review-slice` only when all of these hold:

- exactly one approved slice was implemented;
- all acceptance criteria are implemented and verified, except clearly
  reported environmental limitations that hide no known defect;
- required tests were added or updated and relevant verification passed;
- no unresolved material decision, authoritative conflict, substantial
  prerequisite, or known blocking issue remains;
- the diff has no known unrelated scope expansion;
- this report is complete.

Otherwise `Not ready for review-slice`, followed by the exact blockers.

Do not perform the independent review here. Hand off the slice, diff, tests,
verification evidence, and the record path to `review-slice`.

## Stopped-work report

Never present partial work as complete. When work stops, record and report:

- the STOP condition or failure;
- work completed and work remaining;
- all files changed so far;
- current test and verification state;
- acceptance criteria status;
- current Git state;
- the exact decision, clarification, dependency, or action needed.

Preserve useful safe work, but do not continue with speculative changes to
produce a finished-looking result.
