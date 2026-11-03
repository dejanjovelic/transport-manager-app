# Review record — Slice 02: Every API response is `no-store`, and unknown `/api` paths return 404

## Review 1 - 2026-11-03 - ACCEPT

- Base: `master` @ `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be`
- HEAD reviewed: `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be` (all slice changes uncommitted)
- Implementation record pass reviewed: Pass 1 (2026-11-03, initial)

### Verdict

`ACCEPT`

The middleware, the `/api` fallback, and the attribute removal satisfy every acceptance criterion. The review confirmed each criterion independently in isolated copies:

- All 249 tests pass in 10 out of 10 runs.
- The baseline status codes at `069cc5f` were reproduced.
- The middleware registration and the overwrite behaviour were tested by mutation.
- The OpenAPI document is byte-identical between base and final.

The only status-code change on an existing path is the user-approved unsupported-method `404`.

Remaining limitations, none of them blocking:

- The suite has no regression guard for the overwrite semantics. The review proved the overwrite with a scratch probe; the suite does not cover it (optional improvement 1).
- `launchSettings.json` was modified after the implementation record was written. It is not part of the slice and must not be committed with it.
- The browser behaviour was checked manually only under IIS Express. One `ERR_CONNECTION_RESET` there could not be reproduced or explained.

### Findings

#### Required findings

None.

#### Review-state limitations (non-blocking)

1. **P3, Review-state limitation: `launchSettings.json` changed outside the slice.**
   - `TransportManager-be/TransportManager.Api/Properties/launchSettings.json` is modified in the working tree:
     - it adds an `IIS Express` profile and `iisSettings` (port 44338);
     - it reorders properties;
     - it removes the trailing newline.
   - The file was modified at 16:42. The implementation record was written at 15:31 and does not list the file.
   - This matches the manual test under IIS Express, so it is not slice implementation or scope creep.
   - It does make the record's statement "the working tree contains only the files listed above" no longer true for the current tree.
   - Correction boundary: leave the file out of the slice commit. Restore it, or commit it separately, as the user prefers.
2. **P3, Review-state limitation: unexplained `ERR_CONNECTION_RESET` during manual testing.**
   - The user reported that `GET /api/ne-postoji` once gave this error, in a normal window right after sign-out, under IIS Express.
   - It did not reproduce, and the log has no exception for it.
   - The middleware only assigns two headers in `OnStarting`, before the response starts. It cannot reset a connection.
   - Every automated unknown-path case returns an empty `404` reliably: 8 cases per run, 10 runs.
   - The review cannot attribute the error to the slice. It is most likely an IIS Express or browser connection-reuse artifact, but that is not verified.
   - Kestrel was not used for the manual check because port 5155 could not be bound.

#### Open decisions

None.

The bare path `GET /api` changed from `200 index.html` to an empty `404` with `no-store`. The slice text says `/api/*`, but this is consistent with the confirmed rule that the SPA fallback applies only outside `/api`. It is not treated as an open decision.

#### Optional improvements

1. **Add a regression test that an endpoint's own cache header is overwritten.**
   - No slice test fails if the middleware's assignment is changed to set-if-absent (review mutation M2: 0 slice tests failed).
   - The current code does overwrite. A review probe showed this:
     - `GET /api/auth/antiforgery` calls `GetAndStoreTokens`, which sets `Cache-Control: no-cache, no-store` itself.
     - With the middleware, the response is exactly `no-store`.
     - Under M2 it stays `no-store, no-cache`.
   - The gap has no current correctness impact:
     - no `/api` endpoint sets a cacheable header;
     - the reflection test blocks `[ResponseCache]`.
   - Smallest correction: assert `Cache-Control` equals exactly `no-store` (and one `Pragma: no-cache`) on `GET /api/auth/antiforgery`.
2. **Make the wording in `docs/DESIGN.md` more precise.** The new bullet ends with "not `405`". That names the rejected alternative accurately. Before this change, however, an anonymous caller got `401`, not `405`. The record's Decisions section states the baseline correctly, so this is wording only.

### Acceptance criteria

