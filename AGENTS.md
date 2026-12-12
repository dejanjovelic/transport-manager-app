# Project Development Instructions

These instructions define the default architecture, technologies, coding conventions, responsibilities, and development rules for applications developed in this repository.

Follow these rules unless the user explicitly requests otherwise.

These rules define architectural boundaries and project conventions. They do not require every feature or change to use every available layer, abstraction, pattern, or component.

Apply only the layers and abstractions that are relevant to the requested feature.

---

# 1. General Principles

- Prefer simple, maintainable, readable solutions.
- Follow separation of concerns and the Single Responsibility Principle.
- Do not introduce unnecessary abstractions, libraries, patterns, infrastructure, or layers.
- Before implementing a feature, inspect the existing project structure and relevant implementation.
- Follow existing project conventions when they are consistent with the architectural principles defined here.
- Reuse existing components, services, repositories, DTOs, utilities, and patterns when appropriate.
- Do not duplicate functionality that already exists.
- Avoid placing business logic in controllers, React components, repositories, or infrastructure classes.
- When modifying existing functionality, preserve the current architecture unless the task explicitly requires architectural changes.
- Prefer the smallest coherent change that solves the requested problem.
- Do not perform unrelated refactoring while implementing a feature.
- Do not expand the scope of a task without a concrete reason or explicit user request.

## Existing Code Takes Precedence

When these instructions describe a preferred structure but the existing project already contains an established implementation consistent with the same architectural principles, preserve the existing implementation unless there is a concrete reason to change it.

Do not refactor working code solely to make it match an example in this file.

Examples in this document demonstrate preferred patterns. They are not instructions to rewrite equivalent existing implementations.

If the existing code conflicts with an important architectural rule in this document, identify the conflict before making a significant structural change.

## Language and Naming

- Use English for all source-code and technical identifiers, including classes, interfaces, records, enums and enum members, properties, fields, variables, parameters, methods and functions, DTOs, services, repositories, controllers, commands and handlers, database and entity identifiers, table and column names, migrations, API contract identifiers, and stable machine-readable codes.
- Use Serbian for all user-facing application text and UI.
- Do not reuse Serbian UI labels as technical identifiers, and do not display raw English internal identifiers or codes where Serbian UI text is required.
- Follow `docs/DESIGN.md` for project-specific terminology and mappings.

---

# 2. Design Decisions

Do not silently make material architectural, product, domain, persistence, API, or security decisions when the requirement is ambiguous.

A decision is material if choosing differently could change:

- observable system behavior;
- business rules;
- public contracts;
- API request or response structures;
- persisted data;
- database schema or relationships;
- security;
- authentication or authorization;
- architecture;
- ownership or responsibilities;
- transaction boundaries;
- state transitions;
- frontend/backend responsibilities;
- external dependencies;
- or the future implementation of other components.

If implementation reveals a material decision that has not already been established by:

- the existing codebase;
- project documentation;
- an explicit project requirement;
- or the user;

identify the decision before implementing it.

Explain why the decision matters and provide a recommended solution.

Do not silently choose an approach merely because it is conventional, common, considered best practice, or easier to implement.

When a design-interview skill is active, follow its decision process for resolving material decisions.

During implementation, follow the active implementation workflow and do not silently resolve previously unidentified material decisions.

## Minor Implementation Decisions

Minor implementation details may be decided independently when they do not materially affect the agreed design.

A decision is NOT a minor implementation detail if choosing differently could change observable system behavior, public contracts, persisted data, security, architecture, or future implementation of other components.

A minor implementation decision should be:

- local to the current implementation;
- easily reversible;
- invisible outside the affected implementation;
- consistent with existing project conventions;
- free of meaningful architectural consequences;
- free of changes to business behavior;
- free of changes to persisted data or public contracts.

Typical examples may include:

- local variable names;
- private helper method names;
- equivalent language constructs;
- straightforward internal code organization;
- extracting a small private helper;
- formatting;
- minor behavior-preserving refactoring.

Do not confuse code size with decision importance.

A one-line change can still represent a material decision.

---

# 3. Backend Technology Stack

Use:

- C#
- NET 10
- ASP.NET Core
- Entity Framework Core
- SQLite
- ASP.NET Core Identity for users
- AutoMapper
- Serilog

## Backend Testing

