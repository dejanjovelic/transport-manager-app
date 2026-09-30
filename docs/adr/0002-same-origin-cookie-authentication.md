# ADR-0002: Same-Origin ASP.NET Core Identity Cookie Authentication

- Status: Accepted
- Date: 2026-09-27

## Context

The application is an internal web application for a small number of known users. The alternatives considered were cookie authentication and JWT tokens that the frontend would have to store, refresh, and revoke. The frontend and API can be served from the same origin.

The decision affects login, logout, CSRF protection, deployment, and the frontend API client throughout; changing it later would be costly. It is not evident from the prototype without authentication and represents a real trade-off between a simpler secure session and the flexibility of token-based client separation.

## Decision

- ASP.NET Core Identity manages users and sign-in.
- The browser uses a protected `HttpOnly` cookie; JWT is not stored in browser storage.
- The frontend and API run from the same origin.
- State-changing requests use CSRF/anti-forgery protection.
- Production traffic uses HTTPS.
- A session has a sliding inactivity period of 30 minutes, a non-renewable absolute limit of eight hours, and no `Remember me`; detailed user behavior for warnings, continuation, and session loss is defined in `docs/DESIGN.md`.

## Consequences

- Frontend JavaScript does not read the authentication secret.
- Same-origin hosting avoids unnecessary CORS and token-refresh complexity.
- CSRF protection is mandatory for mutations.
- LAN deployment must provide a reliable HTTPS certificate mechanism before production.
- A future independent mobile or third-party client requires a new decision on the authentication protocol.