1. **Every `/api/*` response carries `Cache-Control: no-store` and `Pragma: no-cache`.** PASS.
   - Implementation: `Startup/ApiResponseCachingExtensions.cs`.
     - It uses `StartsWithSegments("/api")` and `Response.OnStarting` with direct assignment.
     - It is registered at `Program.cs:59`, before static files, authentication, authorization, controllers, and the fallbacks.
   - Tests:
     - 200: `Successful_api_response_is_not_stored`
     - 400: `Automatic_validation_response_is_not_stored`
     - 401: `Anonymous_request_to_protected_endpoint_is_rejected_and_not_stored`
     - 404: the unknown-path theory
   - Independent mutation M1 (registration removed) made the 200, 400, 401, and every 404 header assertion fail.
   - Additional probes on the final code: `HEAD /api/auth/session`, `GET /api`, and the mixed-case `GET /API/Does-Not-Exist` all return `404` with `no-store`.
2. **The `[ResponseCache]` attributes are removed and the session `no-store` assertions still pass.** PASS.
   - Implementation: the diff removes both attributes. A repo-wide grep finds no other `ResponseCache`, `CacheControl`, or `Pragma` in production code apart from the middleware.
   - Tests:
     - `No_controller_or_action_declares_its_own_response_caching` covers classes and public instance methods.
     - `SessionLifetimeTests` (`AssertNoStore`) passes.
     - Under M1, `SessionLifetimeTests.Reading_the_session_is_passive_…` fails, so the session assertion now depends on the middleware.
3. **`GET`/`POST`/`PUT`/`DELETE` to an unknown path return an empty `404`, anonymous and signed in, never `index.html`.** PASS.
   - Implementation: `MapFallback("/api/{**path}", () => Results.NotFound()).AllowAnonymous().ExcludeFromDescription()`, mapped before `MapFallbackToFile`.
   - Tests: the theory covers 8 cases and asserts the status, an empty body, and the headers.
   - At base, the same tests showed `GET` → `200` (`index.html`) and other methods → `401` anonymous or `405` signed in.
4. **`GET /korisnici` returns `index.html` with `200`, without the middleware's headers.** PASS.
   - Test: `Client_route_outside_api_serves_index_without_api_headers` (`/korisnici` and `/`).
   - These tests passed in an isolated copy where a decoy `wwwroot/index.html` had different content. This proves the factory's temporary web root is served.
5. **Static files and `index.html` don't get the `/api` headers.** PASS.
   - Tests: `Static_frontend_file_has_no_api_headers` and the `/` case above. Both pass against the decoy `wwwroot`.
6. **No `/api` endpoint opts out.** PASS.
   - Implementation: the headers are overwritten in `OnStarting`, which runs after the endpoint has written its headers.
   - The review probe confirmed this on `/api/auth/antiforgery`, which sets its own header.
   - The reflection test forbids `[ResponseCache]`.
   - Limitation: optional improvement 1. The overwrite is proven by the review, not by the suite.
7. **No API contract, status code of an existing endpoint, or authorization rule changes.** PASS, with the approved exception.
   - The fallback has the lowest route order, so it is selected only when no endpoint matches both the path and the method. The pairs that already matched are unchanged.
   - The full suite (249 tests, including the existing `401`/`403`/no-redirect tests) passes.
   - The generated OpenAPI document is byte-identical at base and final, and no frontend file changed.
   - The only change for existing paths is an unsupported method, for example `PUT` or `HEAD` on `/api/auth/session`:
     - before: `405` signed in, `401` anonymous (reproduced at `069cc5f`);
     - after: an empty `404`.
   - This change is confirmed in `docs/DESIGN.md` and approved as an exception.
   - The pre-code review's claim that this case returned `200 index.html` was wrong. `MapFallbackToFile` matches only `GET` and `HEAD`, so `PUT` reached the routing `405` endpoint, and that endpoint is subject to the fallback authorization policy.

### Tests and verification

**What the tests prove:**

- The middleware applies the headers on 200, 400 (automatic `ValidationProblemDetails`), 401, and fallback-404 responses.
- The unknown `/api` paths and unsupported methods give an empty `404`, anonymous and signed in.
- Client routes and static files outside `/api` are served without the headers, from the factory's own temporary web root.
- No controller or action declares `[ResponseCache]`.

**What they do not prove:**

- That an endpoint's own cache header is overwritten (optional improvement 1).
- The `500` path. This is out of scope and deferred to infrastructure Slice 04.
- Real browser HTTP-cache behaviour. The tests use `TestServer`.

**Factory web root:**

- With `webRootFiles`, the content assertions passed while the copy contained a decoy `wwwroot` with different content. The temporary folder is served, not the real `wwwroot`.
- Without the parameter, `WebRootPath` is null. No callback is registered and no cleanup runs, so behaviour is unchanged. All other test classes passed in 10 of 10 full runs.
- No `transport-manager-webroot-tests-*` or `transport-manager-auth-tests-*` folder remained in `%TEMP%` after any run.

