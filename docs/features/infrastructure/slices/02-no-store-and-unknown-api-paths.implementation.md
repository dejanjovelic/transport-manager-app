# Implementation record — Slice 02: Every API response is `no-store`, and unknown `/api` paths return 404

## Pass 1 - 2026-11-03 - initial

### Implemented

Infrastructure Slice 02, `docs/features/infrastructure/slices/02-no-store-and-unknown-api-paths.md`.

- A middleware registered first in the pipeline sets `Cache-Control: no-store` and `Pragma: no-cache` through `Response.OnStarting` on every response whose path is `/api` or below. It overwrites the headers, so no endpoint can opt out.
- `MapFallback("/api/{**path}")` returns an empty `404` for an unknown `/api` path with any method, and for an unsupported method on an existing `/api` path. It is `AllowAnonymous` and excluded from the OpenAPI description. The SPA fallback still serves `index.html` for every other unknown path.
- Both `[ResponseCache(NoStore = true, ...)]` attributes are removed from `AuthenticationController`.

### Pre-code base correction

The first preview named the base as `master` @ `b66170b`. The user corrected this to `master` @ `069cc5f`. Before any code change, these commands were run:

```text
$ git log --oneline -3
069cc5f docs: plan user-management and infrastructure slices
6f1cec4 docs: user-management design interview (Q1-Q25)
74da278 fix(auth): classify session request failures and let a password change win

$ git diff --stat b66170b 069cc5f
(no output)
```

Both commits have the same tree (`e550ddef4f5d69eae17bad975984be9c1c0fa4e3`), the same parent (`6f1cec4`), and the same message. No branch contains `b66170b`, so it was the version from before `069cc5f` was amended. The slice document and the "API response caching" section of `docs/DESIGN.md` are therefore identical at both commits. Only the base changed in the pre-code review.

### Decisions

1. **Unsupported method on an existing `/api` path.**
   - Question: what should, for example, `PUT /api/auth/session` return?
   - Baseline before this pass: `405` for a signed-in caller, `401` for an anonymous caller (observed in the first test run).
   - Alternatives: `404`, which the method-agnostic `/api` fallback produces; or `405`, which would need a separate exclusion of the fallback.
   - Recommended: `404`.
   - User's decision: `404` approved as a confirmed decision, recorded in `docs/DESIGN.md` → "API response caching", next to the rule for unknown `/api` paths.

Approval conditions the user set for this pass:

- The reflection test checks `ResponseCacheAttribute` on controller classes as well as on action methods.
- Add mutation (d): remove the `/api` path check.
- A factory created with a web root uses its own uniquely named temporary folder and deletes it on dispose. A factory created without one behaves as before.

### Changed files

- `TransportManager-be/TransportManager.Api/Startup/ApiResponseCachingExtensions.cs` (new): `UseApiNoStore()`, the ADR-0007 middleware.
- `TransportManager-be/TransportManager.Api/Program.cs`: calls `app.UseApiNoStore()` as the first middleware and adds the anonymous empty-`404` `/api` fallback before the SPA fallback. The `/openapi` mapping is unchanged.
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`: removes the two `[ResponseCache]` attributes (AC 2).
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`: adds an optional `webRootFiles` parameter, needed so the tests do not depend on the Git-ignored `wwwroot/` that only a frontend build creates.
  - When the parameter is set, the factory writes the files to its own folder, `%TEMP%/transport-manager-webroot-tests-<guid>`, and points `IWebHostEnvironment.WebRootPath` and `WebRootFileProvider` at it.
  - The factory deletes the folder in `Dispose`. This runs on `await using` even when a test fails.
  - The web root is set on the environment because `UseWebRoot` from the factory was observed to be ignored under minimal hosting: the real `wwwroot` was served.
  - Without the parameter, nothing changes.
- `Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs` (new): the slice tests.
- Design record: `docs/DESIGN.md`, one bullet recording the user's decision above.
- Implementation record: this file.

### Tests added or changed

All in `Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs`, 17 test cases:

