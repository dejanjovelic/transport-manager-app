# Slice 04 — Central API exception handling and camelCase validation keys

## Goal

Every API endpoint reports an unexpected server error as a safe `ApiErrorDto`, expected application rejections can be raised as custom exceptions with a stable code and Serbian message, and automatic validation responses name fields exactly as the JSON request does.

## What to build

Add the custom application exceptions under `Services/Exceptions/` named in `docs/DESIGN.md`: `BadRequestException`, `ForbiddenException`, `NotFoundException`, `ConflictException`, and `ServiceUnavailableException`. Each carries a stable code and a Serbian message.

Add `Controllers/ExceptionHandling/ApiExceptionHandler`, implementing the built-in `IExceptionHandler` and running through `UseExceptionHandler()`, without hand-written exception middleware. It maps the custom exceptions to `400`, `403`, `404`, `409`, and `503` with an `ApiErrorDto { code, message }` body. Any other exception is logged once at Error and returns `500` with `ApiErrorDto` `UNEXPECTED_ERROR` — `Došlo je do neočekivane greške na serveru.`, without a stack trace or internal detail. The interview record notes that `UseExceptionHandler()` without arguments may need `AddProblemDetails()` or a handler option on .NET 10. The implementation confirms this.

The handler is global, so an unexpected `500` from the authentication endpoints also gains this body. `AuthenticationService` and `AuthenticationController` keep their result enums and `switch` mapping, and their status codes do not change. The handler does not map `SQLITE_BUSY` itself, so the authentication password endpoints keep their deferred `500`.

Register `SystemTextJsonValidationMetadataProvider` in `ModelMetadataDetailsProviders`, so the keys of `errors` in every automatic `400` `ValidationProblemDetails` are camelCase and match the JSON request names. This applies to every controller. There is no custom invalid-model response factory.

## Acceptance criteria

- `BadRequestException`, `ForbiddenException`, `NotFoundException`, `ConflictException`, and `ServiceUnavailableException` exist under `Services/Exceptions/`, each with a stable code and a Serbian message.
- `ApiExceptionHandler` turns each of them into its status (`400`, `403`, `404`, `409`, `503`) with an `ApiErrorDto` body containing the exception's code and message.
- An unexpected exception from any endpoint, including an authentication endpoint, returns `500` with `ApiErrorDto` `UNEXPECTED_ERROR` and the agreed message. It is logged exactly once, with no stack trace, exception message, or other internal detail in the response.
- A `500` from the handler carries `Cache-Control: no-store` and `Pragma: no-cache`.
- The handler does not map `SQLITE_BUSY`: an exhausted retry in an authentication password endpoint still returns `500`, now with the `UNEXPECTED_ERROR` body.
- The keys of `errors` in an automatic `400` are camelCase JSON names (for example sign-in with missing fields reports `username` and `password`, not `Username` and `Password`).
- No existing endpoint changes its status codes, and the frontend's handling of authentication responses is unchanged.
- No hand-written exception middleware and no custom invalid-model response factory exist.

## Affected boundaries

- API (error responses of all endpoints)
- Application services (exception types)
- Infrastructure (HTTP pipeline)

This is not an implementation checklist.

## Blocked by

- Infrastructure Slice 02 — Every API response is `no-store`, and unknown `/api` paths return 404

## Out of scope

- Moving `AuthenticationService` and `AuthenticationController` to the exception pattern, and moving the password endpoints to `503 DATABASE_BUSY` (deferred infrastructure work)
- Any user-management endpoint, error code, or validation attribute; these start in user-management Slice 04
- The `DATABASE_BUSY` code and how a service turns exhausted retries into `ServiceUnavailableException`; this belongs to user-management Slice 04
- How the empty `403` for a failed acting-administrator re-check is produced; this belongs to user-management Slice 04
- Renaming or moving `ApiErrorDto`
- Frontend changes

## Verification

- Tests of `ApiExceptionHandler` for each custom exception and for an unexpected exception: status, body, and a single Error log, using `ListLoggerProvider`.
- An integration test where an authentication endpoint throws an unexpected exception (through a substituted service in the test factory): `500`, the `UNEXPECTED_ERROR` body, the `no-store` headers, and no internal detail in the body.
- An integration test that the `errors` keys of an automatic `400` from an existing endpoint are camelCase. Show that removing the metadata provider registration makes it fail.
- Confirm in the frontend source that no code depends on PascalCase `errors` keys, and run `npm test`.
- Run the full backend test suite and the backend build; run `npm run generate:api` and `npm run build` to confirm whether the generated types change, and record the result.

## Source decisions

- `docs/DESIGN.md` — "API error handling"
- `docs/DESIGN.md` — "User-management rejections" (camelCase keys, `SystemTextJsonValidationMetadataProvider`, no custom response factory)
- `docs/adr/0007-no-store-for-all-api-responses.md` — a `500` from the exception handler carries `no-store`
- `AGENTS.md` §11, §12 — exceptions and centralized exception handling
- `docs/conversations/2026-11-02-user-management-design-interview.md` — note on `UseExceptionHandler()` and `AddProblemDetails()`
- Planning decision (user, 2026-11-03): this work is its own slice before the first user-management write