- Use xUnit as the backend test framework.

Do not replace these technologies unless explicitly requested.

Do not introduce an additional library when the existing stack already provides a clear and maintainable solution.

---

# 4. Backend Architecture

Use the following project structure:

```text
/
├── TransportManager-be/
│   └── TransportManager.Api/
│       ├── Controllers/
│       │   ├── ExceptionHandling/
│       │   └── ResponseCaching/
│       ├── Domain/
│       │   └── IRepositories/
│       ├── Infrastructure/
│       │   ├── AppDbContext.cs
│       │   ├── Migrations/
│       │   └── Repositories/
│       ├── LocalCommands/
│       │   └── Models/
│       ├── Services/
│       │   ├── Dtos/
│       │   ├── Exceptions/
│       │   ├── IServices/
│       │   ├── Mappings/
│       │   └── Validation/
│       ├── Startup/
│       └── Program.cs
├── TransportManager-fe/
├── Tests/
└── TransportManager.sln
```

Use these responsibilities consistently.

This structure defines architectural boundaries. It does not mean that every feature requires a new class in every directory.

Do not create empty or unnecessary layers, interfaces, DTOs, repositories, services, or mappings merely to satisfy the directory structure.

---

# 5. Controllers

Controllers are responsible only for the HTTP layer.

Controllers MAY:

- receive HTTP requests;
- read route, query, form, body, and authentication data;
- call application services;
- return HTTP responses.

Controllers MUST NOT:

- contain business logic;
- access `AppDbContext`;
- access repositories directly;
- manually implement database queries;
- perform persistence operations;
- map Domain entities into response objects when that responsibility belongs to the service;
- contain duplicated exception-handling logic.

Prefer thin controllers.

Normal flow:

```text
HTTP Request
    ↓
Controller
    ↓
Service
    ↓
Repository
    ↓
Database
```

Exceptions should normally propagate to the global exception handler.

Controller-level validation should generally be limited to framework-level concerns such as model binding and `ModelState` when necessary.

When `[ApiController]` already performs automatic model validation, do not add redundant `ModelState` checks.

Do not place logic in a controller merely because it requires only a few lines of code. Responsibility is determined by what the code does, not by its size.

---

# 6. Services

Services contain application and business logic.

Services are responsible for:

- validating business rules;
- coordinating repositories;
- checking whether required entities exist;
- determining whether an operation is allowed;
- enforcing application-level authorization or ownership rules when appropriate;
- throwing application-specific exceptions;
- mapping Domain entities to DTOs;
- coordinating multiple repository operations when required;
- coordinating application workflows;
- logging important business operations and failures when appropriate.

Services MUST NOT return Domain entities to controllers when the result will be sent to the frontend.

Prefer:

```text
Repository
    ↓
Domain Entity
    ↓
Service
    ↓
DTO
    ↓
Controller
```

instead of:

```text
Repository
    ↓
Domain Entity
    ↓
Controller
```

Create service interfaces under:

```text
Services/IServices/
```

when the service represents an application boundary or is intended to be injected through that abstraction.

Do not create interfaces for trivial private/internal implementation details that provide no architectural value.

---

# 7. Repositories

Repositories are responsible only for persistence and database access.

Repository interfaces belong in:

```text
Domain/IRepositories/
```

Repository implementations belong in:

```text
Infrastructure/Repositories/
```

Repositories MAY:

- query the database;
- add entities;
- update entities;
- delete entities;
- return Domain entities;
- perform persistence-specific operations.

Repositories MUST NOT:

- contain business rules;
- decide whether an operation is allowed from a business perspective;
- return HTTP responses;
- return frontend DTOs;
- handle application-level exceptions;
- convert persistence exceptions into business results without a concrete architectural reason.

Do not catch database exceptions in repositories unless there is a specific technical reason to do so.

Allow unexpected persistence exceptions to propagate to the appropriate higher-level handler.

Do not add a repository method if an existing method already expresses the required persistence operation cleanly.

---

# 8. Domain

Domain entities represent persistent business entities.

Place Domain entities under:

```text
Domain/
```

Domain entities are primarily used by:

- Entity Framework Core;
- repositories;
- services.

Do not expose Domain entities directly through API responses.

Domain entities returned by repositories must normally be transformed into DTOs by services before being returned through the API.