**Independently reproduced checks.** All ran in isolated copies extracted with `git archive 069cc5f` into the session scratchpad, plus the working-tree slice files. `launchSettings.json` was not copied.

| Check | Result |
|---|---|
| Base copy (base code plus the new tests and factory): slice tests | Reproduced the baseline: unknown `GET` → `200`; other methods → `401`/`405`; `PUT /api/auth/session` → `405` signed in, `401` anonymous; `400` without `Cache-Control`; session `no-store, no-cache`. |
| Final copy: `dotnet build TransportManager.sln` | Succeeded, 0 warnings, 0 errors |
| Final copy: `dotnet format TransportManager.sln --verify-no-changes` | Exit code 0 |
| Final copy: `dotnet test TransportManager.sln --no-build` × 10 | 249/249 in every run, no failures |
| Mutation M1: remove `app.UseApiNoStore()` | 13 of 17 slice tests failed (200, 400, 401, all 404s), plus the `SessionLifetimeTests` session check |
| Mutation M2: assignment changed to `TryAdd` | All slice tests passed. Only the review probe failed (`no-store, no-cache`). |
| Review probes on the final code | Antiforgery overwrite, `HEAD` on `GET`, bare `/api`, and a mixed-case path: all pass |
| OpenAPI document, base vs final | Byte-identical, and identical to the repo's current generated file. No fallback route appears. |

- After the mutations, the production files were restored and matched the working tree by SHA-256: `Program.cs` `59c80bcb…`, `ApiResponseCachingExtensions.cs` `3baa20e8…`.

**Implementer-reported checks not independently confirmed:**

- `npm run build`, including `check:api`, `tsc -b`, and `vite build`. The identical OpenAPI document and the absence of frontend changes give equivalent evidence for `check:api`.
- The implementer's mutations (b), (c), and (d).
- The log search for the test password.

**User-reported manual check:**

- It ran under IIS Express and passed, with one unexplained, non-reproducible connection reset (limitation 2).
- Not independently reproduced.

**Required checks not run:** none.

**Artifacts:**

- The isolated copies (`base`, `final`, `mut`) were created in the session scratchpad. Inside them, builds created `bin/`, `obj/`, `openapi/`, and Serilog log files, and the review added a decoy `wwwroot` and a scratch `ReviewProbeTests.cs`. All copies were deleted after the review.
- Temporary test databases and web roots in `%TEMP%` were cleaned up by the factory.
- Nothing in the repository working tree was created or modified apart from this review record. `git status` is the same as before the review.

### Scope assessment

The implementation stays within the slice.

Necessary supporting work:

- The factory's `webRootFiles` parameter. The tests need it because `wwwroot` is ignored by Git and exists only after a frontend build.
- The `docs/DESIGN.md` bullet that records the user's decision.

Correctly left out:

- cache headers for static files and `index.html`;
- the `/api/users` assertions;
- the `500` assertion;
- the `/openapi` mapping (unchanged);
- any frontend change.

`launchSettings.json` is not slice work. It is a later manual-testing change (limitation 1).

### Completion-report assessment

**Accurate:**

- the changed-file list at the time of writing;
- the baseline statuses (`405` signed in, `401` anonymous), which correct the pre-code review;
- mutation (a), including the 13/17 failures and the specific `400`/`401` failures;
- the build, format, and 10× full-suite results;
- the description of the factory web-root behaviour;
- the fallback being excluded from OpenAPI;
- the scope statement.

**Contradicted by the current tree:**

- "The working tree contains only the files listed above." `launchSettings.json` was modified after the record was written.

**Incomplete:**

- The AC 6 evidence cites the overwrite, but no listed test exercises it.

**Unsupported:** nothing material.

### Handoff

Ready to accept and proceed.

Before committing, the user may optionally repeat the signed-out `GET /api/ne-postoji` check in a normal window under Kestrel (`dotnet run`, after freeing port 5155) to rule out the one-off `ERR_CONNECTION_RESET`.

#### Commit proposal — Slice 02, Review 1

Include:

```text
TransportManager-be/TransportManager.Api/Startup/ApiResponseCachingExtensions.cs
TransportManager-be/TransportManager.Api/Program.cs
TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs
Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs
docs/DESIGN.md
docs/features/infrastructure/slices/02-no-store-and-unknown-api-paths.implementation.md
docs/features/infrastructure/slices/02-no-store-and-unknown-api-paths.review.md
```

