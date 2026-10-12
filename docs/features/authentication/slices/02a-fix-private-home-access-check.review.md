# Review record — Slice 02a: Fix the private home access check

## Review 1 - 2026-10-12 - ACCEPT

- Base commit reviewed: `a46f4a95b679dbf98aafdcd9a8c640f2f8962334` (`master`; independently confirmed that `master` resolves to this SHA). That commit only adds the slice document and is not part of the implementation.
- HEAD reviewed: `a46f4a95b679dbf98aafdcd9a8c640f2f8962334` on `claude/auth-fix-private-home-access` (no commits on the branch).
- Slice changes reviewed: uncommitted working tree (`git diff HEAD` plus untracked files).
- Implementation-record pass reviewed: Pass 1 (`02a-fix-private-home-access-check.implementation.md`).

### Verdict

**ACCEPT.** The fix is a minimal, correct change in `PrivateHomePage`: the query function awaits `verifyNormalAccess()` and returns `true`, so TanStack Query v5 no longer receives `undefined` data. The new tests exercise the real `getCurrentSession` → `verifyNormalAccess` → query → page path with only the axios adapter stubbed. The red/green check was reproduced independently in an isolated copy:

- with `PrivateHomePage.tsx` at `HEAD`: 1 failed, 3 passed (the success test fails on the unavailable alert, and stderr shows "Query data cannot be undefined … ["application-access"]");
- with the fix: 4/4, in three repeated runs, with no stderr;
- full frontend suite: 26/26, including the 7 Slice 04 `sign-out` tests;
- `npm run lint`: exit 0;
- `npm run build` (with the committed LF `api-schema.d.ts`): `check:api`, `tsc -b` and `vite build` all pass.

The working-tree `npm run build` failure at `check:api` was confirmed as a line-ending problem unrelated to this change.

### Findings

#### Required findings

None.

#### Review-state limitation (not a slice defect)

- **P3, Review-state limitation: the working-tree `api-schema.d.ts` has CRLF line endings, so `npm run build` fails at `check:api` in this checkout.**
  - Evidence:
    - `git config core.autocrlf` is `true`, and there is no `.gitattributes` at the repository root or in `TransportManager-fe/`.
    - `git ls-files --eol` reports the file as `i/lf w/crlf`.
    - The working-tree file has 11,877 bytes with 354 CR bytes. The `HEAD` blob has 11,523 bytes. With CRs removed, the working-tree file is byte-identical to the `HEAD` blob.
    - `git diff --quiet HEAD` on the file exits 0, and the file was last changed in `5535601` (Slice 04), not in this slice.
    - `scripts/check-generated-api.mjs` compares the generator's LF output with the file using exact string equality (`actual !== expected`).
    - `npm run check:api` in the working tree exits 1 ("Generated API contract is outdated"). The same check passes in an isolated copy that uses the committed LF bytes and the same OpenAPI JSON.
  - Consequence: the build failure is environmental and pre-existing. It is not caused by this slice, and it does not indicate contract drift.
  - Correction boundary: outside this slice, as the planned separate chore (for example, an `eol=lf` rule for the generated file, or a line-ending-insensitive comparison). Not fixed in this review.

#### Optional improvements

- `PrivateHomePage.test.tsx` builds both 4xx and 5xx rejections with `AxiosError.ERR_BAD_RESPONSE`. Real axios uses `ERR_BAD_REQUEST` for 4xx. The page only reads `isError`, so this has no effect on what the tests prove.
- Correction to the slice's Problem section, already recorded by the implementer: the Slice 04 tests seed `["private-records"]`, not `["application-access"]` (confirmed: `App.test.tsx` never references `"application-access"`). The real gap was that no test asserted the alert was absent on a healthy session. This is a documentation inaccuracy in the slice, not an implementation issue.

### Acceptance criteria

1. **A valid normal session with a `204` from `GET /api/application/access` shows no unavailable alert: PASS.**
   - Implementation: `PrivateHomePage.tsx:11-14`. On a successful check the query resolves to `true`, so `isError` is false.
   - Test: "shows no unavailable alert and logs no query error when the server confirms access". It waits until "Provera pristupa..." disappears (the query has settled), asserts that the adapter received `GET /application/access`, and asserts there is no unavailable text and no `role="alert"`.
   - Independently reproduced as red at `HEAD` and green with the fix.
2. **When the access check fails (`403`, `500`, network error), the existing alert is shown: PASS.**
   - Implementation: the unchanged `access.isError` branch. A rejected `verifyNormalAccess()` propagates through the `async` wrapper.
   - Test: three `it.each` cases, with real `AxiosError` rejections from the adapter. Each asserts the alert text and that the pending text is gone. They pass both before and after the fix, so they guard against over-correcting.
3. **No TanStack Query data error during a successful check: PASS.**
   - Test: `expect(console.error).not.toHaveBeenCalled()` on a pass-through spy.
   - Independently confirmed that this assertion alone catches the defect: with the two alert assertions temporarily removed in the isolated copy and the `HEAD` page, the test still failed at the `console.error` assertion.
4. **Slice 04 behavior is unchanged: PASS.**
   - `git diff --quiet HEAD` exits 0 for `App.test.tsx`, `src/api`, `src/test`, `scripts/` and `package.json`.
   - All 7 `sign-out` tests pass, reproduced with `-t "sign-out" --reporter=verbose`: 7 passed.
   - "does not restore the previous user's data…" still asserts that `verifyNormalAccess` is called twice. The new wrapper calls the module export at call time, so the mocked function is still counted and the access query runs again after a new sign-in.
   - "clears private query data…" still asserts an empty query cache.