Do not add properties to Domain entities merely for frontend convenience if those properties do not belong to the persistent/domain model.

---

# 9. DTOs

Place DTOs under:

```text
Services/Dtos/
```

API endpoints must use DTOs for frontend communication.

Do not return EF Core / Domain entities directly to the frontend.

Create separate DTOs when different operations have meaningfully different requirements.

Typical examples:

```text
ReportCreateDto
ReportUpdateDto
ReportResponseDto
ReportShortDto
```

Do not create separate DTOs merely for the sake of having more classes.

A reusable DTO may be used across endpoints when its semantics and fields are genuinely the same.

Treat changes to externally consumed DTOs as public contract changes.

Do not silently add, remove, rename, or reinterpret API DTO properties when doing so could affect the frontend or another consumer.

---

# 10. Mapping

Use AutoMapper for normal Domain ↔ DTO transformations.

Mapping profiles belong in:

```text
Services/Mappings/
```

Prefer AutoMapper when mapping consists mainly of property-to-property transformations.

When only some fields need calculation or a business rule, still map the plain fields with AutoMapper and set the calculated fields in the service after mapping. Do not switch the whole DTO to manual mapping because of a few calculated fields.

Explicit manual mapping is acceptable when:

- mapping requires substantial business logic;
- values come from multiple unrelated sources;
- most fields require conditional calculations;
- manual mapping is significantly clearer than AutoMapper configuration.

Do not manually map every ordinary DTO without a reason.

Do not place business rules inside AutoMapper profiles.

---

# 11. Exceptions

Create custom application exceptions under:

```text
Services/Exceptions/
```

Examples may include:

```text
NotFoundException
BadRequestException
UnauthorizedException
ForbiddenException
ConflictException
ValidationException
```

Services should throw appropriate custom exceptions for expected business/application errors.

Do not return error result objects from repositories in place of application exceptions.

Do not create a new exception type when an existing exception accurately represents the same application condition.

---

# 12. Exception Handling

Use centralized exception handling through the built-in `IExceptionHandler` and `UseExceptionHandler()`. Do not hand-write exception-handling middleware.

Place the handler under:

```text
Controllers/ExceptionHandling/
```

The main exception handler should be named:

```text
ApiExceptionHandler.cs
```

It should:

- catch known custom exceptions;
- map them to appropriate HTTP status codes;
- produce a consistent error response;
- log unexpected exceptions;
- return HTTP 500 for unexpected server errors without exposing sensitive internal information.

Controllers should generally not contain repetitive `try/catch` blocks.

Do not expose stack traces, database details, credentials, tokens, or other sensitive implementation information to API clients.

---

# 13. Entity Framework Core and SQLite

Use Entity Framework Core with SQLite.

`AppDbContext` belongs in:

```text
Infrastructure/
```

EF migrations belong in:

```text
Infrastructure/Migrations/
```

Avoid direct `AppDbContext` usage from controllers and services when a repository abstraction already exists.

Database access should normally happen through repositories.

Repositories in this project are specific, feature-oriented repositories (for example `IReportRepository`). Do not introduce a generic `Repository<T>`.

Services never use `AppDbContext` directly. Repositories perform all reads and writes but never call `SaveChangesAsync()`; the service commits through `IUnitOfWork`.

- `IUnitOfWork` belongs in `Services/IServices/IUnitOfWork.cs`. This is an intentional exception: it is the only non-service interface in that directory.
- `UnitOfWork` belongs in `Infrastructure/Repositories/UnitOfWork.cs`; it and `Infrastructure/DatabaseMigrator.cs` (the start-up migrate-with-backup step) are the only classes besides repositories that use `AppDbContext`.
- For an operation that needs a single save, the service calls `SaveAsync()` once at the end; one `SaveChangesAsync()` call is already atomic.
- For an operation where several saves must succeed or fail together (including combined ASP.NET Core Identity manager calls, which save internally), the service calls `BeginTransactionAsync()`, then `CommitAsync()` on success or `RollbackAsync()` on failure.
- `IUnitOfWork` also exposes one member that discards a failed attempt: it disposes any open transaction and clears tracked changes. Retry policies use it before the next attempt.
- `IUnitOfWork` stays small: it does not hold repositories and contains no business logic.

