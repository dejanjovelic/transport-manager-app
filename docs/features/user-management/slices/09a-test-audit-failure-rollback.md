# Slice 09a — Prove that a failed audit write undoes a reset or reactivation

## Goal

Permanent tests prove that a password reset and a reactivation are fully undone when the audit entry cannot be saved. The code already behaves correctly; this slice adds the missing guard so that a later change cannot break it unnoticed.

## Problem

Two reviews raised the same optional follow-up:

- **Slice 09 review** (`09-reset-user-password.review.md`, Review 1, optional improvement): no permanent test proves that a reset is fully undone when the audit write fails. The reviewer's temporary test showed the account, the old password and the audit table stay unchanged, and that the test fails when the transaction is removed. The implementation record cited the `DATABASE_BUSY` test as proof of the single transaction, but that test fails before anything is written, so it proves nothing about rollback.
- **Slice 08 review** (`08-reactivate-user.review.md`): the same gap for reactivation, still open.

Both workflows save the password and the account fields first and add the audit entry last, in the shared password-replacement helper introduced in Slice 09. `docs/DESIGN.md` requires that a failed audit write cancels the whole change.

## What to build

Backend tests only. For each of the two workflows, a test makes saving the audit entry fail after the password and account fields have already been written inside the transaction, then checks that nothing was kept.

The failure must happen late enough to exercise the rollback: after the password replacement, not before it. The Slice 07 recovery tests already inject failures this way (a user-validator failure on a later update and a commit failure with the audit entry in the transaction); reuse that approach or its helpers where they fit.

No production code change is expected. If a test shows that a change is not fully undone, stop and report it before changing production code.

## Acceptance criteria

Password reset (`POST /api/users/{id}/password-reset`), when saving the audit entry fails:

- The request does not succeed and returns no temporary password.
- The account's password hash, security stamp, `MustChangePassword`, `LockoutEnd` and `AccessFailedCount` are unchanged. A running lockout is still running.
- The old password still signs in, and an existing session of the user still works.
- The audit table has no new row.

Reactivation (`POST /api/users/{id}/reactivate`), when saving the audit entry fails:

- The request does not succeed and returns no temporary password.
- The account's `IsActive` (still `false`), password hash, security stamp, `MustChangePassword`, `LockoutEnd` and `AccessFailedCount` are unchanged.
- The audit table has no new row.

General:

- Removing the transaction, or committing instead of rolling back on failure, makes both tests fail.
- No production code, API contract or generated-type change. Existing tests are not weakened.

## Affected boundaries

- Backend tests (user-management services or endpoints, shared test helpers)

This is not an implementation checklist.

## Blocked by

- Slice 09 — Reset a user's password (merged)

## Out of scope

- Audit-failure tests for other user-management actions (create, edit, role change, deactivate, unlock)
- Correcting the Slice 09 implementation record; it stays as written, and the review records the overstatement
- Frontend

## Verification

- Mutation evidence: remove the transaction (or commit on failure) and show that both new tests fail.
- Run `dotnet build`, `dotnet format --verify-no-changes` and `dotnet test`.

## Source decisions

- `docs/features/user-management/slices/09-reset-user-password.review.md` — Review 1, optional improvement
- `docs/features/user-management/slices/08-reactivate-user.review.md` — the same open gap for reactivation
- `docs/DESIGN.md` — audit rules: a failed audit write cancels the whole change
