# Implementation record — Infrastructure Slice 04: Central API exception handling and camelCase validation keys

## Pass 1 - 2026-11-04 - initial

### Implemented

Infrastructure Slice 04 — Central API exception handling and camelCase validation keys.

- Five custom application exceptions under `Services/Exceptions/` (`BadRequestException`, `ForbiddenException`, `NotFoundException`, `ConflictException`, `ServiceUnavailableException`). Each derives from the abstract `ApplicationRejectionException(code, message)`, which exposes `Code`; the Serbian message is `Exception.Message`. No HTTP types live in `Services/`.
- `Controllers/ExceptionHandling/ApiExceptionHandler` implements `IExceptionHandler`. It maps the five exceptions to `400`/`403`/`404`/`409`/`503` with `ApiErrorDto { code, message }`. Any other exception is logged once at Error (with the exception, method, and path) and returns `500` `UNEXPECTED_ERROR` — `Došlo je do neočekivane greške na serveru.` without internal detail. `SQLITE_BUSY` is not mapped. Expected rejections are not logged by the handler.
- Registered with `AddExceptionHandler<ApiExceptionHandler>()`, `AddProblemDetails()`, and `app.UseExceptionHandler()` directly after `ApiNoStoreMiddleware`. No hand-written exception middleware.
- **Confirmed on .NET 10:** `UseExceptionHandler()` without arguments throws at startup (`InvalidOperationException: … Either the 'ExceptionHandlingPath' or the 'ExceptionHandler' property must be set … or configure to generate a 'ProblemDetails' response in 'service.AddProblemDetails()'`). The first build failed in build-time OpenAPI generation with this error. `AddProblemDetails()` with no customisation fixes it; the full suite shows that the existing `ValidationProblemDetails`, `401`, and empty `404` responses are unchanged.
- `SystemTextJsonValidationMetadataProvider` is registered in `ModelMetadataDetailsProviders` (every controller). No custom invalid-model response factory.
- The three authentication request DTOs were converted from positional records to records with `[Required]` init properties (decision below). JSON names, OpenAPI document, and generated frontend types are unchanged.

### Decisions

1. **How to meet the camelCase `errors` criterion when every existing request DTO is a positional record.**
   - Finding: with the provider registered, sign-in with `{}` still returned `Password`, `Username`. A scratch app on .NET 10.0.10 showed: positional record → `Password`, `Username`; `[property: Required]` on record parameters → `InvalidOperationException` (validation metadata must be on the constructor parameter); class with `[Required]` properties → `password`, `username`.
   - Alternatives offered: A) convert the three auth request DTOs to property-based records; B) leave them and amend the slice criterion through planning, recording a DTO-shape rule; C) a custom metadata provider for record constructor parameters.
   - Recommended: A.
   - User's choice: A, with conditions: (1) show the evidence before changing the DTOs; (2) no C# `required` modifier, `[Required]` only, and the `{}` test must show exactly `username` and `password`; (3) keep the `PrintMembers` redaction and its existing tests; (4) record whether `openapi/TransportManager.Api.json` and `api-schema.d.ts` change, and STOP with the diff if they do.
   - Result of the conditions: (1) evidence shown before the change; (2) properties use `[Required]` and `= string.Empty`, no `required`; mutation M6 shows `required` would yield keys `$`, `request`; (3) `PrintMembers` kept verbatim, existing log tests pass, a direct redaction test was added; (4) neither file changed (identical SHA-256), so no STOP.
   - Recorded in `docs/DESIGN.md` → "User-management rejections", under the camelCase-keys bullet.
