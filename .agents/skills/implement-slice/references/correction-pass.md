# Correction pass

Read this when the latest review of the selected slice returned
`CHANGES REQUIRED`, when the user reports a defect found in manual
verification before the slice is committed, or when the user asks for further
changes before the slice is committed (for example approved optional review
findings after `ACCEPT`).

## Contract

- After a review: the latest entry of `NN-<behavior>.review.md`, or the review
  the user supplies. Its required findings are the correction contract.
- After a user-reported defect: the user's report is the contract. Reproduce
  the defect with a failing test before fixing it, and state that the slice
  needs a new review after this pass.
- After a user request for further changes (for example approved optional
  findings): exactly the approved items are the contract. State that the
  slice needs a new review after this pass.

## Rules

- Scope: only the required findings. No optional improvements unless the user
  explicitly asks. No refactoring beyond what a finding needs.
- Stay on the existing slice branch. Preserve existing slice changes and any
  preserved unrelated user changes.
- All main-skill rules still apply: inspect current state, resolve material
  decisions one at a time, present a preview, wait for approval.
- Read only the latest entry of the implementation record and the latest
  review entry, not the full history, unless a finding refers to an earlier
  pass.

## Drift check before the first edit

Compare the working tree with the state the previous pass reported (its
changed-file list and Git state). List every difference no pass recorded,
with its likely origin (user edit, IDE refactoring, review artifact,
unknown), and include it in the preview. Do not absorb, revert, or reformat
such changes silently.

## Preview

Instead of re-planning the slice, map each required finding to the planned
fix and the verification that will demonstrate it. Include the drift list,
Git state, and approval request as usual.

## After the fix

- Re-run verification relevant to the changed boundaries. State which earlier
  verification was not repeated and why.
- Produce a new completion report (`references/completion-report.md`) with
  every acceptance criterion individually re-statused plus the status of each
  addressed finding, and append it to the implementation record as a
  correction pass.