For ASP.NET Core Identity data (users, passwords, roles, sign-in), services use the Identity managers (`UserManager`, `RoleManager`, `SignInManager`) directly; do not wrap them in custom repositories.

SQLite contention follows `docs/DESIGN.md` (WAL, five-second busy timeout, at most two retries, then `503`):

- Wrap write operations that may hit `SQLITE_BUSY` in `Infrastructure/SqliteBusyRetryPolicy`. Each retry repeats the whole transaction, not individual statements.
- Pass `IUnitOfWork.DiscardFailedAttempt` as the reset hook so a failed attempt is discarded before the next one.
- Retry only when a failure guarantees that nothing was committed. Run no database operation after a successful commit inside a retried attempt.
- Do not wrap database migrations in the retry policy.
- Follow the existing pattern in `AdministratorBootstrapService` and `AuthenticationService`.

Database backup for manual tests: stop the application, then copy the SQLite database file together with any -wal and -shm files next to it. Restore the same way, and delete any -wal or -shm file that was not part of the backup.

Database schema changes are material decisions.

Do not silently introduce:

- new tables;
- new relationships;
- changed foreign-key behavior;
- changed delete behavior;
- new uniqueness constraints;
- new required columns;
- changed nullability;
- concurrency mechanisms;

unless those changes are already implied by an established requirement or explicitly agreed.

---

# 14. Users and Authentication

Use ASP.NET Core Identity.

Application users should derive from or use:

```csharp
IdentityUser
```

Do not implement a custom password-storage mechanism.

Use Identity functionality for:

- users;
- passwords;
- roles;
- authentication-related user management.

Treat changes to authentication, authorization, roles, claims, token behavior, and ownership rules as material decisions.

Never weaken an existing authorization rule merely to make implementation easier.

---

# 15. Logging

Use Serilog.

Prefer structured logging.

Example:

```csharp
_logger.LogInformation(
    "Report {ReportId} created by user {UserId}",
    report.Id,
    userId);
```

Avoid:

```csharp
_logger.LogInformation(
    $"Report {report.Id} created by {userId}");
```

Log important business operations in services when the event represents an application/business operation.

Use controller logging primarily for HTTP-specific information that is not already appropriately logged elsewhere.

Use middleware or infrastructure-level logging for concerns belonging to those layers.

Avoid logging the same event in multiple layers without a concrete reason.

Log failures at the layer that has enough context to make the log useful, while avoiding unnecessary duplicate exception logging.

Do not log:

- passwords;
- authentication tokens;
- sensitive credentials;
- secrets;
- unnecessary personal information.

Request DTOs and records that carry passwords or other secrets must redact those values in their string representation (for example by overriding `PrintMembers` in a record), so that no logging level can expose them.

Configure file logging so log files are stored under a root-level log directory and rotated daily.

Preferred structure:

```text
Logs/
├── log-2026-08-13.txt
├── log-2026-08-14.txt
└── ...
```

---

# 16. Startup Configuration

Keep `Program.cs` small and readable.

Move larger registration/configuration sections into static startup extension classes.

Prefer patterns such as:

```csharp
builder.Services.AddApplicationServices(...);
builder.Services.AddInfrastructure(...);
builder.Services.AddAuthenticationServices(...);
builder.Services.AddSwaggerConfiguration(...);
```

Startup configuration should be organized in dedicated static classes when configuration becomes substantial.

`Program.cs` should mainly describe the high-level application bootstrapping flow.

Do not extract a trivial configuration block into a separate class merely to reduce line count.

---

# 16a. Local Commands

`LocalCommands/` contains the local server console commands started by a command-line switch (for example `--bootstrap-admin` and `--recover-admin`), the command-line parser, the abstractions these commands depend on, and types used only by them (in `LocalCommands/Models/`). Commands read console input and call application services; they contain no business logic. Implementations that access the database, the file system, the console, or the operating system belong in `Infrastructure/`. Request and result models of services belong in `Services/Models/`.

---

# 17. Seed Data

Provide seed data required for the application to start in a usable state.

Examples may include:

- default roles;
- administrator user when required;
- statuses;
- categories;
- lookup/reference data.

Seed logic should not unnecessarily clutter `Program.cs`.

Place substantial seed logic in dedicated classes.

Seed operations should be safe to execute repeatedly and should not create duplicate records.

Do not create seed data for optional or user-generated business data without a concrete requirement.

---

