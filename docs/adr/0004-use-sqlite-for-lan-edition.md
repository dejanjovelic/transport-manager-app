# ADR-0004: Use SQLite for the First LAN Edition

- Status: Accepted
- Date: 2026-09-28

## Context

The first version is an internal LAN application for no more than six active user accounts, with an expected one to two users actively entering data. The application will later also have a standalone profile for a single computer. SQLite and PostgreSQL were considered.

The choice of database provider affects migrations, deployment, backup, concurrency, and future standalone packaging throughout, so changing it is costly. The decision is not evident without the expected load and deployment context and represents a real trade-off between the simplicity of SQLite and the greater concurrency and operational complexity of PostgreSQL.

## Decision

- The first LAN version uses Entity Framework Core with a SQLite database.
- The SQLite file is accessed only by the ASP.NET Core backend process.
- The SQLite file is not exposed to clients or shared over a network share.
- PostgreSQL is not part of the confirmed stack.

## Consequences

- Deployment and the future standalone edition do not require a separate database service.
- The application must keep transactions short and account for SQLite serializing concurrent writes.
- SQLite uses WAL, a busy timeout of 5 seconds, and no more than two safe automatic retry attempts after the initial attempt.
- Exhausting the retry budget returns `503 Service Unavailable`; the frontend preserves the user's input for manual resubmission.
- The expected small number of active writers is appropriate for the selected provider.
- If the actual load or requirements outgrow SQLite's limitations, migration to another provider requires a new material decision and a data migration plan.