- `Successful_api_response_is_not_stored`: a signed-in `GET /api/auth/session` returns `200` with `Cache-Control: no-store` and `Pragma: no-cache`.
- `Automatic_validation_response_is_not_stored`: sign-in with a valid antiforgery token and the body `{}` returns `400 application/problem+json` with the headers.
- `Anonymous_request_to_protected_endpoint_is_rejected_and_not_stored`: an anonymous `GET /api/application/access` returns `401` with the headers.
- `Unknown_api_path_returns_empty_not_found_for_every_method_and_caller`: `GET`, `POST`, `PUT`, and `DELETE` to `/api/does-not-exist`, each anonymous and signed in. Each returns `404` with an empty body and the headers.
- `Unsupported_method_on_existing_api_path_returns_empty_not_found`: `PUT /api/auth/session`, anonymous and signed in, returns an empty `404` with the headers.
- `Client_route_outside_api_serves_index_without_api_headers`: `/korisnici` and `/` return `200` with the `index.html` content, no `no-store`, and no `Pragma`.
- `Static_frontend_file_has_no_api_headers`: `/assets/app.js` returns `200` with the file content and neither header.
- `No_controller_or_action_declares_its_own_response_caching`: reflection over every `ControllerBase` type in the API assembly. Neither the class nor any public instance method has `ResponseCacheAttribute`.

The existing `SessionLifetimeTests.AssertNoStore` assertions are unchanged and pass.

### Verification performed

All checks ran in the repository working tree.

**Before the production change:** the new tests were run against the unchanged code.

- Unknown `/api` `GET` returned `200` with `index.html`.
- Other methods returned `401` (anonymous) or `405` (signed in).
- The `400` response had no `Cache-Control`.
- The session response had `no-store, no-cache`.

**Focused runs** (`ApiResponseCachingTests`, `SessionLifetimeTests`, `AuthenticationControllerTests`): PASS, 45/45.

**Mutation evidence.** Each mutation targeted `ApiResponseCachingTests`. Each production file was restored from a backup and verified by SHA-256: `Program.cs` `59c80bcb…`, `ApiResponseCachingExtensions.cs` `3baa20e8…`.

| Mutation | Result | Tests that caught it |
|---|---|---|
| (a) remove `app.UseApiNoStore()` | caught, 13/17 failed | The `400` and `401` tests fail on the header assertion (`Expected: "no-store"`, `Actual: null`). The 200 test, all 8 unknown-path cases, and both unsupported-method cases also fail. |
| (b) remove `.AllowAnonymous()` from the `/api` fallback | caught, 5/17 failed | All 4 anonymous unknown-path cases and the anonymous unsupported-method case |
| (c) remove the `/api` fallback | caught, 10/17 failed | All 8 unknown-path cases and both unsupported-method cases |
| (d) replace the `/api` path check with `true` | caught, 3/17 failed | `GET /`, `GET /korisnici`, `GET /assets/app.js` |

**Final checks**, all on the final code state, after the mutations were restored:

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS, exit code 0.
- `dotnet test TransportManager.sln --no-build`, repeated 10 times on one build with per-run TRX output: PASS, 249/249 in every run, no failures.
- `npm run build` in `TransportManager-fe/` (`check:api`, `tsc -b`, `vite build`): PASS. The generated API types are unchanged.
- The generated OpenAPI document has no fallback route (`{path}` does not appear).

**Artifacts:**

- Overwritten (ignored): build outputs in `bin/` and `obj/`; `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json`; `TransportManager-be/TransportManager.Api/wwwroot/` (rewritten by `npm run build`).
- New (ignored): Serilog files in `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/`. All 31 files there were searched in full for the test password `Privremena1!`; none contains it.
- Outside the repository: TRX files in the session scratchpad.
- Cleaned up: no `transport-manager-webroot-tests-*` folders and no `transport-manager-auth-tests-*` databases remained in `%TEMP%` after the runs.

### Acceptance criteria status

1. Every `/api/*` response carries `Cache-Control: no-store` and `Pragma: no-cache`, for each listed case:
   - 200: PASS (`Successful_api_response_is_not_stored`)
   - 400: PASS (`Automatic_validation_response_is_not_stored`; mutation (a))
   - 401: PASS (`Anonymous_request_to_protected_endpoint_is_rejected_and_not_stored`; mutation (a))
   - 404: PASS (`Unknown_api_path_…`)