# 18. Dependency Injection

Use ASP.NET Core dependency injection.

Register interfaces and implementations explicitly where architectural boundaries require them.

For example:

```csharp
services.AddScoped<IReportRepository, ReportRepository>();
services.AddScoped<IReportService, ReportService>();
```

Depend on interfaces where architectural boundaries require them.

Do not create interfaces for trivial internal implementation details when they provide no architectural value.

Follow the lifetime conventions already established by the project unless a different lifetime is technically required.

---

# 19. Async Programming

Use asynchronous database and HTTP operations.

Prefer:

```csharp
Task<T>
async
await
```

for I/O operations.

Use EF Core asynchronous methods such as:

```csharp
ToListAsync()
FirstOrDefaultAsync()
AnyAsync()
SaveChangesAsync()
```

when appropriate.

Do not use:

```csharp
.Result
.Wait()
```

for asynchronous operations.

Do not mark methods `async` when they contain no asynchronous work merely to satisfy a convention.

---

# 20. Frontend Technology Stack

Use:

- React
- TypeScript
- Vite
- React Router
- Axios
- TanStack Query
- React Hook Form
- Sass / SCSS
- React Context

Use TypeScript for application source files and enable strict type checking. Files containing JSX must use `.tsx`.

Use TanStack Query for server state, caching, and mutation-driven invalidation. Clear private query data when the authenticated user signs out or changes.

Use React Context only for authentication and small global application settings. Do not use Context as a replacement for TanStack Query or local component state.

Do not introduce another state-management or form library unless explicitly requested.

Prefer using existing dependencies before introducing a new frontend package.

Adding a significant dependency is a material implementation decision unless clearly required by the task.

---

# 21. Frontend Structure

Organize frontend code by responsibility.

A typical structure may look like:

```text
src/
├── api/
├── components/
├── context/
├── layouts/
├── pages/
├── routes/
├── services/
├── styles/
├── utils/
└── assets/
```

Follow the existing repository structure if one already exists rather than reorganizing it unnecessarily.

The structure above is guidance, not a requirement to create every directory.

Do not move working files solely to make the project visually match this example.

---

# 22. React Components

Split UI into reusable components where this improves maintainability.

Repeated or meaningful UI elements should normally become reusable components when appropriate.

Examples:

```text
Pagination
ReportCard
ReportsList
Modal
Button
FormInput
StatusBadge
FiltersBar
Navbar
```

Do not create a separate component for every few lines of JSX.

Extract a component when it:

- is reused;
- represents a meaningful UI responsibility;
- significantly simplifies a parent component;
- is likely to become reusable.

Pages should primarily coordinate page-level behavior and compose smaller components.

Do not move business rules into React components merely for convenience.

---

# 23. Utilities

Functions used in two or more unrelated components/pages should normally be moved to:

```text
src/utils/
```

Examples:

```text
formatDate()
formatCurrency()
formatFileSize()
getStatusLabel()
```

Do not duplicate utility functions across components.

Do not extract a one-use trivial expression into a utility merely to satisfy this rule.

---

# 24. HTTP Requests

Use Axios for API communication.

Keep shared Axios configuration in a central API client.

Example:

```text
src/api/api.ts
```

Configure common concerns centrally, such as:

- API base URL;
- authorization headers;
- common interceptors;
- standard error behavior when appropriate.

Do not scatter raw Axios configuration throughout components.

HTTP calls should preferably be placed in API/service modules rather than directly inside large UI components.

Example:

```typescript
export async function getReports(params: ReportQueryParams) {
  const response = await api.get("/reports", { params });
  return response.data;
}
```

Follow existing frontend API module conventions when they already exist.

---

# 25. Forms

Use React Hook Form.

Use it for:

- field registration;
- validation;
- submission state;
- field errors.

Do not implement large forms using independent `useState` variables for every input when React Hook Form can handle them cleanly.

Backend validation remains authoritative even when frontend validation exists.

Frontend validation should improve user experience but must not be treated as a replacement for backend validation.

---

# 26. Routing

Use React Router.

Keep route definitions centralized.

Use layouts and protected routes when appropriate.

Do not manually simulate navigation state when React Router already provides the required behavior.

Treat changes to public route structure or route semantics as contract/design changes when other parts of the application depend on them.

---

# 27. Context

