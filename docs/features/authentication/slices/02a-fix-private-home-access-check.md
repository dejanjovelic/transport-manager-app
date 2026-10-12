# Slice 02a — Fix the private home access check

## Goal

A user with a valid normal session sees the private home page without a false "content unavailable" error.

## Problem

Defect introduced in Slice 02 and found during Slice 04 implementation:

- `PrivateHomePage` runs the `["application-access"]` query with `verifyNormalAccess` as its query function.
- `verifyNormalAccess` calls `GET /api/application/access` (`204 No Content`) and resolves `undefined`.
- TanStack Query v5 rejects `undefined` query data ("Query data cannot be undefined"), so the query always ends in the error state.
- As a result, every normal session shows "Privatni sadržaj trenutno nije dostupan.", even when the server confirmed access.
- Existing frontend tests did not catch it because they mock `verifyNormalAccess` and, since Slice 04, seed the query data.

## What to build

Make the private home access check reflect the real server answer: success when the server confirms normal-session access, and the existing alert only when access is genuinely not confirmed.

## Acceptance criteria

- With a valid normal session and a `204` from `GET /api/application/access`, the private home page shows no "Privatni sadržaj trenutno nije dostupan." alert.
- When the access check fails (for example `403`, `500` or a network error), the existing alert is shown.
- No "Query data cannot be undefined" error (or any other TanStack Query data error) is produced during a successful check.
- Slice 04 behavior is unchanged: logout still clears all private query data, and the access query runs again after a new sign-in.
- The backend contract of `GET /api/application/access` is unchanged.

## Affected boundaries

- Frontend private home page and its API helper
- Frontend tests

This is not an implementation checklist.

## Blocked by

- Slice 02 — Sign in and establish the correct session state (defect origin)
- Slice 04 — Log out securely (merged; its tests must keep passing)

## Out of scope

- Any new private content on the home page
- Changes to authorization policies or the access endpoint
- The global 401 handling, session expiry and the remaining Slice 05–07 items

## Verification

- At least one frontend test must exercise the real `verifyNormalAccess` → query path without seeding `["application-access"]` and without mocking `verifyNormalAccess` itself (mock only the HTTP layer). This test must fail on the current code before the fix (show the red run).
- Cover success (no alert) and failure (alert) through that real path.
- Assert that no `console.error` from TanStack Query occurs in the success case.
- Re-run the Slice 04 sign-out tests unchanged.
- Run `npm run lint`, `npm test`, `npm run build` (includes `check:api`) and, because the generated API types are checked, confirm `api-schema.d.ts` is unchanged.

## Source decisions

- `docs/features/authentication/slices/02-sign-in-and-establish-session-state.md`
- `docs/features/authentication/slices/04-log-out-securely.review.md` — Optional note and the implementation record's Remaining issue 1
- `AGENTS.md` — Frontend Technology Stack; Verification
