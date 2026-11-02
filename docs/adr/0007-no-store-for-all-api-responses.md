# ADR-0007: Send `Cache-Control: no-store` on Every API Response

- Status: Accepted
- Date: 2026-11-02

## Context

Every `/api` response in TransportManager carries private data: sessions, user accounts with email and phone, and later vehicles, trips, and expenses with driver names and phones. The frontend already caches API data in TanStack Query memory, which is cleared on logout. The browser's HTTP cache is not cleared on logout, so a stored response could survive sign-out on a shared Windows profile, for example through Back or the disk cache.

Before this decision, `no-store` was set per action with `[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]`, only on the two session endpoints in `AuthenticationController`. Two alternatives were considered:

- A per-controller or per-action attribute. Every future controller would have to remember it. It is also an action filter, so responses that short-circuit before it runs, such as the automatic `400` `ValidationProblemDetails` from `[ApiController]`, an authentication `401`, or a `500` from the exception handler, would not get the header.
- One middleware for all of `/api`. It covers every response, including rejections and errors, and needs no per-feature action.

The decision is cross-cutting, applies to every current and future API feature, and is not evident from any single controller.

## Decision

- A small middleware sets `Cache-Control: no-store` and `Pragma: no-cache` on every response whose request path starts with `/api/`, through `Response.OnStarting`, so the headers are applied regardless of how or where the response is produced.
- It is registered early in the pipeline, before authentication, authorization, the exception handler's responses, and the controllers.
- The two `[ResponseCache(NoStore = true, ...)]` attributes in `AuthenticationController` are removed once the middleware covers those endpoints.
- No `/api` endpoint opts out. Static frontend files and `index.html` are outside this rule.

## Consequences

- Browsers and intermediaries never store API responses; client-side caching is only TanStack Query memory, which logout clears.
- New controllers need no caching attribute.
- Integration tests must show that `GET /api/users`, `GET /api/users/{id}`, a `400` validation response, and a `401` all carry `no-store`. The existing session-endpoint assertion keeps passing through the middleware.
- An `/api` endpoint that must be cacheable in the future requires a new decision that amends this ADR.