Use React Context only for authentication and small application-wide settings that genuinely need to be shared.

Typical examples:

- authentication;
- current user;
- small global application settings.

Do not move every local component state into Context.

Do not store API server state in Context when TanStack Query owns that data.

Prefer component state when data is only relevant to a small component subtree.

Do not introduce another global state-management library without a concrete requirement and explicit approval.

---

# 28. Styling

Use Sass / SCSS.

Prefer reusable styles and shared variables when patterns repeat.

Avoid large amounts of inline styling.

Organize component-specific SCSS close to the related component according to the project's existing convention.

Maintain responsive behavior.

Prefer mobile-first frontend implementation unless the application's requirements clearly indicate otherwise.

Preserve the existing visual language and component conventions when modifying an established interface.

---

# 29. Backend-to-Frontend Contract

Treat backend DTOs and endpoint contracts as the source of truth for frontend API integration.

Before implementing frontend API integration:

1. inspect the relevant backend controller;
2. inspect request DTOs;
3. inspect response DTOs;
4. inspect authentication/authorization requirements;
5. inspect existing frontend API conventions;
6. then implement the frontend API call and UI.

Do not invent API properties that do not exist on the backend.

If frontend requirements conflict with the existing backend API, identify the mismatch before changing the contract.

Do not silently modify the backend contract solely to make frontend implementation easier.

Changes to backend DTOs, endpoints, HTTP methods, status semantics, or authentication requirements should be treated as material decisions when they affect consumers.

Frontend DTO types are generated from the backend OpenAPI document; follow the pipeline in section 38.

---

# 30. Feature Implementation Workflow

Before implementing a feature, understand the existing implementation and determine which layers are actually affected.

Use the following sequence when applicable:

```text
1. Inspect existing implementation
2. Identify existing patterns and dependencies
3. Determine whether Domain changes are required
4. Add/update Repository interface if persistence requirements change
5. Add/update Repository implementation if required
6. Add/update Service DTOs if the contract requires them
7. Add/update AutoMapper mappings if required
8. Add/update Service logic
9. Add/update Controller/API endpoint if required
10. Add/update frontend API service if required
11. Add/update frontend components/pages if required
12. Add relevant validation and error handling
13. Add relevant logging
14. Build and test affected parts
```

Not every feature requires every step.

Do not create empty layers, classes, interfaces, DTOs, mappings, or abstractions merely to satisfy this sequence.

The workflow is a dependency guide, not a checklist that must always be completed in full.

This sequence describes possible technical dependencies inside a change. It does not define how features should be decomposed into implementation work.

When work is planned as vertical slices, each slice should represent a narrow, complete, independently verifiable behavior and may cross multiple layers listed above.

Do not create separate implementation slices merely for Domain, Repository, Service, Controller, or Frontend unless that work is independently valuable and verifiable.

If a feature is frontend-only, do not modify the backend without a requirement.

If a feature is backend-only, do not modify the frontend without a requirement.

---

# 31. Changes to Existing Code

Before changing existing code:

- inspect related files;
- understand existing dependencies;
- understand the existing behavior;
- preserve established naming and conventions;
- identify consumers of the code when relevant;
- prefer the smallest coherent change that solves the problem.

Do not perform unrelated refactoring while implementing a requested feature unless it is necessary for correctness.

If an architectural problem is discovered, explain it before making a large structural change.

Do not opportunistically redesign unrelated parts of the project.

If an unrelated improvement is discovered, mention it separately rather than silently including it in the requested change.

Preserve backwards compatibility when required by existing consumers unless the user explicitly approves a breaking change.

---

# 32. Verification

After making backend changes, when possible run:

```bash
dotnet build
```

Run relevant backend tests if they exist.

After frontend changes, when possible run:

```bash
npm run build
```

Run linting and relevant tests if configured.

Verify the affected part of the application rather than automatically running unrelated expensive checks when they provide no useful confidence.

Do not claim that code builds, tests pass, or functionality works unless the corresponding verification was actually executed successfully.

If verification cannot be performed, explicitly state that.

If a build or test fails:

1. determine whether the failure was caused by the requested change;
2. fix failures caused by the change when possible;
3. do not silently modify unrelated functionality to make tests pass;
4. report unrelated pre-existing failures separately.

---

# 33. Important Architectural Boundaries

Always preserve these boundaries:

