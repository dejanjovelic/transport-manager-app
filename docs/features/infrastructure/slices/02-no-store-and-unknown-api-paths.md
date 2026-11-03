# Slice 02 — Every API response is `no-store`, and unknown `/api` paths return 404

## Goal

No API response can be kept by the browser's HTTP cache after sign-out, and a request to an `/api` path that does not exist gets a `404` instead of the frontend's `index.html`.

## What to build

Add the small middleware described in ADR-0007. It sets `Cache-Control: no-store` and `Pragma: no-cache` on every response whose request path starts with `/api/`, through `Response.OnStarting`, so the headers are present however the response is produced: by a controller, the automatic `[ApiController]` `400`, the authentication `401`/`403`, the exception handler, or the unknown-path `404`. It is registered early in the pipeline, before authentication, authorization, exception handling, and the controllers. Then remove the two `[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]` attributes from `AuthenticationController`.

Today `MapFallbackToFile("index.html")` also answers unknown `/api/*` paths with `200` and `index.html`. Change routing so that an unknown `/api/*` path, with any HTTP method and whether or not the caller is signed in, returns an empty `404` carrying the `no-store` headers. The SPA fallback continues to serve `index.html` for every unknown path outside `/api`, so client-side routes such as `/lozinka` and `/korisnici` keep working on reload.

The unknown-path `404` must not depend on the fallback authorization policy: an anonymous request gets `404`, not `401`. Existing endpoints keep their current authorization, so an anonymous request to an existing protected endpoint still gets `401`.

## Acceptance criteria

- Every response to an `/api/*` request carries `Cache-Control: no-store` and `Pragma: no-cache`, including:
  - a successful response of an existing endpoint (for example `GET /api/auth/session`);
  - an automatic `400` `ValidationProblemDetails` response (for example sign-in with missing fields);
  - a `401` from an anonymous request to a protected endpoint;
  - the `404` for an unknown `/api` path.
- The two `[ResponseCache(NoStore = true, ...)]` attributes no longer exist in `AuthenticationController`, and the existing session-endpoint `no-store` assertions still pass.
- `GET`, `POST`, `PUT`, and `DELETE` to an unknown path such as `/api/does-not-exist` return `404` with an empty body, for an anonymous caller and for a signed-in caller, and never return `index.html`.
- A `GET` to an unknown path outside `/api` (for example `/korisnici`) still returns `index.html` with `200`, and does not carry the `no-store` headers from this middleware.
- Static frontend files and `index.html` are not given the `/api` headers.
- No `/api` endpoint opts out of the headers.
- No API contract, status code of an existing endpoint, or authorization rule changes.

## Affected boundaries

- Infrastructure (HTTP pipeline, routing fallback)
- API (response headers of all endpoints)

This is not an implementation checklist.

## Blocked by

- None

## Out of scope

- Cache headers for static files or `index.html`
- The `no-store` assertions for `GET /api/users` and `GET /api/users/{id}`; they belong to user-management Slices 02 and 04, which create those endpoints
- The no-store assertion for a `500` from the exception handler; it belongs to infrastructure Slice 04, which adds the handler
- Any change to the `/openapi` mapping in `Program.cs`
- Any frontend change

## Verification

- Integration tests through `AuthenticationWebApplicationFactory` for each case in the acceptance criteria, including several HTTP methods on an unknown `/api` path for anonymous and signed-in callers.
- Show that removing the middleware registration makes the `400` and `401` header assertions fail.
- Run the full backend test suite and the backend build required by `AGENTS.md`.
- Run `npm run build` to confirm the generated API types are unchanged (`check:api`).

## Source decisions

- `docs/adr/0007-no-store-for-all-api-responses.md`
- `docs/DESIGN.md` — "API response caching", including the unknown `/api/*` path rule (confirmed by the user on 2026-11-03)
- `docs/conversations/2026-11-02-user-management-design-interview.md` — observation of the `index.html` fallback for unknown `/api/*` paths
- `AGENTS.md` §39 — endpoint authorization default