2. User note at approval: check the actual headers of the `500` and record them; no code change if the only extra header is `Expires: -1`. Result: the `500` carries `Cache-Control: no-store`, `Pragma: no-cache`, and `Expires: -1` (from the framework's own cache-header callback); no other cache headers. No code change; a test pins `Expires: -1`.

### Changed files

Backend (`TransportManager-be/TransportManager.Api/`):
- `TransportManager-be/TransportManager.Api/Services/Exceptions/ApplicationRejectionException.cs` (new) — base type with `Code` and the Serbian message.
- `TransportManager-be/TransportManager.Api/Services/Exceptions/BadRequestException.cs`, `ForbiddenException.cs`, `NotFoundException.cs`, `ConflictException.cs`, `ServiceUnavailableException.cs` (new) — the five exceptions named by the slice.
- `TransportManager-be/TransportManager.Api/Controllers/ExceptionHandling/ApiExceptionHandler.cs` (new) — the global handler.
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs` — registers the metadata provider, the handler, and `AddProblemDetails()`.
- `TransportManager-be/TransportManager.Api/Program.cs` — `app.UseExceptionHandler()` after `ApiNoStoreMiddleware`.
- `TransportManager-be/TransportManager.Api/Services/Dtos/Authentication/SignInRequestDto.cs`, `PasswordChangeRequestDto.cs`, `MandatoryPasswordChangeRequestDto.cs` — positional records → `[Required]` init properties; `PrintMembers` redaction unchanged (Decision 1).

Tests (`Tests/TransportManager.Api.Tests/`):
- `Tests/TransportManager.Api.Tests/Infrastructure/ListLoggerProvider.cs` — adds `Records` (level, category, message, exception); `Entries` unchanged for existing callers.
- `Tests/TransportManager.Api.Tests/Controllers/ExceptionHandling/ApiExceptionHandlerTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Controllers/ApiExceptionHandlingTests.cs` (new).
- `Tests/TransportManager.Api.Tests/Services/RequestDtoRedactionTests.cs` (new) — added because the DTO declarations changed (condition 3).
- `Tests/TransportManager.Api.Tests/Controllers/AdministratorRecoveryTests.cs`, `ApiResponseCachingTests.cs`, `AuthenticationControllerTests.cs`, `MandatoryPasswordChangeTests.cs`, `PasswordChangeTests.cs`, `SessionLifetimeTests.cs`, `SignOutTests.cs` — 16 positional DTO constructions changed to object initializers; no assertion changed.

Documentation:
- `docs/DESIGN.md` — confirmed Decision 1 recorded (design-record update).
- `docs/features/infrastructure/slices/04-api-exception-handling-and-validation-keys.implementation.md` — this record.

Generated files: none changed. `TransportManager-fe/src/api/generated/api-schema.d.ts` was regenerated and is byte-identical (SHA-256 `626b2ff0…6578`).

### Tests added or changed

- `ApiExceptionHandlerTests.Rejection_returns_its_status_with_its_code_and_message_and_is_not_logged_as_error` (theory, 5 cases) — status, `{code, message}` body, `application/json`, no Error log.
- `ApiExceptionHandlerTests.Unexpected_exception_returns_500_without_detail_and_is_logged_once_as_error` — exact `UNEXPECTED_ERROR` body, exactly one Error record carrying the exception and the method and path.
- `ApiExceptionHandlingTests.Unexpected_exception_in_an_authentication_endpoint_returns_the_safe_500_logged_once` — sign-in through a substituted throwing `IAuthenticationService`: `500`, exact body, no marker/exception type/class name in the body, `no-store` + `Pragma`, `Expires: -1`, exactly one new Error in the whole host log, from `ApiExceptionHandler`.
- `ApiExceptionHandlingTests.Exhausted_busy_retries_in_the_password_change_still_return_500_with_the_safe_body` — real write lock, `busyTimeoutSeconds: 1`: `500`, `UNEXPECTED_ERROR` body without SQLite detail, `no-store`, one handler Error carrying a `SqliteException`.
- `ApiExceptionHandlingTests.Automatic_validation_errors_use_the_camel_case_json_request_names` — sign-in with `{}`: `application/problem+json`, `errors` keys exactly `password`, `username`.
- `RequestDtoRedactionTests.String_representation_never_contains_submitted_values` (theory, 3 DTOs).

### Verification performed

All in the repository working tree, on branch `claude/infrastructure-api-exception-handling`.

- Scratch probe `…/scratchpad/keyprobe` (outside the repo): key casing by DTO shape — evidence for Decision 1.
- `dotnet build TransportManager.sln` (final code) — PASS, 0 warnings, 0 errors.
- `dotnet format TransportManager.sln --verify-no-changes` — PASS (exit 0).
- Focused: `--filter "FullyQualifiedName~ApiExceptionHandl"` — PASS 9/9; plus log/credential tests — PASS 20/20; `RequestDtoRedactionTests` — PASS 3/3.
- Mutations (each restored, SHA-256 verified):
  - M1 remove provider registration → camelCase test FAILS (caught).
  - M2 put `exception.Message` in the 500 body → 3 tests FAIL (caught).
  - M3 log at Debug instead of Error → 3 tests FAIL (caught).
  - M4 `ConflictException` → 400 → Conflict theory case FAILS (caught).
  - M5 map `SqliteException` → 503 → busy-retry test FAILS (caught).
  - M6 C# `required` on `SignInRequestDto` → camelCase test FAILS, actual keys `$`, `request` (caught).
  - M7 remove `PrintMembers` → redaction test FAILS (caught).
- Full suite `dotnet test TransportManager.sln --no-build`, 10 runs on one build (shared test infrastructure changed), TRX per run in `…/scratchpad/runs/` — PASS 10/10, each 274/274, 0 failures.
- OpenAPI: `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json` after the DTO change is byte-identical to the pre-change baseline (SHA-256 `3a09bed8…f60a`).
- `npm run generate:api` — PASS; `api-schema.d.ts` unchanged.
- `npm test` — first run FAIL ("7 failed, no tests", environment 100%). It ran concurrently with the 10 backend runs and its failure message was not captured, so it proves nothing either way. Two later captured runs — PASS 164/164 (the final one after the backend runs, on an idle machine). No frontend file changed in this slice.
- `npm run build` (includes `check:api`) — PASS.
- Frontend source inspection: `errors` in `src/` is only React Hook Form state; nothing reads server `errors` keys.
- Artifacts created or overwritten (all ignored): `bin/`/`obj/`; `TransportManager-be/TransportManager.Api/openapi/`; `TransportManager-be/TransportManager.Api/wwwroot/` (frontend build); Serilog files under `TransportManager-be/TransportManager.Api/bin/Debug/net10.0/Logs/` (including today's build-time startup exception from the first, pre-`AddProblemDetails()` build) and `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/`. All 35 log files were searched in full for the test passwords and `internal-detail-marker`: 0 matches. No temporary test databases remained in `%TEMP%`. Left in place.

Verification ran on the final code state; the only later change is the `docs/DESIGN.md` text and this record.

### Acceptance criteria status

1. Five exceptions with code and Serbian message under `Services/Exceptions/` — PASS (files; constructed in `ApiExceptionHandlerTests`).
2. Each maps to 400/403/404/409/503 with `ApiErrorDto` — PASS (rejection theory; M4).
3. Unexpected exception → 500 `UNEXPECTED_ERROR`, logged exactly once, no internal detail, including an auth endpoint — PASS (unit + sign-in integration test; M2, M3).
4. 500 carries `Cache-Control: no-store` and `Pragma: no-cache` — PASS (integration tests; `Expires: -1` also present, as noted).
5. `SQLITE_BUSY` not mapped; exhausted password-change retry → 500 with `UNEXPECTED_ERROR` — PASS (busy-retry test; M5).
6. `errors` keys camelCase (sign-in `{}` → `username`, `password`) — PASS (camelCase test; M1, M6).
7. No endpoint changes status codes; frontend auth handling unchanged — PASS (no controller change; 10× full suite; OpenAPI and generated types identical; `npm test` 164/164).
8. No hand-written exception middleware, no custom invalid-model factory — PASS (diff and grep: only `ApiNoStoreMiddleware` via `UseMiddleware`; no `InvalidModelStateResponseFactory`).

### Scope check

The change stayed inside the slice plus the user-approved DTO conversion (Decision 1), which is a disclosed deviation from the preview. Intentionally left out: moving `AuthenticationService`/`AuthenticationController` to exceptions, `503 DATABASE_BUSY`, user-management codes and attributes, the empty-`403` re-check, moving `ApiErrorDto`, frontend changes, and OpenAPI `500` annotations.

### Remaining issues

- One `npm test` run failed under load with no captured message (see Verification); later captured runs passed.
- The exhausted-retry path logs two Error entries: the retry policy's existing "exhausted its retry budget" and the handler's exception log. They are separate events; the exception itself is logged once.

### Git state

- Branch: `claude/infrastructure-api-exception-handling`.
- Base: `master` at `7913766bbe82a55cd6379c8255cc72ccc70afc41`; HEAD: `7913766bbe82a55cd6379c8255cc72ccc70afc41`.
- The working tree contains only the reported slice changes; there are no unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice.