5. **The backend contract of `GET /api/application/access` is unchanged: PASS.**
   - `git diff --quiet HEAD -- TransportManager-be Tests` and the same check on the generated schema both exit 0. `verifyNormalAccess` in `src/api/authentication.ts` is unchanged.
   - Backend tests were not re-run by the reviewer (no backend change). The implementer's 62/62 is reported only.

### Tests and verification

- **What the new tests prove:**
  - The real page, router guards, `AuthProvider`, `QueryClient` (`renderApp`), `getCurrentSession` and `verifyNormalAccess` run end to end in the frontend, over a stubbed axios transport.
  - Success and failure outcomes produce the correct UI.
  - The success path logs no `console.error`.
- **Focus points from the request:**
  - **Only the transport is mocked.** Confirmed: the only stub is `api.defaults.adapter`, restored in `afterEach`. There is no `vi.mock`, `["application-access"]` is never seeded, and `verifyNormalAccess` is not mocked.
  - **Unknown requests fail loudly.** The adapter throws on any unexpected URL, so the test cannot pass by accident.
- **What the tests do not prove:**
  - real HTTP, cookies, the Vite proxy or the server's `204`;
  - `401` handling of the access check (out of scope; Slices 05–07).
- **Independently reproduced:**
  - the red run at `HEAD` (1 failed, 3 passed);
  - the `console.error` assertion probe;
  - green runs (4/4, three times, no stderr);
  - the full suite (26/26);
  - the 7 `sign-out` tests;
  - `npm run lint` (exit 0);
  - `npm run build` with LF schema bytes (pass, 134 modules);
  - the working-tree `check:api` failure and its CRLF cause;
  - the unchanged-path diffs.
- **Implementer-reported, not independently confirmed:**
  - backend build and tests (62/62);
  - the timestamps and the running API process (PID 14276).
- **Not run:**
  - manual browser verification (by implementer or reviewer). The slice's Verification section does not require it.
- **Where the checks ran:**
  - an isolated copy of `TransportManager-fe/` (excluding `node_modules` and `wwwroot`) in the session scratchpad, with a junction to the real `node_modules`;
  - for the build, `HEAD`'s LF `api-schema.d.ts` was placed in the copy, and the current ignored OpenAPI JSON was copied to a scratchpad `TransportManager-be/…/openapi/` so that `check:api` resolves the same way.
  - `npm run check:api` and read-only `git` and `cmp` commands ran in the real working tree. `check:api` writes nothing.
- **What was created or overwritten:**
  - `vite build` output went to the scratchpad's `TransportManager-be/TransportManager.Api/wwwroot/`, not the repository.
  - `tsc -b` wrote `node_modules/.tmp/tsconfig.app.tsbuildinfo` and `tsconfig.node.tsbuildinfo` (timestamps 20:53:31) **in the real, ignored `TransportManager-fe/node_modules/.tmp/`** through the junction. These are incremental-build caches.
  - The vitest cache under `node_modules/.vite` may also have been touched through the junction.
- **Cleanup:**
  - The junction was removed with `rmdir` first; then the copy and the scratchpad backend folder were deleted.
  - The real `node_modules` was verified intact.
  - `git status --short` afterwards shows only the three slice items. The review record was then added.

### Scope assessment

The change stayed within the slice: one production change group (`PrivateHomePage.tsx`, five lines including a comment) and one new test file. The API helper, backend, generated types, `.gitattributes` and the other tests are untouched. There is no scope creep. The implementation record is a workflow record.

### Completion-report assessment

- **Accurate:**
  - the changed-file set (matches `git status` and `git diff HEAD`);
  - the description of the fix and of the tests;
  - the red-run result (1 failed, 3 passed, failing on the alert assertion with the TanStack stderr);
  - the post-fix 4/4 and 26/26 results;
  - lint;
  - the CRLF diagnosis (`i/lf w/crlf`, 11,877 vs 11,523 bytes, 354 CRs, identical once CRs are removed);
  - the isolated build passing;
  - the unchanged-path checks;
  - the correction about `["private-records"]`;
  - the Git state.
- **Reasonable design note:** keeping `verifyNormalAccess` as `Promise<void>` avoids touching the Slice 04 mocks. Not independently tested by changing the type.
- **Reported only:** backend build and test results, and the environmental `dotnet build` lock.
- **No overstated or contradicted claims found.**

### Handoff

Ready to accept and proceed.

**Commit proposal** (do not stage, commit or push; the user does this):

- Include:
  - `TransportManager-fe/src/pages/PrivateHomePage.tsx`
  - `TransportManager-fe/src/pages/PrivateHomePage.test.tsx`
  - `docs/features/authentication/slices/02a-fix-private-home-access-check.implementation.md`
  - `docs/features/authentication/slices/02a-fix-private-home-access-check.review.md`
- Exclude:
  - Any line-ending normalization of `TransportManager-fe/src/api/generated/api-schema.d.ts`, or a `.gitattributes` file. These belong to the separate chore commit. The file currently shows no Git diff and must not be staged as part of this slice.
  - Ignored artifacts: `node_modules/` (including `.tmp` tsbuildinfo), backend `obj/`, and the regenerated `openapi/TransportManager.Api.json`.
- Suggested message:

```
fix(auth): show private home without false access error

The application-access query returned undefined after a 204, which
TanStack Query v5 rejects, so every normal session showed the
"content unavailable" alert. Return true after a successful check and
cover success and failure through the real API helper with only the
HTTP adapter stubbed.
```
