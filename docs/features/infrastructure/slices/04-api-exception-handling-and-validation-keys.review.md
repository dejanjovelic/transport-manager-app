# Review record — Infrastructure Slice 04: Central API exception handling and camelCase validation keys

## Review 1 - 2026-11-04 - ACCEPT

- Base commit: `7913766bbe82a55cd6379c8255cc72ccc70afc41` (`master`); HEAD: `7913766bbe82a55cd6379c8255cc72ccc70afc41`. The slice is uncommitted in the working tree.
- Implementation record reviewed: Pass 1 - 2026-11-04 - initial.
- User-supplied manual evidence (after Pass 1): successful sign-in, then a wrong password, shows the same message as before. Voluntary password change works, and sign-in with the new password works. `--recover-admin` works, followed by sign-in and the mandatory password change.

### Verdict

**ACCEPT.** All eight acceptance criteria are met. The handler, the exception types, the metadata-provider registration, and the DTO conversion match the slice and `docs/DESIGN.md`. I rebuilt the code and ran the suite 10 times in an isolated copy. I also ran four mutations of my own and probed the logs. The user's manual checks cover the authentication flows at runtime. No blocking findings remain.

Limitation: no one has triggered a real unexpected `500` in a running production-mode server with Serilog. That path is covered only by `WebApplicationFactory` tests with a Trace-level test logger factory in place of Serilog. Both run the same pipeline, so the remaining risk is low.

### Findings

Required findings: **None.**

Open decisions: **None.**

Optional improvements:

- **P3 — Completion record count is inaccurate.** The record says "16 positional DTO constructions changed". The diff contains 13 (13 removed, 13 added, across 7 files). No assertion changed, as claimed. Correct the count only if the record is amended for another reason.
- **Note (no action) — pipeline order is not pinned by a test.** If `UseExceptionHandler()` is moved before `ApiNoStoreMiddleware`, all tests still pass (mutation R4). The behavior is also still correct, because the no-store `OnStarting` callback is registered before the throw and `Response.Clear()` does not remove it. No change is needed.

### Acceptance criteria

1. **Five exceptions under `Services/Exceptions/`, each with a stable code and Serbian message: PASS.** `ApplicationRejectionException(code, message)` exposes `Code`; `Message` is the Serbian text. Five sealed subclasses exist. `Services/` contains no HTTP types. Tested by the rejection theory in `ApiExceptionHandlerTests`.
2. **Each maps to `400`/`403`/`404`/`409`/`503` with an `ApiErrorDto` body: PASS.** `ApiExceptionHandler.cs` switches on the type. The theory checks status, exact `{code, message}`, `application/json`, and no Error log. The implementer's mutation M4 reports the theory catches a wrong mapping (not reproduced).
3. **Unexpected exception returns `500` `UNEXPECTED_ERROR`, logged exactly once, with no internal detail, including from an authentication endpoint: PASS.**
   - The unit test checks the exact body and a single Error that carries the exception.
   - The integration test swaps in a throwing `IAuthenticationService` and calls sign-in. It checks the exact body, that the marker, exception type, and class name are absent, and that exactly one new Error appears in the whole host log.
   - My probe at Trace level showed that the handler's entry is the only Error or Warning that carries the exception. The framework's `ExceptionHandlerMiddleware` does not log it again.
   - Mutations R2 (remove `AddExceptionHandler`) and R3 (remove `UseExceptionHandler`) both make the integration tests fail.
4. **The `500` carries `Cache-Control: no-store` and `Pragma: no-cache`: PASS.** Both integration tests check these headers. `Expires: -1` comes from the framework and is pinned by a test. ADR-0007 is satisfied.
5. **`SQLITE_BUSY` is not mapped, and an exhausted password-change retry returns `500` with `UNEXPECTED_ERROR`: PASS.**
   - The handler has no `SqliteException` case.
   - The busy-retry test takes a real write lock and checks the `500`, the safe body without SQLite detail, the no-store headers, and a single handler Error carrying `SqliteException`.
   - The probe showed one more Error from `SqliteBusyRetryPolicy`. It is a pre-existing message without an exception, and the record discloses it.
6. **`errors` keys are camelCase: PASS.**
   - Sign-in with `{}` returns `application/problem+json` with keys exactly `password` and `username`.
   - Mutation R1 (remove the provider) makes the test fail, which I reproduced.
   - Positional records need the DTO conversion, which the user approved (Decision 1) and DESIGN.md now records. I did not independently reproduce the scratch-probe evidence for that need, but mutation R1 confirms the test depends on the provider.
7. **No endpoint changes its status codes, and frontend authentication handling is unchanged: PASS.**
   - No controller or service file changed.
   - The full suite passed 10 of 10 runs, with 274/274 tests each time.
   - The OpenAPI document built from the base commit and from the slice is byte-identical (SHA-256 `3a09bed8…f60a`). The tracked `api-schema.d.ts` is unchanged.
   - In the frontend source, only `PasswordChangePage` reads a response body, and only on `400` (`code`, `message`). It never reads server `errors` keys or a `500` body.
   - The user's manual checks confirm the sign-in, wrong-password, password-change, and recover-admin flows.
8. **No hand-written exception middleware and no custom invalid-model factory: PASS.** The diff adds only `AddExceptionHandler`, `AddProblemDetails`, and `UseExceptionHandler()`. There is no `InvalidModelStateResponseFactory`.

