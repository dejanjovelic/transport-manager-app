# ADR-0001: Modular Monolith with Separate Frontend and Backend Sources

- Status: Accepted
- Date: 2026-09-27

## Context

The repository currently contains only a standalone HTML prototype and project instructions. The target application is intended to be a central web application for a small number of users. The backend alternatives considered were multiple backend projects and a single ASP.NET Core project with clear folder boundaries. The frontend source-layout alternatives considered were mixing frontend sources with the backend and using separate source directories.

The decision is difficult to reverse after the solution structure and deployment automation have been created, is not evident from the prototype alone, and involves a real trade-off between simplicity and stricter physical isolation of layers.

## Decision

One ASP.NET Core backend project and one separate Vite/React/TypeScript frontend project will be used:

```text
TransportManager-be/TransportManager.Api/
TransportManager-fe/
Tests/
TransportManager.sln
```

The backend remains a modular monolith, with layers organized into directories in accordance with the applicable `AGENTS.md` boundaries. Separate `.csproj` projects per layer will not be introduced without a newly confirmed need.

## Consequences

- The frontend and backend can be developed and built separately.
- The production frontend build can be served by ASP.NET Core from the same origin.
- Architectural boundaries depend on discipline and tests rather than compiler boundaries between multiple assemblies.
- A later extraction of layers into multiple projects requires a new material decision.

