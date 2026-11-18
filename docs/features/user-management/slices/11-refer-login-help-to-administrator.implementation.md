# Slice 11 — Login page refers users to an administrator: implementation record

## Pass 1 - 2026-11-18 - initial

### Implemented

Slice 11, "Login page refers users to an administrator". The permanent lockout explanation below the login form now reads in full: `Nakon 5 neuspešnih pokušaja nalog se privremeno zaključava na 15 minuta. Ako ne možete da se prijavite, sačekajte 15 minuta i pokušajte ponovo ili se obratite administratoru.`

The text is static, does not depend on any sign-in result, and the failed-sign-in message and request are unchanged. The prerequisite slices 09 (reset a user's password) and 10 (unlock a user) are accepted and merged into `master`, as `docs/DESIGN.md` requires before this text may ship.

### Decisions

None.

### Changed files

- `TransportManager-fe/src/pages/LoginPage.tsx`: the `lockout-guidance` paragraph ends with `ili se obratite administratoru.` instead of `.` after `pokušajte ponovo`.
- `TransportManager-fe/src/App.test.tsx`: the login-page tests use the new full text (see below).

Implementation record (this file):
- `docs/features/user-management/slices/11-refer-login-help-to-administrator.implementation.md`

### Tests added or changed

`TransportManager-fe/src/App.test.tsx`, `describe("login page")`:
- A shared constant `lockoutGuidance` holds the full confirmed text.
- "shows permanent lockout guidance and no excluded account options" now expects the full new text before any sign-in.
- "submits username and password and shows the generic failure" additionally checks, after the failed sign-in, that the guidance paragraph still contains the full new text. Its existing checks of the request and of the failure message `Prijava nije uspela. Proverite korisničko ime i lozinku.` are unchanged.

### Verification performed

All on the final state of the code, in the working tree, from `TransportManager-fe/`:

- `npx vitest run src/App.test.tsx -t "login page"`: PASS (3 passed, 16 skipped).
- `npm test`: PASS twice in a row, 19/19 files, 400/400 tests, when the process starts in `C:\Projekti\…` (uppercase drive letter).
- `npm run lint`: PASS.
- `npm run build` (includes `check:api` and `tsc -b`): PASS. It overwrote the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/`.
- Mutation check (reverting the page text and confirming the tests fail): NOT RUN. The expected string contains `ili se obratite administratoru`, which the old text did not, so the old text cannot satisfy either assertion.
- Backend checks: NOT APPLICABLE, no backend change.

Environmental failure observed: when the shell process starts with a lowercase drive letter (`c:\Projekti\…`, inherited from the VS Code session), `npm test` failed in 5 of 6 runs. Every test file failed before any test ran, with `Vitest failed to find the current suite` at `src/test/setup.ts:5` (the shared `afterEach(cleanup)`). Vitest raises this error when it loads two copies of its own module, which drive-letter case differences on Windows can cause. Starting the same command from `C:\…` passed every time (3 of 3). The slice does not touch the setup file or the Vitest configuration.

### Acceptance criteria status

1. The login page always shows the full text, including `ili se obratite administratoru`: PASS. `LoginPage.tsx` renders the text without conditions, and the test "shows permanent lockout guidance…" asserts it.
2. The text is the same before and after a failed sign-in, and the failed-sign-in message and response are unchanged: PASS. The test "submits username and password and shows the generic failure" asserts the same full text after the failure, plus the unchanged request and message. No backend file changed.

### Scope check

Only the guidance sentence and its tests changed. No other login-page text or behavior changed, and the backend did not change.

### Remaining issues

- Environmental: `npm test` fails intermittently when started from a lowercase `c:\` working directory (see Verification). This is outside this slice and was not fixed.

### Git state

- Working branch: `claude/user-management-refer-login-help-to-administrator`.
- Base: `master` at `368aef98debaeccf3d146b85e23a4bc28e673dad`. HEAD is the same commit.
- The working tree contains only the two changed files and this record.
- No commit, push, or merge was done.

### Handoff

Ready for review-slice.