### Tests and verification

What the tests prove:

- The handler's mapping, response bodies, and logging are tested in isolation.
- The real pipeline is tested end to end: unexpected `500` from an authentication endpoint, busy-retry `500`, and the camelCase validation keys.
- Credential redaction in `ToString()` is tested after the DTO change.
- The extension of `ListLoggerProvider` keeps `Entries` the same for existing callers.

What they do not prove:

- A `500` produced by a real Serilog-hosted process (see Verdict).
- A rejection exception thrown from a real endpoint. None exists yet; that starts with user management.

Independently reproduced (in an isolated copy of the working tree under the session scratchpad, without `bin`, `obj`, `node_modules`, or `.git`):

- `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
- `dotnet format --verify-no-changes`: exit 0.
- Full suite, `--no-build`, 10 runs: 10 of 10 passed, 274/274 each.
- The OpenAPI document was built from `git archive HEAD` in a second copy. Its hash matches the slice build.
- Mutations: R1 (provider removed) was caught by the camelCase test. R2 (handler registration removed) and R3 (`UseExceptionHandler` removed) were each caught by 2 integration tests. R4 (pipeline order swapped) survived, which is harmless (see Note). Every file was restored and checked with `cmp`.
- Log probe: in both `500` tests, the only Error that carries the exception is from `ApiExceptionHandler`.

Reported by the implementer but not independently confirmed:

- Mutations M2 through M7.
- The scratch key-casing probe.
- `npm run generate:api`, `npm test` (164/164), and `npm run build`. The frontend did not change, and the generated types are unchanged, which I confirmed indirectly through the identical OpenAPI document.
- The search of the log files for the test passwords.

Required checks not run: none are missing. The frontend `npm` checks rely on the implementer's report.

Artifacts: the isolated copies, with their `bin`, `obj`, `openapi`, test logs, and any test databases, were created under the scratchpad and deleted afterwards. Nothing was written to the repository except this review record. I did not check `%TEMP%` for leftover test databases from the isolated runs.

### Scope assessment

The work stayed within the slice. The conversion of the three authentication request DTOs is necessary supporting work to meet criterion 6. The user approved it, and DESIGN.md records it. It changes neither JSON names nor the OpenAPI document. The 13 test construction edits follow from that conversion. The extension of `ListLoggerProvider` supports the required log assertions. Everything declared out of scope was left out.

### Completion-report assessment

These claims are accurate: the changed-file set (it matches `git status`), the build, format, and suite results, the OpenAPI hash, the frontend inspection, the `500` headers, the second Error on the busy-retry path, and the scope. The record reports the base branch as `master`, which matches the local branch list. One claim is inaccurate: the record counts "16" DTO constructions, but the diff has 13. It is minor.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 04, Review 1

Include:

```
TransportManager-be/TransportManager.Api/Controllers/ExceptionHandling/ApiExceptionHandler.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/ApplicationRejectionException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/BadRequestException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/ConflictException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/ForbiddenException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/NotFoundException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/ServiceUnavailableException.cs
TransportManager-be/TransportManager.Api/Program.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/SignInRequestDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/PasswordChangeRequestDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/MandatoryPasswordChangeRequestDto.cs
Tests/TransportManager.Api.Tests/Controllers/ApiExceptionHandlingTests.cs
Tests/TransportManager.Api.Tests/Controllers/ExceptionHandling/ApiExceptionHandlerTests.cs
Tests/TransportManager.Api.Tests/Services/RequestDtoRedactionTests.cs
Tests/TransportManager.Api.Tests/Infrastructure/ListLoggerProvider.cs
Tests/TransportManager.Api.Tests/Controllers/AdministratorRecoveryTests.cs
Tests/TransportManager.Api.Tests/Controllers/ApiResponseCachingTests.cs
Tests/TransportManager.Api.Tests/Controllers/AuthenticationControllerTests.cs
Tests/TransportManager.Api.Tests/Controllers/MandatoryPasswordChangeTests.cs
Tests/TransportManager.Api.Tests/Controllers/PasswordChangeTests.cs
Tests/TransportManager.Api.Tests/Controllers/SessionLifetimeTests.cs
Tests/TransportManager.Api.Tests/Controllers/SignOutTests.cs
docs/DESIGN.md
docs/features/infrastructure/slices/04-api-exception-handling-and-validation-keys.implementation.md
docs/features/infrastructure/slices/04-api-exception-handling-and-validation-keys.review.md
```

Exclude: the ignored build and runtime artifacts (`bin/`, `obj/`, `TransportManager.Api/openapi/`, `wwwroot/`, and the Serilog logs under `bin/`). The working tree contains no unrelated or unexpected tracked changes.

Suggested message:

```
feat(infrastructure): central API exception handling and camelCase validation keys

- ApiExceptionHandler (IExceptionHandler via UseExceptionHandler) maps
  BadRequest/Forbidden/NotFound/Conflict/ServiceUnavailable exceptions to
  400/403/404/409/503 ApiErrorDto; anything else is logged once and returns
  500 UNEXPECTED_ERROR without internal detail. SQLITE_BUSY is not mapped.
- AddProblemDetails() is required by UseExceptionHandler() on .NET 10.
- SystemTextJsonValidationMetadataProvider makes automatic 400 error keys
  camelCase; auth request DTOs become [Required] property records so the
  provider applies (password redaction kept).
```