```text
Controller
    ↓
Service
    ↓
Repository
    ↓
AppDbContext
    ↓
SQLite
```

For API output:

```text
SQLite
    ↓
Repository
    ↓
Domain Entity
    ↓
Service
    ↓
AutoMapper
    ↓
DTO
    ↓
Controller
    ↓
Frontend
```

Never intentionally implement:

```text
Controller → AppDbContext
Controller → Repository
Repository → DTO
Repository → HTTP Response
Frontend ← Domain Entity
```

unless the user explicitly requests a different architecture and understands the architectural impact.

Do not bypass an architectural boundary merely because doing so would require less code.

At the same time, do not create an unnecessary layer when the requested functionality does not cross that architectural boundary.

---

# 34. Decision Rule

When multiple technically valid implementations exist, prefer the solution that:

1. satisfies the established business requirement;
2. follows the architecture described above;
3. matches existing project conventions;
4. has fewer unnecessary abstractions;
5. is easiest to understand and maintain;
6. keeps business rules inside services;
7. keeps database operations inside repositories;
8. keeps controllers thin;
9. keeps reusable frontend concerns extracted without over-componentizing;
10. minimizes unnecessary changes to existing working code.

Do not interpret this ordering as permission to make an unresolved material design decision on behalf of the user.

When multiple alternatives would materially change system behavior, contracts, persistence, security, architecture, or dependent components, identify the decision and ask before implementing it.

If a requested implementation conflicts with these rules, point out the conflict and propose the smallest appropriate alternative before making a large architectural deviation.

---

# 35. Final Implementation Principles

Before writing code:

```text
Understand
    ↓
Inspect existing implementation
    ↓
Identify affected responsibilities
    ↓
Identify unresolved material decisions
    ↓
Resolve them when necessary
    ↓
Implement the smallest coherent solution
```

During implementation:

```text
Existing project decision?
    │
    ├── Yes → follow it
    │
    └── No
         │
         ↓
    Minor implementation detail?
         │
         ├── Yes → decide independently
         │
         └── No → identify the material decision before continuing
```

After implementation:

```text
Build / Test
    ↓
Verify affected behavior
    ↓
Report what changed
    ↓
Report verification actually performed
    ↓
Mention unresolved or unrelated issues separately
```

The objective is not to maximize abstraction or architectural complexity.

The objective is to produce correct, maintainable software that follows the established project architecture while keeping material design decisions explicit and intentional.

---

# 36. Project Documents

Read the documents relevant to the task before changing code:

- `docs/DESIGN.md`: confirmed product, security, and data decisions, for example session rules, the password policy, error codes with their Serbian messages, and SQLite retry semantics.
- `CONTEXT.md`: stable project terminology.
- `docs/adr/`: architecture decision records.
- `docs/features/<feature>/slices/NN-<behavior>.md`: approved vertical slices.

This file defines engineering rules; it does not repeat the decisions recorded in these documents.

---

# 37. Commands

Backend (from the repository root, .NET 10):

```bash
dotnet build TransportManager.sln
dotnet test TransportManager.sln
dotnet test Tests/TransportManager.Api.Tests --filter "FullyQualifiedName~<TestClass>"
dotnet test Tests/TransportManager.Api.Tests --filter "FullyQualifiedName~<TestClass>.<TestMethod>"
dotnet format TransportManager.sln --verify-no-changes
dotnet run --project TransportManager-be/TransportManager.Api                       # https://localhost:7155
dotnet run --project TransportManager-be/TransportManager.Api -- --bootstrap-admin  # interactive first-administrator creation
dotnet run --project TransportManager-be/TransportManager.Api -- --recover-admin    # interactive administrator recovery (elevated process only)
dotnet tool restore
dotnet ef migrations add <Name> --project TransportManager-be/TransportManager.Api --output-dir Infrastructure/Migrations
```

Frontend (from `TransportManager-fe/`):

```bash
npm run dev            # Vite on https://localhost:5173, proxies /api to https://localhost:7155
npm run build          # check:api + tsc -b + vite build; output goes to the backend wwwroot/
npm run lint
npm test               # vitest run
npx vitest run <path/to/file.test.ts>
npx vitest run -t "<test name>"
npm run generate:api   # regenerates src/api/generated/api-schema.d.ts
```

