# Slice 11 — Login page refers users to an administrator: review record

## Review 1 - 2026-11-18 - ACCEPT

- Base commit: `368aef98debaeccf3d146b85e23a4bc28e673dad` (`master`); HEAD is the same commit. The slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 1 (2026-11-18, initial), plus the user's manual test after Pass 1.

### Verdict

`ACCEPT`. The login page now always shows the full confirmed text that ends with `ili se obratite administratoru`. Nothing else changed. The two required prerequisites, password reset (slice 09) and unlock (slice 10), are already merged into `master` with accepted reviews, so the condition in `docs/DESIGN.md` (ship the text only once administrators can help) is met. Tests, lint and build pass in an isolated copy. A mutation that restored the old text made both login-page tests fail. The user's manual test confirms the rendered text in a real browser, before and after a failed sign-in.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:
- P3, Optional improvement — the assertion checks for contained text, not the exact text. `toHaveTextContent("…")` passes when the paragraph *contains* the expected sentence, so extra text appended to it would go unnoticed (`TransportManager-fe/src/App.test.tsx`, login-page tests). It does detect the missing administrator clause, which is the behavior this slice changes. An exact match (for example a regex anchored with `^…$`) would also catch added text. This is not required.

### Acceptance criteria

1. **The login page always shows the full text, including `ili se obratite administratoru`: PASS.**
   - Implementation: `TransportManager-fe/src/pages/LoginPage.tsx`, the `lockout-guidance` paragraph is rendered without conditions. The JSX line break between `se` and `obratite` renders as one space. The text matches `docs/DESIGN.md` (section on lockout, line 149) character for character.
   - Tests: "shows permanent lockout guidance and no excluded account options" asserts the full text. It failed under the revert mutation.
   - Manual: the user reports that the page shows the full text.

2. **The text is the same before and after a failed sign-in, and the failed-sign-in message and response are unchanged: PASS.**
   - Implementation: the paragraph does not depend on `submitError` or any sign-in state. `genericFailure` and the 401 handling are unchanged. No backend file changed.
   - Tests: "submits username and password and shows the generic failure" keeps its existing request and failure-message checks unchanged. It now also asserts the full guidance text after the failure, and it failed under the revert mutation.
   - Manual: the user reports that the text is the same before and after a failed sign-in and that the failure message is unchanged.

### Tests and verification

- **What the tests prove:** the rendered login page contains the full new sentence on first load and after a 401 sign-in failure. Sign-in still sends the same request and still shows the generic failure message.
- **What they do not prove:** that the paragraph contains *only* this text (see the optional improvement). Rendering in a real browser is covered by the user's manual test, not by automation.
- **Independently reproduced** (in an isolated Git worktree of HEAD with the slice diff applied, in the scratchpad):
  - `dotnet build TransportManager-be/TransportManager.Api`: 0 warnings, 0 errors. Run only to produce the OpenAPI document that `check:api` needs.
  - `npm test`: 19/19 files, 400/400 tests passed. The run used the full suite twice (`npm test` and `npx vitest run`).
  - `npm run lint`: exit 0.
  - `npm run build` (including `check:api` and `tsc -b`): exit 0.
  - Mutation: restoring the old text (`…pokušajte ponovo.`) made both login-page tests fail (2 failed, 1 passed, 16 skipped). The file was then restored, and a byte comparison confirmed that both changed files in the copy were identical to the working tree.
- **Implementer-reported checks, not independently confirmed:** the intermittent `Vitest failed to find the current suite` failure when the shell starts in lowercase `c:\`. My runs started from `C:\` and did not hit it. The cause is unrelated to this slice (the slice does not touch the test setup or the Vitest config).
- **User-reported manual check:** full text before and after a failed sign-in, failure message unchanged.
- **Required checks not run:** none.
- **Artifacts created:** the worktree's own `bin/`, `obj/`, `openapi/` and `wwwroot/` outputs (all removed with the worktree). The worktree reused the main `TransportManager-fe/node_modules` through a directory junction, so Vitest/Vite caches inside `node_modules` may have been updated. A diff file `slice11.patch` remains in the session scratchpad. The main working tree's build outputs were not touched by this review.
- **Cleanup:** the junction was removed (the main `node_modules` still has its 223 entries), the worktree was removed, and `git worktree list` shows only the main tree.

### Scope assessment

The slice stayed in scope. Only the guidance sentence in `LoginPage.tsx` and its two tests in `App.test.tsx` changed. No other login-page text or behavior changed, and the backend did not change. The `lockoutGuidance` test constant is a small supporting change.

### Completion-report assessment

- Accurate: the changed-file set, the description of the test changes, the base SHA, the Git state, the criteria evidence, and the confirmation that the prerequisites were merged.
- Accurate and disclosed: the mutation check was not run, with a valid reason. This review ran it and confirmed the reason.
- Reported but not reproduced: the lowercase drive-letter Vitest failure. It is correctly labelled as environmental and outside the slice.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 11, Review 1

Include:

```
TransportManager-fe/src/pages/LoginPage.tsx
TransportManager-fe/src/App.test.tsx
docs/features/user-management/slices/11-refer-login-help-to-administrator.implementation.md
docs/features/user-management/slices/11-refer-login-help-to-administrator.review.md
```

Do not include: nothing else is present in `git status --untracked-files=all`. The ignored `TransportManager-be/TransportManager.Api/wwwroot/` output that the implementer's `npm run build` overwrote stays uncommitted.

Unexpected items: none.

Suggested commit message:

```
feat(user-management): refer login help to an administrator

The login page's lockout guidance now ends with "ili se obratite
administratoru", now that administrators can reset passwords and
unlock accounts.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
