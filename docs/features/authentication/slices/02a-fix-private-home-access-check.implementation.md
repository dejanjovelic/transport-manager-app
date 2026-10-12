# Implementation record — Slice 02a: Fix the private home access check

## Pass 1 - 2026-10-12 - initial

### Implemented

Slice 02a — Fix the private home access check (`docs/features/authentication/slices/02a-fix-private-home-access-check.md`).

When the server confirms normal-session access, `PrivateHomePage` no longer shows "Privatni sadržaj trenutno nije dostupan.". The `["application-access"]` query function awaits `verifyNormalAccess()` and then returns `true`, so TanStack Query v5 no longer receives `undefined` data, does not log "Query data cannot be undefined", and does not move the query into the error state. When the access check really fails (`403`, `500`, network error), the existing alert is still shown.

The fix lives in the page, not in `verifyNormalAccess`. If the helper's return type changed, `vi.mocked(verifyNormalAccess).mockResolvedValue()` with no argument in `App.test.tsx` would stop type-checking under `tsc -b`, and that would force edits to the Slice 04 tests. The API helper keeps its HTTP-only contract (`Promise<void>`).

### Changed files

- `TransportManager-fe/src/pages/PrivateHomePage.tsx` (modified): the query function now wraps `verifyNormalAccess()` and returns `true` after a successful `204`. Required to fix the defect.
- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx` (new): tests that go through the real `verifyNormalAccess` → query → page path. Required by the slice's Verification section.
- Implementation record: `docs/features/authentication/slices/02a-fix-private-home-access-check.implementation.md` (this file, new).

No backend, generated API type, design document or slice document was changed.

### Tests added or changed

- `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`, "private home access check":
  - Setup:
    - It uses the shared `renderApp("/")`, so the real router, guards, `AuthProvider` and `QueryClient` run. The real `getCurrentSession` and `verifyNormalAccess` also run.
    - Only the HTTP transport is replaced (`api.defaults.adapter`, restored after each test). Requests are routed by URL: `/auth/session` returns `200` with a session, and `/application/access` returns the outcome under test. Non-2xx responses are rejected as real `AxiosError`s.
    - `["application-access"]` is not seeded, and `verifyNormalAccess` is not mocked.
  - "shows no unavailable alert and logs no query error when the server confirms access" (`204`):
    - The welcome heading is shown and "Provera pristupa..." disappears.
    - The adapter received `GET /application/access`.
    - There is no unavailable text and no `role="alert"`.
    - `console.error` was never called.
  - "shows the unavailable alert when the access check fails with %s" (`403`, `500`, a network error): the alert shows the unavailable message, and the welcome heading stays.
- Existing tests: none changed. `TransportManager-fe/src/App.test.tsx`, including all 7 Slice 04 `sign-out` tests, is unchanged against `HEAD` and was re-run.

### Verification performed

- **Red run before the fix**, in the repository working tree, with only the new test file added and `PrivateHomePage.tsx` unchanged:
  - Command: `npx vitest run src/pages/PrivateHomePage.test.tsx`.
  - Result: **FAIL, 1 failed and 3 passed.** This was the expected outcome.
  - The success test failed on `expect(screen.queryByText(unavailableMessage)).not.toBeInTheDocument()`: `<p role="alert">Privatni sadržaj trenutno nije dostupan.</p>` was found.
  - Stderr for that test showed TanStack's `Query data cannot be undefined. ... Affected query key: ["application-access"]`. The `console.error` assertion comes after the alert assertion, so it was not reached; the logged message is exactly what it would have caught.
  - The three failure cases passed, as expected, because the current code shows the alert for every outcome. They guard against over-correcting.
- **After the fix:**
  - `npx vitest run src/pages/PrivateHomePage.test.tsx`: **PASS, 4/4.**
  - Stability: 5 repeated runs, each **PASS 4/4**, with no stderr output. The strict "no `console.error` at all" assertion was stable, so it was not narrowed to the TanStack message.
  - `npm run lint`: **PASS** (exit 0).
  - `npm test`: **PASS**, 3 files and 26/26 tests (the previous 22 plus the 4 new), including the 7 unchanged Slice 04 `sign-out` tests.
- **Backend:**
  - `dotnet build TransportManager.sln` in the working tree: **FAIL, environmental.** Compilation succeeded, but copying `apphost.exe` to `TransportManager.Api/bin/Debug/net10.0/TransportManager.Api.exe` failed because a running `TransportManager.Api` process (PID 14276, started 20:06:53, not started by this pass) locks the file. The 10 warnings were all MSB3026 retries for that copy. The process was left running.
  - `dotnet build TransportManager.sln --artifacts-path <scratchpad>/dotnet-artifacts`, the same sources with outputs redirected: **PASS**, 0 warnings and 0 errors.
  - `dotnet test TransportManager.sln --artifacts-path <same> --no-build`: **PASS, 62/62.**
- **Frontend build:**
  - `npm run build` in the working tree: **FAIL, environmental.** `check:api` reported "Generated API contract is outdated" before `tsc -b` and `vite build` could run.
  - Diagnosis:
    - `git ls-files --eol` shows `api-schema.d.ts` as `i/lf w/crlf`. The working-tree copy was rewritten with CRLF at 20:12:02, after commit `5535601`, under `core.autocrlf=true` with no `.gitattributes`.
    - The generator emits LF, and `check:api` compares exact strings.
    - A throwaway comparison script confirmed the regenerated output equals the working-tree file once CR characters are ignored (11,877 vs 11,523 characters; the 354 differing characters are all CRs).
    - `git diff --quiet HEAD` on the file exits 0, so the committed contract is current.
  - `npm run build` in an isolated copy of `TransportManager-fe/`:
    - Setup: no `node_modules` copied (a junction to the real folder was used instead); `api-schema.d.ts` was written from `git show HEAD:` as LF bytes; the current OpenAPI JSON was copied next to it.
    - Result: **PASS.** `check:api`, `tsc -b` over all of `src` including the tests, and `vite build` (134 modules) all completed.
  - An earlier attempt to build in a `git worktree` under the scratchpad failed: a migration file name exceeded the Windows path-length limit. Git rolled the worktree back; `git worktree list` shows only the main tree.
- **Unchanged checks:**
  - `git diff --exit-code -- TransportManager-fe/src/api/generated/api-schema.d.ts TransportManager-be Tests`: **PASS** (exit 0).
  - `git diff --quiet HEAD -- TransportManager-fe/src/App.test.tsx TransportManager-fe/src/api`: **PASS.**
- Manual browser verification: **NOT RUN.** The new tests drive the real page, query and API helper over a stubbed transport; a running backend and Vite proxy were not used.
- **Where it ran and what it wrote:**
  - Repository working tree:
    - vitest runs (no persistent artifacts besides the vitest cache);
    - the failed `dotnet build`, which refreshed ignored `obj/` outputs;
    - `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json` (ignored), rewritten at 20:45:20 by a backend build with content matching the committed contract;
    - the failed `npm run build` stopped at `check:api` and wrote nothing to `wwwroot/`.
  - Scratchpad: `dotnet-artifacts/` (bin, obj, temporary SQLite test databases deleted on factory dispose), the isolated frontend copy (`vite build` output went to the copy's own `wwwroot/`), and a throwaway comparison script. All were deleted afterwards. The junction was removed with `rmdir` before deleting the copy, and the real `node_modules` was verified intact.

### Acceptance criteria status

1. **A valid normal session with a `204` shows no unavailable alert: PASS.** Evidence: the success test was red before the fix and is green after, including the repeat runs.
2. **A failed access check (`403`, `500`, network error) shows the existing alert: PASS.** Evidence: the three `it.each` cases, green both before and after the fix.
3. **No TanStack Query data error during a successful check: PASS.** Evidence: the success test asserts `console.error` was never called. Before the fix, stderr showed "Query data cannot be undefined" for `["application-access"]`.
4. **Slice 04 behavior unchanged: PASS.** Evidence: `App.test.tsx` is unchanged against `HEAD`, and all 7 `sign-out` tests pass in `npm test` (26/26). This includes "clears private query data…" (`getQueryCache().getAll()` has length 0) and "does not restore the previous user's data…" (`verifyNormalAccess` called twice, so the access query runs again after the new sign-in).
5. **Backend contract of `GET /api/application/access` unchanged: PASS.** Evidence: no diff under `TransportManager-be/`, `Tests/` or `api-schema.d.ts`; backend tests 62/62; `check:api` passes on the committed LF bytes.

### Scope check

The change stayed inside Slice 02a: one production line group and one new test file. These were intentionally left out:

- `401` handling of the access check (global 401 handling and session expiry belong to Slices 05–07);
- any new private content;
- backend or policy changes;
- `.gitattributes` or line-ending normalization.

No deviations from the approved preview, except that verification used isolated build locations for environmental reasons (see above).

**Correction to the slice document (recorded here, not edited there):** the slice's Problem section says the existing tests did not catch the defect partly because "since Slice 04, [they] seed the query data". In fact, the Slice 04 tests in `App.test.tsx` seed `["private-records"]`, not `["application-access"]`. The real gap was that no test asserted the absence of the "Privatni sadržaj trenutno nije dostupan." alert on a healthy session. The mocked `verifyNormalAccess` resolved `undefined` as in production, so the alert was rendered in those tests but never checked.

### Remaining issues

1. **Environmental (pre-existing, outside this slice): the working-tree `api-schema.d.ts` has CRLF line endings.** As a result, `npm run build` fails at `check:api` in this checkout although the contract is current. The cause is `core.autocrlf=true` without a `.gitattributes` rule plus the exact string comparison in `scripts/check-generated-api.mjs`. Possible follow-ups, not done here:
   - a `.gitattributes` `eol=lf` rule for the generated file;
   - normalizing line endings in the check;
   - re-checking out the file with `core.autocrlf=false`.
2. **Environmental: a running `TransportManager.Api` process (PID 14276) locks the API's `bin/` output,** so a plain `dotnet build` in the working tree fails until it is stopped.
3. Manual browser verification was not run.

### Git state

- Working branch: `claude/auth-fix-private-home-access`.
- Base: `master` at `a46f4a95b679dbf98aafdcd9a8c640f2f8962334`.
- HEAD: `a46f4a95b679dbf98aafdcd9a8c640f2f8962334` (no commits on the branch).
- Working tree contains only the slice changes:
  - `TransportManager-fe/src/pages/PrivateHomePage.tsx` (modified)
  - `TransportManager-fe/src/pages/PrivateHomePage.test.tsx` (new)
  - this implementation record (new)
- No unrelated changes were present or preserved.
- No commit, push or merge was performed.

### Handoff

Ready for review-slice. The two `npm run build` and `dotnet build` working-tree failures are environmental, were diagnosed above, and were verified as PASS in isolated locations.