2. The `[ResponseCache]` attributes are removed and the session assertions still pass: PASS (reflection test; `SessionLifetimeTests` green).
3. `GET`/`POST`/`PUT`/`DELETE` to an unknown path return an empty `404` for anonymous and signed-in callers, never `index.html`: PASS (theory with 8 cases; mutations (b) and (c)).
4. `/korisnici` returns `index.html` with `200` and without the middleware's headers: PASS (`Client_route_outside_api_…`; mutation (d)).
5. Static files and `index.html` don't get the `/api` headers: PASS (`Static_frontend_file_has_no_api_headers`, the `/` case; mutation (d)).
6. No `/api` endpoint opts out: PASS. The headers are overwritten in `OnStarting`, and the reflection test finds no `ResponseCacheAttribute` on any controller class or action.
7. No API contract, status code of an existing endpoint, or authorization rule changes: PASS.
   - The full suite is green, including the existing `401`/`403`/no-redirect tests.
   - `check:api` passes.
   - The user-approved unsupported-method `404` is recorded in Decisions.

### Scope check

- The change stayed inside the slice.
- Left out:
  - cache headers for static files and `index.html`;
  - the `/api/users` no-store assertions (user-management Slices 02 and 04);
  - the `500` assertion (infrastructure Slice 04);
  - the `/openapi` mapping;
  - any frontend change.
- Approved additions beyond the original preview: the unsupported-method decision and its test, the class-level reflection check, mutation (d), and factory-owned temporary web roots.

### Remaining issues

None. Notes for review:

- The middleware also covers the bare path `/api` and is case-insensitive, matching how routing treats paths. `/apifoo` is not affected.
- A `500` from Development's developer exception page, or from the future exception handler, is covered only by design for now. `Response.Clear()` keeps the `OnStarting` callbacks. Its test belongs to infrastructure Slice 04.

### Git state

- Branch: `claude/infrastructure-no-store-and-unknown-api-paths`
- Base: `master` @ `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be`
- HEAD: `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be` (no commits on the branch)
- The working tree contains only the files listed above. There were no unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice.

## Pass 2 - 2026-11-03 - correction

User-requested relocation after review 1 (`ACCEPT`), with no behaviour change. Code that shapes HTTP responses lives under `Controllers/`, consistent with infrastructure Slice 04's `Controllers/ExceptionHandling/ApiExceptionHandler`. The pipeline is wired in `Program.cs`.

### Implemented

The ADR-0007 middleware moved from an inline `app.Use(...)` lambda in `Startup/ApiResponseCachingExtensions.cs` to the class `Controllers/ResponseCaching/ApiNoStoreMiddleware`. The class has a `RequestDelegate` primary constructor and `InvokeAsync(HttpContext)`. `Program.cs` registers it directly with `app.UseMiddleware<ApiNoStoreMiddleware>()`, still as the first middleware.

The following are unchanged: the path rule (`StartsWithSegments("/api")`), the header values, the overwrite in `OnStarting`, the pipeline position, and the `/api` 404 fallback.

### Differences found before the first edit that no pass recorded

| Path | Difference | Likely origin | Handling |
|---|---|---|---|
| `TransportManager-be/TransportManager.Api/Properties/launchSettings.json` | Keys reordered, `IIS Express` profile and `iisSettings` added, CRLF line endings, no final newline | IDE (Visual Studio rewriting the file) | Not part of the slice. Left untouched by user instruction; the user will restore it. Hash `f14f01dd…` is the same before and after this pass. |
| `docs/features/infrastructure/slices/02-no-store-and-unknown-api-paths.review.md` | New file, `Review 1 - 2026-11-03 - ACCEPT` | review-slice workflow record | Kept unchanged. This pass changes code after that review, so a new review is required. |

### Decisions

1. **Location and form of the middleware.**
   - Question: where should the middleware live, and how should it be registered, given that `Controllers/Middleware/` was removed from AGENTS.md §4?
   - Proposed: folder `Controllers/ResponseCaching/`, named after what the code does like `ExceptionHandling/`, and matching the DESIGN.md heading "API response caching" and ADR-0007; file `ApiNoStoreMiddleware.cs`; the `UseApiNoStore()` wrapper removed in favour of a direct `UseMiddleware` call in `Program.cs`.
   - User's decision: approved as proposed, including the AGENTS.md §4 update.