Exclude:

- `TransportManager-be/TransportManager.Api/Properties/launchSettings.json`. It is a manual-testing IIS Express profile, it was changed after the implementation record, and it is not part of the slice.
- Ignored artifacts that earlier runs overwrote: `bin/`, `obj/`, `openapi/TransportManager.Api.json`, `wwwroot/`, and the test `Logs/`.

Unexpected items: only `launchSettings.json`, as above. No unexpected ignored files were attributed to this review.

Suggested commit message:

```text
feat(infrastructure): no-store on every API response and 404 for unknown /api paths

Add the ADR-0007 middleware that sets Cache-Control: no-store and
Pragma: no-cache on every /api response through Response.OnStarting,
and remove the per-action [ResponseCache] attributes from
AuthenticationController.

Unknown /api paths, and unsupported methods on existing ones, now return
an empty anonymous 404 instead of the SPA index.html, 401 or 405. The SPA
fallback serves index.html only outside /api.

Infrastructure Slice 02, Review 1: ACCEPT.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

## Review 2 - 2026-11-03 - ACCEPT

- Base: `master` @ `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be`
- HEAD reviewed: `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be` (all slice changes uncommitted)
- Implementation record pass reviewed: Pass 2 (2026-11-03, correction), including its addendum

### Verdict

`ACCEPT`

Pass 2 is a pure relocation of the middleware plus the two Review 1 optional findings. All three were verified independently:

- **Relocation.** The deleted Pass 1 file `Startup/ApiResponseCachingExtensions.cs` was recovered from the implementation session transcript. Its SHA-256 is `3baa20e8…`, which matches the hash Review 1 recorded.
  - Its body is the same as `ApiNoStoreMiddleware.InvokeAsync`, line for line: the same `StartsWithSegments("/api")` check, the same `OnStarting` direct assignment of `no-store` and `no-cache`, and the same unconditional `next(context)`.
  - The only change is the form: an inline `app.Use` lambda became a conventional middleware class with no state.
- **Position.** The current `Program.cs`, with the `using` line removed and `UseMiddleware<ApiNoStoreMiddleware>()` replaced by `UseApiNoStore()`, hashes to `59c80bcb…`. That is the Pass 1 hash Review 1 recorded.
  - The registration is therefore at exactly the same place, before `UseStaticFiles`, `UseAuthentication`, `UseAuthorization`, `MapControllers`, and both fallbacks.
  - A review mutation that moves it after `UseAuthorization` is caught by the `401` test.
- **Documentation.** Since base, the only documentation changes are the AGENTS.md §4 tree (`ResponseCaching/` next to `ExceptionHandling/`) and the single DESIGN.md bullet.
  - Pass 1 wrote that bullet ending ", not `405`." (recovered from the transcript). Pass 2 replaced only that clause with the signed-in `405` / anonymous `401` baseline.
  - No ADR, slice, or other design document changed. No stale reference to `UseApiNoStore`, `ApiResponseCachingExtensions`, or `Controllers/Middleware` remains in code or in AGENTS.md.

Remaining limitations, none of them blocking:

- `launchSettings.json` still has the unrelated IDE change and must stay out of the slice commit.
- After Pass 2, the user manually checked one case under Kestrel. That is enough, because the relocated code is behaviourally identical to the Pass 1 code, which the user checked more fully.
- Real browser-cache behaviour is not covered by `TestServer`.

### Findings

#### Required findings

None.

#### Review-state limitations (non-blocking)

1. **P3, Review-state limitation: `launchSettings.json` is still modified outside the slice.**
   - The change (an `IIS Express` profile, reordered keys, CRLF line endings, no final newline) is the same one Review 1 reported. Pass 2 records it and leaves it untouched, with hash `f14f01dd…`.
   - It is not part of the slice.
   - Correction boundary: leave it out of the slice commit. Restore it, or commit it separately, as the user prefers.
2. **Note: the Pass 1 file was verified from a transcript, not from Git.**
   - The deleted `ApiResponseCachingExtensions.cs` was never committed.
   - The behavioural comparison relies on the copy in the implementation session transcript (`7c6266af….jsonl`, the `Write` tool call). Its hash matches the value Review 1 recorded independently.
   - Independently of that copy, the M1, M2, and M3 mutation results on the final code show the required behaviour directly.

#### Open decisions

None.

#### Optional improvements

None.

### Acceptance criteria

1. **Every `/api/*` response carries `Cache-Control: no-store` and `Pragma: no-cache`** (200, 400, 401, unknown-path 404). PASS.
   - Implementation: `Controllers/ResponseCaching/ApiNoStoreMiddleware.cs`, registered at `Program.cs:60` as the first middleware.
   - Tests: `Successful_api_response_is_not_stored`, `Automatic_validation_response_is_not_stored`, `Anonymous_request_to_protected_endpoint_is_rejected_and_not_stored`, and the unknown-path theory.
   - Review mutation M1 (registration removed): 14 of 18 slice tests failed, including the 200, 400, 401, and every 404 test, plus `SessionLifetimeTests.Reading_the_session_is_passive_…`.
   - Review mutation M3 (registration moved after `UseAuthorization`): exactly the `401` test failed. The early position is guarded.
2. **The `[ResponseCache]` attributes are removed and the session `no-store` assertions still pass.** PASS.
   - The diff removes both attributes, and nothing in Pass 2 touched them.
   - The reflection test and `SessionLifetimeTests` pass in every full run.
3. **`GET`/`POST`/`PUT`/`DELETE` to an unknown `/api` path return an empty `404`, anonymous and signed in, never `index.html`.** PASS.
   - Implementation: the `/api/{**path}` fallback, unchanged since Pass 1 (`Program.cs` hash reconstruction).
   - Tests: the 8-case theory passes in all 5 review runs.
4. **`GET /korisnici` returns `index.html` with `200`, without the middleware's headers.** PASS.
   - Test: `Client_route_outside_api_serves_index_without_api_headers`.
   - The path rule is identical to Pass 1, where the review's decoy-`wwwroot` check and the implementer's mutation (d) applied. The implementer repeated mutation (d) in Pass 2.
5. **Static files and `index.html` don't get the `/api` headers.** PASS.
   - Tests: `Static_frontend_file_has_no_api_headers` and the `/` case.
6. **No `/api` endpoint opts out.** PASS. The suite now proves this, which closes Review 1 optional finding 1.
   - `Endpoint_cache_headers_are_replaced_by_no_store` asserts exactly `no-store` and one `Pragma: no-cache` on `GET /api/auth/antiforgery`, which sets its own `no-cache, no-store`.
   - Review mutation M2 (assignment changed to `TryAdd`) failed exactly that test.
   - The reflection test forbids `[ResponseCache]`.
7. **No API contract, status code of an existing endpoint, or authorization rule changes.** PASS, with the approved unsupported-method exception.
   - The full suite passed 250/250 in 5 of 5 runs.
   - The generated OpenAPI document is byte-identical between base and final, and identical to the repository's current generated file.
   - The exception is recorded in DESIGN.md, now with the correct baseline wording (Review 1 optional finding 2).

### Tests and verification

**What the tests prove:**

- Everything listed in Review 1.
- In addition, the middleware overwrites a cache header that an endpoint set itself.
- The `401` test also proves that the middleware runs before authorization (mutation M3).

**What they do not prove:**

- The `500` path. This is out of scope and deferred to infrastructure Slice 04.
- Real browser HTTP-cache behaviour, because the tests use `TestServer`.
- A position between `UseStaticFiles` and `UseAuthentication` cannot be told apart from the first position by any test. It also has no behavioural consequence for `/api`.

**Independently reproduced checks.** All ran in isolated copies extracted with `git archive 069cc5f` into the session scratchpad (`r2/base`, `r2/final`, `r2/mut`). The final copy was overlaid with the seven working-tree slice files. `launchSettings.json` was not copied.

| Check | Result |
|---|---|
| Pass 1 file recovered from the transcript, SHA-256 | `3baa20e8…`, matching Review 1. Logic identical to `ApiNoStoreMiddleware`. |
| Pass 1 `Program.cs` reconstructed from the current file, SHA-256 | `59c80bcb…`, matching Review 1. Same position. |
| Current file hashes | `Program.cs` `8ea9eed8…`, `ApiNoStoreMiddleware.cs` `bf6b17ea…`, matching the implementation record |
| `dotnet build TransportManager.sln` (final) | 0 warnings, 0 errors |
| `dotnet format TransportManager.sln --verify-no-changes` (final) | exit code 0 |
| `dotnet test TransportManager.sln --no-build` × 5 (final) | 250/250 in every run |
| OpenAPI document, base vs final, and final vs the repository's generated file | Byte-identical |
| M1: registration removed | 14 of 18 slice tests failed, plus the `SessionLifetimeTests` session check |
| M2: `TryAdd` instead of assignment | Exactly `Endpoint_cache_headers_are_replaced_by_no_store` failed |
| M3: registration moved after `UseAuthorization` | Exactly `Anonymous_request_to_protected_endpoint_is_rejected_and_not_stored` failed |
| Mutated files restored | SHA-256 matched `8ea9eed8…` and `bf6b17ea…` |
| Stale-reference search (`*.cs`, `*.md`) | No `UseApiNoStore`, `ApiResponseCachingExtensions`, or `Controllers/Middleware` outside historical records |

Each mutation run executed 35 tests (`ApiResponseCachingTests` and `SessionLifetimeTests`).

**Implementer-reported checks not independently confirmed:**

- `npm run build` in Pass 2. The identical OpenAPI document and the absence of frontend changes give equivalent evidence for `check:api`.
- Mutations (b), (c), (d), and the Pass 2 repeat of (d).
- The log search for the test password.

**User-reported manual checks:**

- After Pass 1 (IIS Express and Kestrel) and after Pass 2 (Kestrel, signed-in unknown path).
- Not independently reproduced.

**Required checks not run:** none.

- The 10× repeated run was not repeated. Pass 2 changed no test infrastructure, fixture, concurrency, or timing, so 5 runs were used.

**Artifacts:**

- The isolated copies, with their `bin/`, `obj/`, `openapi/`, and Serilog logs, were created in the session scratchpad and deleted after the review.
- No `transport-manager-webroot-tests-*` or `transport-manager-auth-tests-*` item remained in `%TEMP%`.
- In the repository, the review wrote only this record. `git status` is otherwise the same as before the review.

### Scope assessment

Pass 2 stayed within its declared scope:

- the user-requested relocation;
- the matching AGENTS.md §4 tree entry;
- one regression test;
- one DESIGN.md wording fix.

There was no behaviour change and no unrelated refactoring. `launchSettings.json` is not slice work.

### Completion-report assessment

**Accurate:**

- the relocation description and the unchanged rule, headers, overwrite, and position;
- the changed-file lists of Pass 2 and the addendum;
- the reported hashes;
- mutations (a), (d), and (e). Under (e), exactly the new test failed.
- the 250/250 full-suite result;
- the disclosure of the unrelated `launchSettings.json`;
- the reasons for not repeating checks.

**Minor wording note:** Pass 2's mutation (a) reports "13/17 failed". That count is from before the addendum's 18th test. With the addendum, the result is 14/18. This is not a contradiction.

**Superseded:** the Review 1 commit proposal lists `Startup/ApiResponseCachingExtensions.cs`, which no longer exists. Use the proposal below.

**Unsupported or contradicted:** nothing.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 02, Review 2

Include:

```text
AGENTS.md
docs/DESIGN.md
TransportManager-be/TransportManager.Api/Program.cs
TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs
TransportManager-be/TransportManager.Api/Controllers/ResponseCaching/ApiNoStoreMiddleware.cs
Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs
docs/features/infrastructure/slices/02-no-store-and-unknown-api-paths.implementation.md
docs/features/infrastructure/slices/02-no-store-and-unknown-api-paths.review.md
```

Exclude:

- `TransportManager-be/TransportManager.Api/Properties/launchSettings.json`. It is an unrelated IDE/IIS Express change, preserved for the user.
- Ignored artifacts that earlier runs overwrote: `bin/`, `obj/`, `openapi/TransportManager.Api.json`, `wwwroot/`, and the test `Logs/`.

Unexpected items: none beyond `launchSettings.json`.

Suggested commit message:

```text
feat(infrastructure): no-store on every API response and 404 for unknown /api paths

Add ApiNoStoreMiddleware (ADR-0007), registered first in the pipeline, which
sets Cache-Control: no-store and Pragma: no-cache on every /api response
through Response.OnStarting, overwriting any endpoint header. Remove the
per-action [ResponseCache] attributes from AuthenticationController.

Unknown /api paths, and unsupported methods on existing ones, now return
an empty anonymous 404 instead of the SPA index.html, 401 or 405. The SPA
fallback serves index.html only outside /api.

Infrastructure Slice 02, Review 2: ACCEPT.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