Run frontend tests from a path whose drive letter is upper case (`C:\...`). With a lower-case drive letter (`c:\...`, which the VS Code terminal can produce), Vitest can load two copies of itself, and every test file then fails in the shared setup file with "failed to find the current suite" before any test runs. This is an environment problem, not a test failure: rerun from an upper-case path before investigating.

Do not run the frontend tests while the backend tests, a build or another test run of this repository is running. If a full frontend run fails with timeouts and took more than about 2 minutes (an idle run takes about 1 minute), rerun it on an idle machine. Report the failure, both durations and the failing tests either way; a failure that does not repeat is not explained.

---

# 38. API Contract Pipeline

The backend contract is the source of truth for frontend types:

1. `dotnet build` writes `TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json` (build-time OpenAPI generation; the folder is ignored by Git).
2. `npm run generate:api` turns that document into `src/api/generated/api-schema.d.ts`, which is committed.
3. `npm run build` runs `check:api` first and fails when the generated file is stale.

After any change to a controller or DTO, rebuild the backend and then run `npm run generate:api`.

Never edit the generated file by hand. Axios API modules in `src/api/` are written by hand on top of the generated types.

---

# 39. Endpoint Authorization Default

The fallback authorization policy requires a normal authenticated session (no pending password change). New endpoints are therefore protected by default.

Use `[AllowAnonymous]` or a less restrictive policy from `Startup/AuthenticationPolicies.cs` only intentionally, and treat doing so as an authorization decision under section 14.

---

# 40. Backend Test Infrastructure

Reuse the existing test infrastructure in `Tests/TransportManager.Api.Tests/Infrastructure/` before creating new helpers:

- `AuthenticationWebApplicationFactory` creates an isolated temporary SQLite database per factory (call `InitializeDatabaseAsync()` to migrate it); the database is deleted on dispose.
- `MutableTimeProvider` is connected to the authentication cookie so tests can advance time to verify expiry.
- `ListLoggerProvider` captures log output so tests can assert on logging, including that secrets are never logged.
- `CreateHttpsClient()` returns a client that keeps cookies and does not follow redirects.
- `TestEnvironment` builds the service container without the web host for service-level and SQLite contention tests.

`ServiceDependencyTests` enforces architectural rules, for example that no service depends on `AppDbContext`. Keep architectural rules enforced by tests where practical.

Frontend tests use Vitest, React Testing Library, and jsdom, with the shared `src/test/renderApp.tsx` helper.

---

# 41. Slice Workflow and Git

- Features are planned as vertical slices under `docs/features/<feature>/slices/`.
- Repository-local skills in `.agents/skills/` define the process: `grill-me-with-docs` (design interview), `prd-to-slices` (decomposition into slices), `implement-slice` (implementation of one approved slice after an approval gate), and `review-slice` (independent review).
- `.agents/skills/` is the source of these skills (read by Codex). `.claude/skills/` holds the copies that Claude Code loads. Change a skill in `.agents/skills/` and update its copy in the same change.
- Implementation and review records (`*.implementation.md`, `*.review.md`) are append-only history, not requirements.
- Use one branch per slice.
- Name a slice branch `claude/<feature>-<behavior>` (for example `claude/auth-recover-admin`) and base it on `master`.
- Do not commit, push, merge, or rewrite history unless the user explicitly asks, and do not offer to. Dejan commits himself. For a slice, only the review proposes a commit message, with an ACCEPT verdict; the implementation does not. For other work, propose a commit message when the work is ready.

## Changes made by Dejan

Dejan sometimes makes small code changes himself, for example extracting code into a separate class. He makes them between slices and commits them separately.

- Treat committed code as the starting point, including Dejan's changes. Do not undo or rewrite them unless the slice requires it.
- If one of Dejan's changes conflicts with the slice, stop and ask before changing it.
- In a slice review, judge only the changes made for that slice. Do not report Dejan's separate commits as out of scope.

### Reviewing Dejan's changes

When Dejan asks for a review of his change:

- Only comment. Do not edit any file.
- For each finding, say what the problem is, why it matters, and what you suggest. Show the place in the code.
- Say clearly if you find nothing worth changing.
- Wait for Dejan's decision on each finding. If he agrees, make only the change he approved. If he disagrees, his decision is final: do not make the change and do not raise the same point again in later slices or reviews.