### Changed files (this pass)

- `TransportManager-be/TransportManager.Api/Controllers/ResponseCaching/ApiNoStoreMiddleware.cs` (new): the middleware class, with the same logic as before.
- `TransportManager-be/TransportManager.Api/Startup/ApiResponseCachingExtensions.cs` (deleted): replaced by the file above.
- `TransportManager-be/TransportManager.Api/Program.cs`: `app.UseApiNoStore()` replaced by `app.UseMiddleware<ApiNoStoreMiddleware>()`, plus a `using TransportManager.Api.Controllers.ResponseCaching;` directive.
- `AGENTS.md`: §4 tree lists `Controllers/ResponseCaching/` next to `Controllers/ExceptionHandling/`.
- Implementation record: this entry.

The full slice changes since `069cc5f` are:

- `AGENTS.md`
- `docs/DESIGN.md`
- `TransportManager-be/TransportManager.Api/Controllers/AuthenticationController.cs`
- `TransportManager-be/TransportManager.Api/Controllers/ResponseCaching/ApiNoStoreMiddleware.cs`
- `TransportManager-be/TransportManager.Api/Program.cs`
- `Tests/TransportManager.Api.Tests/Infrastructure/AuthenticationWebApplicationFactory.cs`
- `Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs`
- the implementation and review records

### Tests added or changed

None in this pass. The behaviour did not change, and `ApiResponseCachingTests` exercises it over HTTP without referencing the moved type.

### Verification performed

All checks ran in the repository working tree, on the final code state after the mutations were restored.

- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS, exit code 0.
- No remaining references to `UseApiNoStore` or `ApiResponseCachingExtensions` in any `.cs` file: PASS.
- Focused `ApiResponseCachingTests`: PASS, 17/17.
- Mutation evidence on the moved code. Each file was restored from a backup and verified by SHA-256: `Program.cs` `8ea9eed8…`, `ApiNoStoreMiddleware.cs` `bf6b17ea…`.

  | Mutation | Result | Tests that caught it |
  |---|---|---|
  | (a) remove `app.UseMiddleware<ApiNoStoreMiddleware>()` | caught, 13/17 failed | the same tests as in Pass 1, including the `400` and `401` header tests |
  | (d) replace the `/api` path check with `true` | caught, 3/17 failed | `GET /`, `GET /korisnici`, `GET /assets/app.js` |

- `dotnet test TransportManager.sln --no-build`, after rebuilding on the restored code: PASS, 249/249.
- `npm run build` in `TransportManager-fe/` (`check:api`, `tsc -b`, `vite build`): PASS, exit code 0.

Not repeated, and why:

- The 10 repeated full runs: this pass did not change test infrastructure, fixtures, concurrency, or timing.
- Mutations (b) and (c): they target the `/api` fallback in `Program.cs`, which this pass did not change.

Artifacts:

- Overwritten (ignored): build outputs in `bin/` and `obj/`, the generated OpenAPI document, and `wwwroot/`.
- TRX files: in the session scratchpad.
- Logs: all 31 files in `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/` were searched in full; none contains `Privremena1!`.
- Cleaned up: no `transport-manager-webroot-tests-*` folders and no `transport-manager-auth-tests-*` databases remain in `%TEMP%`.

### Acceptance criteria status

1. Every `/api/*` response carries `Cache-Control: no-store` and `Pragma: no-cache`:
   - 200: PASS (focused suite)
   - 400: PASS (focused suite; mutation (a))
   - 401: PASS (focused suite; mutation (a))
   - 404: PASS (focused suite)
2. The `[ResponseCache]` attributes are removed and the session assertions still pass: PASS (reflection test; full suite green).
3. An unknown `/api` path returns an empty `404` for every method and caller: PASS (8-case theory).
4. `/korisnici` returns `index.html` with `200` and without the `/api` headers: PASS (mutation (d)).
5. Static files and `index.html` don't get the `/api` headers: PASS (mutation (d)).
6. No `/api` endpoint opts out: PASS (reflection test; overwrite in `OnStarting` unchanged).
7. No API contract, status code, or authorization rule changes: PASS (full suite; `check:api`).

### Scope check

The pass changed only the location and form of the middleware, plus AGENTS.md §4, as approved. There were no behaviour changes and no other refactoring.

### Remaining issues

- `TransportManager-be/TransportManager.Api/Properties/launchSettings.json` has an unrelated IDE change in the working tree. It is not part of the slice; the user will restore it.

### Git state

- Branch: `claude/infrastructure-no-store-and-unknown-api-paths`
- Base: `master` @ `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be`
- HEAD: `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be` (no commits on the branch)
- The working tree contains the slice changes listed above, plus the preserved unrelated `launchSettings.json` change.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. A new review is required: review 1 (`ACCEPT`) predates this pass.

### Pass 2 addendum - Review 1 optional findings approved by the user

The user approved optional findings 1 and 2 from review 1 as part of Pass 2. Where this addendum and the sections above it differ, the addendum shows the final state of Pass 2.

#### Findings addressed

| Finding | Change | Status |
|---|---|---|
| 1. The suite does not prove that the middleware *overwrites* headers an endpoint set itself | New test `Endpoint_cache_headers_are_replaced_by_no_store`: `GET /api/auth/antiforgery`, whose token generation sets its own `no-cache, no-store`, returns `200` with exactly `Cache-Control: no-store` and a single `Pragma: no-cache` | Fixed |
| 2. The DESIGN.md wording "not `405`" misstated the baseline for anonymous callers | `docs/DESIGN.md` → "API response caching": the bullet now says that, before this rule, such a request returned `405` to a signed-in caller and `401` to an anonymous caller | Fixed |

#### Changed files (addendum)

- `Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs`: one new test (finding 1).
- `docs/DESIGN.md`: wording of the unsupported-method bullet only. The decision itself is unchanged (finding 2).
- Implementation record: this addendum.

#### Verification performed (addendum)

All checks ran in the repository working tree, on the final code state.

- Focused `ApiResponseCachingTests`: PASS, 18/18.
- Mutation (e), set the headers only when missing: both assignments in `ApiNoStoreMiddleware` were replaced by `Headers.TryAdd(...)`.
  - Result: caught. 1/18 failed, and it was exactly `Endpoint_cache_headers_are_replaced_by_no_store` (`Expected: "no-store"`, `Actual: "no-store, no-cache"`).
  - The file was restored from a backup and verified by SHA-256 (`bf6b17ea…`, OK).
- `dotnet build TransportManager.sln`: PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS, exit code 0.
- `dotnet test TransportManager.sln --no-build`, on the restored code: PASS, 250/250.
- `npm run build`: NOT RUN in the addendum. No controller, DTO, or `Program.cs` change was made after the Pass 2 run, which passed.
- Artifacts:
  - no `transport-manager-webroot-tests-*` folders or `transport-manager-auth-tests-*` databases remain in `%TEMP%`;
  - all 31 test log files were searched in full, and none contains `Privremena1!`;
  - TRX files are in the session scratchpad.

#### Acceptance criteria status (final for Pass 2)

1. Every `/api/*` response carries `Cache-Control: no-store` and `Pragma: no-cache` (200, 400, 401, 404): PASS.
2. The `[ResponseCache]` attributes are removed and the session assertions still pass: PASS.
3. An unknown `/api` path returns an empty `404` for every method and caller: PASS.
4. `/korisnici` returns `index.html` with `200` and without the `/api` headers: PASS.
5. Static files and `index.html` don't get the `/api` headers: PASS.
6. No `/api` endpoint opts out: PASS. This is now proven by the suite: the antiforgery overwrite test fails under mutation (e), and the reflection test still forbids `[ResponseCache]`.
7. No API contract, status code, or authorization rule changes: PASS. The full suite passes, and `check:api` passed in Pass 2.

#### Remaining issues

The unrelated `TransportManager-be/TransportManager.Api/Properties/launchSettings.json` change is still in the working tree, preserved for the user. Its hash, `f14f01dd…`, is unchanged.

#### Git state

- Branch: `claude/infrastructure-no-store-and-unknown-api-paths`
- Base and HEAD: `069cc5f97446ea00f65ad4202b6ca9ae7c3c53be`
- No commit, push, or merge was performed.

#### Handoff

Ready for review-slice. A new review is required.
