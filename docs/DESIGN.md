# TransportManager Design

Status: the design interview for user management was completed on 2026-11-02 (record in `docs/conversations/2026-11-02-user-management-design-interview.md`); the confirmed decisions, including the `/api` no-store middleware, the production seed, and migration on start-up with a pre-migration backup, are ready for planning. The design interview for vehicles-and-drivers management was completed on 2026-11-19; its decisions are under "Vehicles, drivers, and mileage" and "Lifecycle, audit, and concurrent changes" and are ready for planning. The design interview for the application-wide UI restyle started on 2026-11-20 and was completed on 2026-11-21; its decisions are under "Application look and navigation" and are ready for planning. This document is not an implementation plan and does not contain tickets or vertical slices.

## Goal and scope of the first version

- The goal is a central internal web application with no more than six active accounts: at least one administrator and up to five additional users, with one to two users expected to be actively entering data.
- The first version is available only within the same company LAN. Public internet access is not part of the first version.
- The existing HTML prototype is used only as a functional and visual reference. Data from its `localStorage` storage will not be migrated.
- The new database starts without prototype business data; a repeatable demonstration data seed will be provided.
- The production seed automatically adds only required system and reference data: roles, VAT rates, vehicle statuses, expense categories, and the initial country. It does not add users, vehicles, drivers, trips, or expenses.
  - Production seed mechanism (confirmed by the user on 2026-11-02): one dedicated, idempotent production seed class. It runs on every normal server start after pending migrations are applied and before the server takes requests, and in `--bootstrap-admin` and `--recover-admin` right after they apply migrations. A seed failure is logged at Error and stops the start-up or the command with a non-zero exit, before any account is read or written (confirmed for both local commands by the user on 2026-11-03). A database is complete after bootstrap even if the server has never started.
  - Roles: the seed creates `Administrator`, `Operator`, and `Viewer` when missing, looked up by name through `RoleManager`. It never changes or removes an existing role, so an `Administrator` role created earlier with a random Id is kept. `AdministratorBootstrapService` no longer creates the `Administrator` role itself.
  - "Never changes existing" applies to roles only and is not a general rule for the production seed. How the seed treats existing rows of later reference data, such as VAT rates, is decided per data type when that data is added.
  - Vehicle operational statuses (confirmed by the user on 2026-11-19): the status table holds only the stable code (`AVAILABLE`, `IN_SERVICE`, `ON_TRIP`), unique. The seed adds each missing code and never changes or removes an existing row. The Serbian labels (`Slobodno`, `Na servisu`, `Na turi`) come from the frontend's mapping by code, as for roles. Tests: starting twice leaves exactly three statuses.
  - Tests: starting twice leaves exactly three roles; an existing `Administrator` role with a random Id is kept, not duplicated; bootstrap on an empty database creates all three roles.
- Demonstration business data is seeded only by an explicit local command in a development or dedicated demo environment.
- The demonstration seed must be repeatable without duplicates and must refuse to run against a database that already contains business data.
- The first version includes authentication and users, vehicles, drivers, completed trips, expenses, the dashboard, analysis, and reports.
- Payroll calculation is intentionally deferred to a later phase, after its business rules have been defined separately.
- A future standalone edition should remain the same browser-based web application installed on a single computer, not a separate native desktop product.
- Future remote access should be considered through a VPN; direct public exposure of the application should not be assumed.

## Architecture and source code structure

One backend application and one separate frontend project in the same solution structure have been confirmed:

```text
/
├── TransportManager-be/
│   └── TransportManager.Api/
│       ├── Controllers/
│       ├── Domain/
│       ├── Infrastructure/
│       ├── Services/
│       ├── Startup/
│       └── Program.cs
├── TransportManager-fe/
│   ├── src/
│   ├── package.json
│   └── vite.config.ts
├── Tests/
└── TransportManager.sln
```

- The frontend uses Vite, React, and TypeScript.
- Styling uses SCSS; Tailwind is not carried over from the prototype.
- In production, the frontend and backend run from the same origin; ASP.NET Core serves the built frontend files and the API.
- The backend DTO/API contract is the source of truth. TypeScript DTO types are generated from the OpenAPI specification, while Axios API services are written manually.
- React Router manages routes, React Hook Form manages forms, and TanStack Query manages server state, caching, and invalidation.
- React Context is limited to authentication and small, truly global settings.

### Backend runtime

- The backend targets .NET 10.
- All backend projects and backend test projects use .NET 10 unless a future
  explicitly approved project decision changes the target framework.

### Object mapping and the AutoMapper license key

- Ordinary Domain → DTO mapping uses AutoMapper, as `AGENTS.md` requires; profiles live under `Services/Mappings/`. AutoMapper `17.0.0` was added with the drivers feature (confirmed by the user on 2026-11-20). Existing hand-written mappings are converted only in a separate refactor.
- AutoMapper is used under its Community license. The license key is read from the configuration setting `AutoMapper:LicenseKey` and is never stored in Git: in development through `dotnet user-secrets` in the API project; on the server in the configuration kept outside the publish files, or as the environment variable `AutoMapper__LicenseKey`. (Confirmed by the user on 2026-11-20.)
- Without a key, AutoMapper still maps and logs one warning (category `LuckyPennySoftware.AutoMapper.License`) on the first mapping; tests run without a key.

### API error handling

- New endpoints, starting with user management, report expected rejections through custom exceptions under `Services/Exceptions/` (`BadRequestException`, `UnauthorizedException`, `ForbiddenException`, `NotFoundException`, `ConflictException`), each carrying a stable code and a Serbian message. `UnauthorizedException`, and a `ForbiddenException` created without a code, instead produce an empty body, like the authorization policies' own `401` and `403`. A rejection inside a transaction must leave nothing committed.
- `Controllers/ExceptionHandling/ApiExceptionHandler` implements the built-in `IExceptionHandler` and runs through `UseExceptionHandler()`; there is no hand-written exception middleware. It turns these exceptions into `ApiErrorDto` responses with the agreed status codes.
- An unexpected exception is logged and returns `500` with `ApiErrorDto`, without internal details: `UNEXPECTED_ERROR` — `Došlo je do neočekivane greške na serveru.` The handler is global, so a `500` from the authentication endpoints also gains this body; the frontend checks only the status there, so its behavior does not change.
- User-management endpoints return `503` with `ApiErrorDto` when `SQLITE_BUSY` retries are exhausted: `DATABASE_BUSY` — `Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.` The user-management service wraps the retry policy and throws `ServiceUnavailableException` once retries run out. The global handler does not map `SQLITE_BUSY` itself, so the authentication endpoints keep their deferred `500`.
- A user-management form checks for `DATABASE_BUSY` before the connectivity check. It keeps the input and the dialog open, shows the message, and lets the administrator save again by hand. A `503` without that code remains a connectivity failure, and `isConnectivityFailure` does not change. Saving again is safe because this error occurs only when nothing was committed, including a reset or reactivation whose generated password was never saved or shown.
- `AuthenticationService` and `AuthenticationController` keep their result enums and `switch` mapping for now. Deferred: a separate future infrastructure slice migrates the authentication code to this pattern and moves the password endpoints to `503 DATABASE_BUSY`.

### API response caching

- Every `/api/*` response carries `Cache-Control: no-store` and `Pragma: no-cache`, set by a small middleware through `Response.OnStarting` and registered early in the pipeline. This covers rejections and errors that never reach an action filter, such as the automatic `400` `ValidationProblemDetails`, `401`, and `500`. No `/api` endpoint opts out. (Confirmed by the user on 2026-11-02.)
- The two `[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]` attributes in `AuthenticationController` are removed once the middleware covers them.
- Integration tests show that `GET /api/users`, `GET /api/users/{id}`, a `400` validation response, and a `401` carry `no-store`.
- Planning constraint: the middleware must be in place no later than the first user-management endpoint. It may be its own small infrastructure slice that runs before the first user-management slice.
- A request to an unknown `/api/*` path, with any HTTP method and whether or not the caller is signed in, returns an empty `404` that carries the same `no-store` headers. The SPA fallback to `index.html` applies only outside `/api`. (Confirmed by the user on 2026-11-03.)
- A request with an unsupported HTTP method to an existing `/api` path (for example `PUT /api/auth/session`) also returns the empty `404` with the `no-store` headers. Before this rule, such a request returned `405` to a signed-in caller and `401` to an anonymous caller. (Confirmed by the user on 2026-11-03.)

The context and trade-off are described in [ADR-0007](adr/0007-no-store-for-all-api-responses.md).

The architectural context and source-code-structure trade-off are recorded in [ADR-0001](adr/0001-modular-monolith-and-source-layout.md).

## Database

- SQLite is the only confirmed database provider for the first LAN version.
- The root `AGENTS.md` is aligned with this decision; the previous PostgreSQL requirement no longer applies.
- The expected load is no more than six active accounts, with one to two users actively entering data.
- Only the backend process accesses the SQLite file. Client computers do not access it directly, and the file is not shared as a network share.
- SQLite runs in WAL mode. The database remains on the local disk of the same computer because WAL is not supported for a network database file.
- Transactions must be short and must not remain open while a user fills in a form or waits for an interaction.
- Every database connection uses a busy timeout of 5 seconds.
- On `SQLITE_BUSY`, after the initial attempt, the backend makes no more than two automatic retry attempts with short randomized delays.
- A retry covers the entire transaction and is permitted only when the backend can reliably determine that the previous attempt was not committed.
- There is no infinite or unbounded retry behavior.
- After all attempts fail, the API returns `503 Service Unavailable` with a stable error code; `409 Conflict` remains reserved for an optimistic concurrency conflict in the business version.
- Deferred by user decision: the mandatory password change (`POST /api/auth/mandatory-password-change`) and the voluntary password change (`POST /api/auth/password-change`, confirmed by the user in Slice 05) currently return HTTP `500` when `SQLITE_BUSY` persists after all retry attempts. The `503` mapping above is intentionally deferred and must be implemented later as a separate change.
- On `503`, the frontend does not close the form or clear the input, clearly states that the data was not saved, and allows the user to save again manually.
- Until the error-handling work maps exhausted `SQLITE_BUSY` retries to `503`, the resulting `500` is handled only at form level ("not saved"), without the global connection notice and without automatic retry. (Confirmed by the user in Slice 06.)
- Repeated locking problems are written to the technical log and produce an administrator warning.

The context and trade-off of the database choice are described in [ADR-0004](adr/0004-use-sqlite-for-lan-edition.md).

## Authentication, sessions, and users

- ASP.NET Core Identity with individual accounts is used.
- Authentication uses a protected same-origin `HttpOnly` cookie; JWT storage in the browser was not selected.
- Requests that modify data must have CSRF/anti-forgery protection.
- Production traffic uses a Kestrel HTTPS endpoint at the stable LAN address `https://transport-manager`.
- LAN HTTPS uses the company's internal certificate authority; a public domain and publicly trusted certificate are not required for the first version.
- The internal CA signs the server certificate, and its root certificate is installed as trusted only on approved user computers.
- The server certificate must contain `transport-manager` as a DNS name in the Subject Alternative Name field.
- Local DNS directs the name `transport-manager` to the current server computer; moving to a dedicated computer changes the DNS mapping, not the user-facing address.
- The internal root CA certificate is valid for 10 years, and its private key is stored outside the application server.
- The server certificate is valid for one year.
- The system warns the administrator at least 30 days before the server certificate expires.
- Server certificate renewal is a controlled administrator operation after which the Windows Service is restarted.
- Server certificate renewal does not require redistributing the root certificate while the same internal CA remains valid.
- The ASP.NET Core development certificate is not used in production.
- A session has a sliding inactivity period of 30 minutes and a non-renewable absolute duration of no more than 8 hours from sign-in; there is no `Remember me` option.
- The authentication cookie stays non-persistent. Slice 06 replaced the interim Slice 02 behavior (a fixed 30-minute ticket without renewal) with the session lifecycle described below.
- Actual authenticated user actions renew the inactivity period. Merely leaving a browser tab open and automatic passive background refreshes do not keep the session active.
- Before the inactivity period expires, the user receives a warning and can explicitly choose to continue the session. Continuation is possible only while the session is still valid and does not move the absolute 8-hour limit.
- The absolute 8-hour limit cannot be extended; after it expires, a new sign-in is required.
- The warning is displayed 5 minutes before both idle and absolute expiration. The idle warning displays a countdown and a `Continue session` option; the absolute warning displays a countdown and asks the user to save their work, without an extension option.
- When the server confirms that authentication is no longer valid, the frontend immediately clears the authenticated state, hides private content, clears all private TanStack Query data and other private in-memory data, and discards unsaved forms without automatically resubmitting them.
- After confirmed loss of authentication, the sign-in screen is displayed with a clear message that the session has expired or is no longer valid and that unsaved changes were not saved. Private data and drafts are not carried through a new sign-in because a different user may sign in.
- A temporary network interruption or unavailable server is not treated as confirmed loss of authentication. In that case, the authenticated state and unsaved form remain in memory, the user is shown the connection problem, and retry is available without automatically duplicating requests.
- Session lifecycle implementation (confirmed by the user in Slice 06):
  - Genuine activity is an explicit signal. Only `POST /api/auth/session/activity` renews the idle period. The frontend calls it after a real pointer press, key press, or browser back/forward navigation, at most once per 60 seconds; the first interaction after that window renews immediately. Programmatic navigation, GET requests, background refetches, and session re-checks never renew. While a warning or the session check is displayed, interaction does not renew; only `Continue session` does.
  - `CurrentSessionDto` (sign-in and `GET /api/auth/session`) contains `idleExpiresInSeconds`, `absoluteExpiresInSeconds`, and `warningLeadSeconds`. `GET /api/auth/session` is passive and does not move the idle deadline. `POST /api/auth/session/activity` is available to a normal or restricted session through the `RecognizedSession` policy, requires `X-CSRF-TOKEN`, and has no body; it returns `200` with `SessionLifetimeDto { idleExpiresInSeconds, absoluteExpiresInSeconds, warningLeadSeconds }`, `401` without issuing a ticket when the session is expired or revoked, and `400` for a missing or invalid anti-forgery token, leaving the session unchanged. Both endpoints send `Cache-Control: no-store`.
  - The server computes the values from the validated ticket: idle from the ticket expiry, absolute from the deadline stored in the protected ticket at sign-in. Values are rounded down to whole seconds, never negative, and idle never exceeds absolute. Renewal sets the idle deadline to the earlier of now plus the idle period and the absolute deadline. A ticket without an absolute deadline is rejected.
  - The frontend converts the seconds into monotonic-clock deadlines once, when the response is received.
  - The warning starts one warning lead before the earlier deadline. It is the absolute warning, without `Continue session`, when the absolute deadline is less than one warning lead after the idle deadline, including when they are equal. Otherwise it is the idle warning. The countdown runs to the earlier deadline. (Confirmed by the user on 2026-10-19, refining the absolute-warning rule for a capped idle deadline.)
  - A tab re-checks the session passively before showing either warning, when its local deadline passes, when it becomes visible, when the browser reports `online`, and after detecting that the computer slept. At most one re-check runs at a time. A session renewed in another tab is rescheduled silently and removes any visible warning. If the re-check before a warning fails on connectivity or with a server error, the warning is still shown from the local deadline. There is no BroadcastChannel synchronization.
  - When the local deadline passes and the server cannot be reached, private content is hidden behind a session-check screen with an explicit retry. It stays mounted, so unsaved input survives; only a server-confirmed `401` clears it.
  - Any `401` to a request sent during an authenticated session is a confirmed loss and clears the session completely. Sign-in, sign-out, and the voluntary password change keep their own confirmed `401` meaning and notice, but end the session through the same complete clear. A `403` is not a loss.
  - Refinement of the confirmed-loss rule during a pending password change (confirmed by the user on 2026-10-21, Slice 06a): while a mandatory or voluntary password change request is in flight in the tab (from the start of the submit, before the anti-forgery request), a `401` to any other request hides private content immediately behind the session-check screen (`Provera sesije...`, no retry, no connection text; content stays mounted and inert), and no further heartbeat, re-check, or other session request is sent. When the change settles, the session is cleared once: after `204` with `Lozinka je uspešno promenjena. Prijavite se novom lozinkom.`; after the change's own `401` with that `401`'s notice; after a connectivity failure (uncertain outcome) with the may-have-changed notice; after any other result (`400`, `403`, `500`) with the notice the deferred `401` would have shown. The existing 30-second request timeout bounds the wait. In every other situation a `401` is handled immediately as above.
  - Connectivity failures are no response, a timeout (30 seconds), `502`, `503`, and `504`. They keep the authenticated state and input and show a connection notice. Its retry repeats only failed reads and the session check and never resends a state-changing request. Automatic refetch on reconnect is disabled.
  - Server errors of session requests (confirmed by the user on 2026-10-21, Slice 06a): any answer other than `401` that is not a connectivity failure (for example `500`, `400`, `403`) to the heartbeat, `Continue session`, or a passive re-check is neither a loss nor a connection problem and shows no connection notice; the server answered, so a connection notice from an earlier session request is removed. A failed heartbeat shows nothing and is not retried automatically. A failed re-check before a warning still shows the warning from the local deadline. A failed `Continue session` keeps the warning open and shows `Sesija nije produžena zbog greške na serveru. Pokušajte ponovo.` until a later renewal succeeds, a passive re-check confirms the session, or the warning closes (confirmed by the user on 2026-10-21 after Slice 06a Review 1). At the local deadline, a failed session check shows `Server trenutno ne može da potvrdi da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.` with `Pokušaj ponovo`; content stays hidden, mounted, and inert. Such a failure adds no automatic follow-up check and does not count toward the automatic checks at zero; only retry, `online`, and visibility check again. This replaces the Slice 06 behavior of showing the connection text after a `500` at zero.
  - Any connectivity failure of the mandatory or voluntary password change is an uncertain outcome. The form keeps its input, sends nothing again, and shows `Server nije dostupan ili nije odgovorio, pa nije poznato da li je lozinka promenjena. Ako vas aplikacija zatim obavesti da je sesija završena, prijavite se novom lozinkom.` Until the session ends, any later session end, except a confirmed password change, shows `Sesija više nije važeća. Lozinka je možda promenjena — prvo pokušajte da se prijavite novom lozinkom, a ako to ne uspe, dosadašnjom.`
  - The confirmed-loss notice is `Sesija je istekla ili više nije važeća. Izmene koje niste sačuvali su izgubljene. Prijavite se ponovo.`
  - The idle and absolute durations and the warning lead default to 30 minutes, 8 hours, and 5 minutes. Shorter values from configuration apply only in the Development environment (the `https-short-session` launch profile uses 3 minutes, 8 minutes, and 1 minute); startup fails unless `0 < warning < idle < absolute`.
  - End-to-end tests with a browser framework are not part of Slice 06; introducing that infrastructure is a separate follow-up.
- A password change, account deactivation, administrator reset, or role change must terminate all existing sessions for that user.
- A password must be at least 8 characters long and contain at least one uppercase letter, one lowercase letter, one digit, and one special character.
- The same policy applies to temporary passwords and passwords users set themselves.
- Passwords do not have mandatory periodic expiration; the user or administrator changes them when needed, and a change or reset terminates existing sessions.
- After 5 consecutive failed sign-in attempts, the account is temporarily locked for 15 minutes.
- A successful sign-in resets the failure counter, and an administrator can unlock the account earlier.
- Failed sign-ins and lockouts are recorded without recording the attempted password.
- Invalid credentials, a nonexistent username, a deactivated account, and a locked account all produce the same externally observable failed-sign-in response: HTTP `401 Unauthorized`, error code `SIGN_IN_FAILED`, and the Serbian message `Prijava nije uspela. Proverite korisničko ime i lozinku.` The specific failure reason is not exposed through the status, code, response structure, headers, or message.
- The login page permanently explains: `Nakon 5 neuspešnih pokušaja nalog se privremeno zaključava na 15 minuta. Ako ne možete da se prijavite, sačekajte 15 minuta i pokušajte ponovo ili se obratite administratoru.` The text is the same for everyone, so the uniform `SIGN_IN_FAILED` response stays intact. It must ship together with or after the administrator unlock and reset actions, so that nobody is sent to an administrator who cannot yet help; until then the page keeps its current text without `ili se obratite administratoru`.
- Technical logs may distinguish failed-sign-in reasons, but they do not record the attempted password or unnecessary personal data.
- Only an administrator creates user accounts and assigns roles.
- The system permits no more than six active accounts in total: at least one administrator and up to five additional users. Deactivated accounts do not count toward this limit.
- The active-account limit is enforced by the web actions: account creation and reactivation are rejected while six or more accounts are active. `--recover-admin` ignores the limit, because recovery is the last-resort way back into the system, so recovering a deactivated administrator can leave more than six accounts active. Nothing is deactivated automatically; the count can only come back down through deactivations. While more than six accounts are active, the recovery command prints a console warning when it finishes and the user list in the web app shows a warning.
  - The recovery warning is printed after every successful recovery that ends with more than six active accounts, whether or not that run changed the count (for example, when the recovered administrator was already active and only the lockout was cleared). Refusals print nothing extra. The active-account count is read inside the recovery transaction, before commit, so a failed count read cannot turn a committed recovery into an error or a non-zero exit code. (Confirmed by the user on 2026-11-05, user-management Slice 02.)
- A user account has a unique required `Username` for sign-in, separate required `First name` and `Last name` fields, and exactly one required role: `Administrator`, `Operator`, or `Viewer`.
- A username is immutable after creation; the edit form and API do not accept it. Because accounts are never deleted, a username stays taken forever, including by deactivated accounts, compared case-insensitively through Identity's normalized unique index. It is never reassigned to another person. A typo at creation is corrected by deactivating that account and creating a new one.
- A user account contains optional `Email` and `Phone number` contact details as user master data.
- In the first version, email and phone are not used for sign-in, verification, password reset, or notifications; sign-in remains based on username and password.
- Email and phone are not unique. An entered email must have a valid format, while a phone number is stored as text after leading, trailing, and redundant whitespace is removed.
- Format rules for accounts created and edited through the web application:
  - `Username`: Identity's default characters only (`a-z A-Z 0-9 - . _ @ +`), so no Serbian letters or spaces. Trimmed, 3 to 50 characters. The form shows the allowed characters up front, and the error message lists them.
  - `First name` and `Last name`: any letters, including `š đ č ć ž`. Trimmed, not blank, at most 100 characters.
  - `Email`: optional, valid format, trimmed, at most 256 characters; a blank value is stored as null. Email does not have to be unique, because it is not used for sign-in or password reset.
    - Valid format: the trimmed value contains no whitespace, parses with `MailAddress.TryCreate`, equals the parsed `Address` (no display name), and its domain contains a dot that is not its first or last character. So `a@`, `@b`, `a b@c.rs`, `Ana <a@b.rs>`, `ana@firma`, and `ana@firma.` are rejected, and `ana@firma.rs` is accepted. (Confirmed by the user on 2026-11-07, user-management Slice 04.)
  - `Phone number`: optional, whitespace normalized as above, at most 32 characters, with no other format check; a blank value is stored as null.
  - SQLite does not enforce column lengths, so the API enforces these limits. `--bootstrap-admin` keeps its existing validation.
- A generated temporary password has 12 characters from the look-alike-free set, with at least one character from each class the password policy requires.
- User list:
  - The default view shows active accounts only. A status filter offers `Aktivni`, `Neaktivni`, and `Svi`. There is also a role filter and one text search across username, first name, and last name.
  - Sorting is available by last name, first name, or username, defaulting to last name, with username as the final tie-breaker so that paging stays stable.
  - Columns are username, full name, role, status, email, and phone, plus the flags `Zaključan` for a running lockout and `Čeka promenu lozinke` for a pending mandatory change. No last-sign-in value is stored or shown.
  - The response includes the current active-account count, independent of the filters. It drives the over-limit warning and shows why creation and reactivation are disabled at six active accounts; the API still enforces the limit.
    - The create action is disabled at six or more active accounts (more are possible after `--recover-admin`) with the explanation `Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).` (Confirmed by the user on 2026-11-07, user-management Slice 04.)
  - An account that does not have exactly one role appears with a `Neispravna uloga` marker; a role change replaces all of its roles with one. It is not shown under any role filter, only when no role filter is applied. (Confirmed by the user on 2026-11-03.)
  - A page number beyond the last page returns `200` with an empty list and the total count, not an error. A page number below 1 and an unknown status, role, or sort value return `400` as the framework's `ValidationProblemDetails`. (Confirmed by the user on 2026-11-03.)
  - Contract of `GET /api/users` (confirmed by the user on 2026-11-05, user-management Slice 02): the page is the query parameter `page`, optional, defaulting to 1. The response is `UserListDto { items, page, pageSize, totalCount, totalPages, activeAccountCount }` with the paging fields at the top level next to `items`; `totalPages` is 0 when nothing matches. Each row is `UserListItemDto { id, username, firstName, lastName, role, isActive, email, phoneNumber, isLockedOut, mustChangePassword }`. `role` is `Administrator`, `Operator`, or `Viewer`, or null when the account has no role or several roles (`Neispravna uloga`); `email` and `phoneNumber` may be null. `id` is included so later actions can address the account.
  - Query parameters of `GET /api/users` (confirmed by the user on 2026-11-06, user-management Slice 03): `status` is `active` (the default), `inactive`, or `all`; `role` is `Administrator`, `Operator`, or `Viewer`, and without it no role filter applies; `search` is free text, trimmed, and a blank value means no search; `sort` is `lastName` (the default), `firstName`, or `username`, always ascending. Values are accepted only as these names, in any letter case. A numeric value (`status=1`), a comma-separated combination (`status=active,inactive`), any other unknown value, or a `status`, `role`, or `sort` parameter given more than once returns `400` `ValidationProblemDetails`. A repeated `search` or `page` parameter is not rejected; the first value is used. (Narrowed by the user on 2026-11-06 after Slice 03 Review 1.) An empty `status`, `role`, or `sort` value is treated as an absent parameter. The generated frontend types carry these values as string names, not numbers.
  - On the `/korisnici` page, the status, role, and sort choices apply as soon as they change. The search text applies on `Pretraži` or Enter, and also with any change of status, role, or sort, trimmed; a blank field means no search. Typing alone sends no request. So after each applied change the list matches what the controls show. Any change returns to page 1. (Confirmed by the user on 2026-11-06 after Slice 03 Review 1.)
  - The user list has no Excel export and no print view; the general list export rules do not apply to it.
  - Search and sorting use `sr-Latn-RS` rules, because SQLite compares case-insensitively only for ASCII. Search is case-insensitive for Serbian letters (`š` finds `Š`) but does not ignore diacritics (`s` does not find `š`). Search uppercases both sides with `sr-Latn-RS` casing and matches the substring character by character; it does not use `sr-Latn-RS` collation, which treats `dž`, `lj`, and `nj` as indivisible, so that `Kol` finds `Koljević`, `l` finds `Ljubić`, and `d` finds `Džamić`. (Confirmed by the user on 2026-11-06, user-management Slice 03.) Sorting uses `sr-Latn-RS` collation and follows the Serbian alphabet, including `dž`, `lj`, and `nj` as letters. Filtering, sorting, and paging are done in memory on the server, which is acceptable for this small table; pagination remains server-side at 25 rows per page. This relies on ICU, so deployment verification must confirm the server computer runs .NET in ICU mode.
  - After a successful row action (profile edit, role change, and Slices 07–10), the row is updated in place from the response and stays in the current filtered view until the list is read again (filter, page, or reload). (Confirmed by the user on 2026-11-15, user-management Slice 06.) A list refetch when the browser window regains focus also counts as reading the list again, so the row may then leave the filtered view; user-list queries keep the default refetch on window focus. (Confirmed by the user on 2026-11-16, user-management Slice 07.)
- The user must change the temporary password at first sign-in.
- A successful sign-in with a temporary password establishes only a restricted session: the user can see the password-change requirement, change the password, or sign out, but has no access to business data or other application functions.
- The restriction applies to the initial temporary password, a temporary password after an administrator reset, and a temporary password set by the recovery procedure.
- Every successful password change revokes the session from which the change was made. After the change, including a mandatory temporary-password change, the user must sign in again with the new password.
- A voluntary password change during a normal session requires entry and verification of the current password, followed by the new password and its confirmation.
- A mandatory change in a restricted session requires the new password and its confirmation, but does not require re-entering the temporary password that was just verified at sign-in. The same rule applies after an administrator reset and the recovery procedure.
- A mandatory temporary-password change rejects a new password that equals the current temporary password; the password and restriction remain unchanged.
- The mandatory change uses `POST /api/auth/mandatory-password-change`, available only to a restricted session (anonymous `401`, normal session `403`) and protected by the `X-CSRF-TOKEN` anti-forgery header. The request is `{ newPassword, confirmNewPassword }`, both required. Success returns `204 No Content`, clears the mandatory-change requirement, and clears the authentication cookie. A rejected change returns `400` with `ApiErrorDto { code, message }` for the first failing rule, in this order: `PASSWORD_CONFIRMATION_MISMATCH` — `Nova lozinka i potvrda lozinke se ne podudaraju.`; `PASSWORD_POLICY_VIOLATION` — `Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.`; `PASSWORD_REUSED` — `Nova lozinka mora biti različita od privremene lozinke.` Missing fields use the framework's automatic `400` validation response.
- The voluntary password change uses `POST /api/auth/password-change`, available only to a normal session through the `NormalSession` policy (anonymous `401`, restricted session `403`) and protected by the `X-CSRF-TOKEN` anti-forgery header. The request is `{ currentPassword, newPassword, confirmNewPassword }`, all required; missing fields use the framework's automatic `400` validation response. Success changes the password, resets the failed-access counter, rotates the security stamp so that every session of the user ends, including the initiating one, clears the authentication cookie, and returns `204 No Content`. A rejected change returns `400` with `ApiErrorDto { code, message }` for the first failing rule, in this order: `PASSWORD_CONFIRMATION_MISMATCH` — `Nova lozinka i potvrda lozinke se ne podudaraju.`; `PASSWORD_POLICY_VIOLATION` — `Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.`; then, inside the transaction on freshly read user data: a missing or inactive user or a stored security stamp that differs from the session's stamp returns `401`; a user who now must change the password returns `403`; `PASSWORD_CHANGE_LOCKED` — `Previše neuspešnih pokušaja. Promena lozinke i prijava su privremeno onemogućene. Pokušajte ponovo za 15 minuta.`; `CURRENT_PASSWORD_INCORRECT` — `Trenutna lozinka nije ispravna.`; `PASSWORD_UNCHANGED` — `Nova lozinka mora biti različita od trenutne lozinke.` The comparison with the current password happens only after the current password has been verified. (Confirmed by the user in Slice 05.)
- A wrong current password in the voluntary change counts toward the same Identity lockout as sign-in (5 failures, 15 minutes); that failed attempt is committed although the change is rejected, and no other rejection writes anything. The attempt that reaches the lockout and every attempt while the account is locked return `PASSWORD_CHANGE_LOCKED`, whether or not the submitted current password is correct; while the account is locked, the password is not checked and the counter does not increase. Reaching the lockout does not end existing sessions. Sign-in keeps its uniform `SIGN_IN_FAILED` response. (Confirmed by the user in Slice 05.)
- When two voluntary changes of the same user run concurrently, exactly one succeeds; the other request's session has been revoked by the first change, so it returns `401` and changes nothing. (Confirmed by the user in Slice 05.)
- The voluntary change form is at `/lozinka` and is available only to a normal session (a restricted session is redirected to `/promena-lozinke`); the side menu links to it with `Promeni lozinku` (see "Application look and navigation"). `CURRENT_PASSWORD_INCORRECT` is shown at the current-password field and `PASSWORD_UNCHANGED` at the new-password field; other rejections are shown as a form error, without signing out. After `204`, the frontend clears the authenticated state and private client data as after logout and shows the login page with `Lozinka je uspešno promenjena. Prijavite se novom lozinkom.` After `401`, it does the same clearing and shows `Sesija više nije važeća. Lozinka nije promenjena. Prijavite se ponovo.` On `500`, the form keeps its input and reports that the password was not changed. (Confirmed by the user in Slice 05.) A connectivity failure is handled by the Slice 06 rule for an uncertain password-change outcome.
- Session revocation is immediate: the Identity security stamp is validated on every authenticated request (`ValidationInterval = TimeSpan.Zero`), so a stamp change rejects every existing session of that user on its next request. The validation is added to the existing cookie events without changing their `401`/`403` API behavior.
- Successful security stamp validation never renews or reissues the authentication cookie; the ticket keeps its original issue and expiry times. Slice 06 session-lifetime behavior must build on per-request stamp validation and this no-renewal rule.
- Logout rotates the security stamp and ends all sessions of that user on all devices. (Confirmed by the user in Slice 04.)
- Logout uses `POST /api/auth/sign-out`, available to a normal or restricted session through the `RecognizedSession` policy and protected by the `X-CSRF-TOKEN` anti-forgery header; the request has no body. The stamp is rotated through `UserManager` inside the SQLite busy retry policy, and only after that change is committed is the authentication cookie cleared; success returns `204 No Content`. A request without a valid session, including a revoked session that sends a previously valid anti-forgery token, returns `401`. A missing or invalid anti-forgery token on a valid session returns `400` and leaves the stamp and session unchanged. If the stamp rotation still fails after all retry attempts, the API returns `500`, does not clear the cookie, and does not report a successful logout. (Confirmed by the user in Slice 04.)
- The frontend clears the authenticated state and private client data and shows the login page only after the server answers the logout request with `204` or `401`; it treats `401` as "already signed out", not as an error. On `500` or a network failure, it clears nothing, stays on the current page, and reports that logout failed. After logout, the frontend obtains a fresh anti-forgery token before the next sign-in. (Confirmed by the user in Slice 04.)
- Request DTOs carrying submitted credentials redact them from their string representation so framework diagnostics at any log level cannot record submitted passwords or submitted sign-in usernames.
- An administrator can deactivate an account and reset its password.
- Deactivating a user account requires explicit confirmation but no reason, unlike vehicles and drivers. No reason is stored in the account or the audit entry.
- Reactivating a user account always issues a new server-generated temporary password through the same one-time dialog as creation and reset, and the user must change it at the next sign-in. The previous password never works again. Deactivation usually means the person left, so a returning user gets new credentials.
- A deactivated account is read-only except for reactivation. It stays visible in the user list and through `GET /api/users/{id}`, but its profile and role cannot be changed, its password cannot be reset, and it cannot be unlocked. The UI shows these actions disabled, not hidden, with a short explanation. A deactivated administrator therefore stays eligible for `--recover-admin`. To change a returning user's details, the administrator reactivates the account, corrects the profile and role, and only then hands over the temporary password.
  - The user list has one place for the status action in each row: an active account shows `Deaktiviraj`, and a deactivated account shows `Ponovo aktiviraj` instead. `Deaktiviraj` is therefore not shown on a deactivated account, and `Ponovo aktiviraj` is not shown on an active account. `Ponovo aktiviraj` is blocked by a rule only while six or more accounts are active, with the explanation `Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).` (Confirmed by the user on 2026-11-16, user-management Slice 08.)
- Effects of the administrator account actions:
  - A password reset and a reactivation each write, in one transaction: a new password hash, `MustChangePassword = true`, `LockoutEnd = null`, `AccessFailedCount = 0`, and a rotated security stamp; a reactivation also writes `IsActive = true`. When an active lockout is cleared, the audit `Changes` record it (for example `LockoutCleared`).
  - Resetting the password of a deactivated account is rejected, with a message pointing to reactivation.
  - Unlock writes only `LockoutEnd = null` and `AccessFailedCount = 0`. It changes neither the password nor the sessions.
  - Unlocking a deactivated account is rejected. Unlocking an account that is not locked is a no-op without an audit entry.
  - In the UI, the unlock action of an account that is not locked is disabled, not hidden, with a short explanation. (Confirmed by the user on 2026-11-03.)
- The system must reject account deactivation or a role change if it would leave no active administrator. Because an administrator cannot deactivate or change the role of their own account, the acting administrator normally remains active, so this rule mainly guards the race in which two administrators act on each other at the same time; it must therefore be evaluated inside the transaction on freshly read data. The local recovery command is not a substitute for this regular safeguard.
  - An active administrator is an account with `IsActive = true` whose only role is `Administrator`, determined with `UserRoles.TryGetSingleRole`. A temporarily locked account and an account with a pending password change count. A deactivated account and an account with several roles or no role do not.
  - The check runs only when the target account currently counts as an active administrator and the action would remove that status. Correcting a `Neispravna uloga` account or deactivating an operator never triggers it.
  - The six-account limit is a separate count: it includes every account with `IsActive = true`, whatever its roles.
- A role change ends all sessions of the affected user by rotating the security stamp, the same immediate mechanism as reset and deactivation (per-request stamp validation, `ValidationInterval = TimeSpan.Zero`). The user's next request gets `401`, the existing confirmed-loss handling clears private client data, and the user signs in again with the new role.
  - The last-active-administrator check runs first. A rejected role change ends no session.
  - Saving the same role again is a no-op and ends no session.
  - Editing a name, email, or phone number ends no session.
- An administrator cannot deactivate, reset the password of, unlock, or change the role of their own account. The API rejects these actions, and the UI shows them disabled, not hidden, with a short explanation that another administrator can do this. Password changes on one's own account go through the voluntary change at `/lozinka`. An administrator can still edit their own first name, last name, email, and phone number.
- Every successful administrator user-management action (create, edit, role change, deactivate, reactivate, password reset, unlock) adds one row to the append-only `AuditEntries` table, in the same transaction as the change; a failed audit write rolls the change back.
  - The entry follows the recovery entry's shape, with a new actor type for a signed-in user and the acting administrator in `ActorUserId` and `ActorName`.
  - A profile edit uses the operation `UserProfileUpdated`. Its `Changes` lists only the changed fields among `FirstName`, `LastName`, `Email`, and `PhoneNumber`, each as `{ Old, New }`. (Confirmed by the user on 2026-11-10, user-management Slice 05.)
  - The actor type is `SignedInUser`. Account creation uses the operation `UserCreated`; its `Changes` lists `Username`, `FirstName`, `LastName`, `Email`, `PhoneNumber`, `Role`, `IsActive`, and `MustChangePassword`, each as `{ Old: null, New: value }`, plus `TemporaryPasswordGenerated: true`. (Confirmed by the user on 2026-11-07, user-management Slice 04.)
  - A role change uses the operation `UserRoleChanged`. Its `Changes` is `{ "Roles": { "Old": [...], "New": [role] }, "SecurityStampRotated": true }`: `Old` lists every role the account had before, sorted ordinally (empty for an account without a role, several for an account with several roles), and `New` lists the one requested role. (Confirmed by the user on 2026-11-11, user-management Slice 06.)
  - A deactivation uses the operation `UserDeactivated`. Its `Changes` is `{ "IsActive": { "Old": true, "New": false }, "SecurityStampRotated": true }` and contains no reason. (Confirmed by the user on 2026-11-16, user-management Slice 07.)
  - A reactivation uses the operation `UserReactivated`. Its `Changes` has the same fields as the administrator recovery entry, always all of them: `IsActive` `{ "Old": false, "New": true }`, `LockedOut` `{ Old, "New": false }` (`Old` is true only when a lockout was still running, so the entry records a cleared lockout without claiming one when none was running), `LockoutEnd` `{ Old, "New": null }`, `AccessFailedCount` `{ Old, "New": 0 }`, `MustChangePassword` `{ Old, "New": true }`, `PasswordReplaced: true`, and `SecurityStampRotated: true`. (Confirmed by the user on 2026-11-16, user-management Slice 08.)
  - A password reset uses the operation `UserPasswordReset`. Its `Changes` records facts only: `{ "PasswordReplaced": true, "SecurityStampRotated": true }`, plus `"LockoutCleared": true` only when a lockout was still running. When no lockout was running, `LockoutCleared` is absent, not `false`. (Confirmed by the user on 2026-11-17, user-management Slice 09.)
  - An unlock uses the operation `UserUnlocked`. Its `Changes` lists only the fields whose value changed: always `LockoutEnd` `{ Old, "New": null }`, and `AccessFailedCount` `{ Old, "New": 0 }` only when the count was not already 0. Identity resets the count when it locks an account, so most entries contain only `LockoutEnd`. (Confirmed by the user on 2026-11-18, user-management Slice 10.)
  - `Changes` contains the previous and new values of the fields that changed, including email and phone. A password reset records only facts such as `PasswordReplaced` and `SecurityStampRotated`. An entry never contains a password, password hash, security stamp, or token.
  - Rejected attempts and no-ops, such as saving the same role, are not audited. Rejections go to the technical log only.
  - The table remains write-only: this feature adds no endpoint or screen for reading it. An audit viewer is a separate, deferred feature.
- User-management API: one controller at `/api/users`, protected by the `Administrator` policy described under "Roles and permissions". Every write requires the `X-CSRF-TOKEN` anti-forgery header.
  - `GET /api/users`: filters, sorting, and page are query parameters. Returns `200` with the paged rows and the active-account count.
  - `GET /api/users/{id}`: returns `200` with the user, including `concurrencyStamp`. The edit form uses it to get a fresh stamp and to reload an account after a `409`, even when the account no longer matches the list's filters or page.
  - `POST /api/users`: the body is username, first name, last name, email, phone, and role. Returns `201` with `{ user, temporaryPassword }` and a `Location` header pointing to `GET /api/users/{id}`.
  - The user returned by `GET /api/users/{id}` and in write responses is `UserDto`: the ten fields of `UserListItemDto` plus `concurrencyStamp`. `UserListItemDto` stays unchanged. The create response is `CreateUserResponseDto { user: UserDto, temporaryPassword }`. (Confirmed by the user on 2026-11-07, user-management Slice 04.)
  - `PUT /api/users/{id}/profile`: the body is first name, last name, email, phone, and `concurrencyStamp`. Returns `200` with the updated user.
    - A `username` in the body is ignored, like any unknown JSON member (the framework default); the username never changes, and the request schema has no username field. (Confirmed by the user on 2026-11-10, user-management Slice 05.)
  - `PUT /api/users/{id}/role`: the body is role and `concurrencyStamp`. Returns `200` with the updated user.
  - `POST /api/users/{id}/deactivate`: no body. Returns `200` with the updated user.
  - `POST /api/users/{id}/reactivate`: no body. Returns `200` with `{ user, temporaryPassword }`.
  - `POST /api/users/{id}/password-reset`: no body. Returns `200` with `{ user, temporaryPassword }`.
  - `POST /api/users/{id}/unlock`: no body. Returns `200` with the updated user.
  - A response that carries a temporary password has the shape `{ user, temporaryPassword }`. The client caches only `user`; the password goes only to the one-time dialog.
  - A role change is its own dialog and is not a field on the profile edit form, because each save changes `ConcurrencyStamp`. Write responses return the user with the new stamp, so the client can update the row without a refetch.
  - The UI recognizes the administrator's own row by comparing usernames: `CurrentSessionDto` already contains `Username`, and usernames are immutable.
- User-management page:
  - It is a single page at `/korisnici`, guarded by a new `AdministratorRoute` nested inside `NormalSessionRoute`. The guard checks `session.role === "Administrator"` and sends anyone else to `/` without a message. The guard is a convenience; the API enforces access.
  - The side menu shows a `Korisnici` entry only to administrators. (The earlier home-page link and "no shared navigation menu" rule were replaced by the side menu on 2026-11-20; see "Application look and navigation".)
  - Create, edit profile, change role, and the deactivate and reset confirmations are dialogs on this page and have no routes of their own. Since the UI restyle, create and edit profile open as the side panel, a variant of the dialog that follows the same rules (see "Application look and navigation").
    - Unlock also asks for confirmation in a dialog (`Otključavanje korisnika`) before it sends the request, like deactivate and reset, so its write failures appear in that dialog through the shared handling. (Confirmed by the user on 2026-11-18, user-management Slice 10.)
  - An empty `403` to a list read shows `Nemate pravo pristupa ovoj stranici.` and does not end the session.
  - After a `409` `USER_VERSION_CONFLICT`, the profile dialog shows the conflict message, reloads the account through `GET /api/users/{id}`, and replaces the typed values with the reloaded values and stamp; the administrator then enters the change again. (Confirmed by the user on 2026-11-10, user-management Slice 05.)
  - After a `409` `USER_VERSION_CONFLICT`, the change-role dialog shows the conflict message, reloads the account through `GET /api/users/{id}`, and resets the role choice to the reloaded role (no choice for a `Neispravna uloga` account) with the reloaded stamp; the administrator then chooses again. (Confirmed by the user on 2026-11-11, user-management Slice 06.)
  - Dialog rules for every user-management dialog (create, edit profile, the one-time password, and the dialogs of later slices). (Confirmed by the user on 2026-11-10, user-management Slice 05.)
    - Focus stays in the dialog: Tab from its last control goes to the first, Shift+Tab from the first goes to the last, and the page behind it is inert and cannot receive focus.
    - While a dialog is open, the session UI stays visible above it and operable: the idle warning with `Nastavi sesiju`, the absolute warning, and the `Provera sesije` screen with `Pokušaj ponovo`.
    - When the session check hides the private content, an open dialog is hidden with it.
    - While a session warning is visible, its controls join the Tab cycle (dialog last → `Nastavi sesiju` → dialog first; Shift+Tab mirrors this). Focus is never moved to the warning automatically.
    - When the warning closes while focus is on its control (for example after `Nastavi sesiju` succeeds), focus returns to the dialog control that last had focus, not to the page.
    - While the session check hides the content, the dialog handles no keys: Tab is not redirected into the hidden dialog, so focus can reach `Pokušaj ponovo`, and Escape does not close it.
    - While focus is in a session warning, Escape does nothing: it does not close the warning or the open dialog, and it does not continue the session. (Confirmed by the user on 2026-11-11, user-management Slice 06.)
  - Buttons blocked by a rule: every button that a rule blocks, for example the user-list row actions on the own row or on a deactivated account (edit profile, change role, and the deactivate, reset, and unlock actions of Slices 07–10), `Ponovo aktiviraj` at the active-account limit, and `Novi korisnik` at the active-account limit. This rule defines how the "disabled, not hidden, with a short explanation" requirement above is shown. (Confirmed by the user on 2026-11-14, user-management Slice 06.)
    - The button uses the not-allowed cursor and looks dimmed. It stays focusable: it carries `aria-disabled="true"`, not `disabled`, and a click, Enter, or Space does not run the action. Since the UI restyle, a click or tap toggles the reason bubble (changed by the user on 2026-11-21, see "Application look and navigation").
    - The reason is not shown as text below the button. It is a tooltip that appears on hover and on keyboard focus, stays while the pointer is over it, and hides on Escape without moving focus. The tooltip is linked to the button through `aria-describedby`. Exception since the UI restyle: an action inside a row's `Još` menu shows its reason as visible text on the item's second line (confirmed by the user on 2026-11-21, see "Application look and navigation").
    - Only a button that is busy waiting for the server is `disabled` and keeps the wait cursor, for example `Sačuvaj` during a save, or `Novi korisnik` before the list and its active-account count have loaded.
  - The one-time password dialog and its state are rendered above `<Routes>`, so in-app navigation such as browser Back cannot close it: the page underneath may change while the dialog stays open and blocks interaction with that page. It closes only through its explicit button. The router stays `BrowserRouter`; `useBlocker` is not used.
  - The password lives only in React state, never in `sessionStorage`, `localStorage`, or the URL. A confirmed loss of the session clears it with other private data; the administrator signs in again and runs a reset to get a new one.
  - While the dialog is open, a `beforeunload` warning covers reload and tab close. The warning is removed when the dialog closes.
    - The same warning also covers every other navigation that leaves the document, for example browser Back after the page was opened by a typed URL or a reload. That is not in-app navigation, and the application does not prevent it: if the administrator stays, the dialog remains open; if they leave, the dialog closes, although the browser may bring it back on Forward from its back/forward cache. (Confirmed by the user on 2026-11-09.)
  - A user-management write that gets a connectivity failure (no response, the 30-second timeout, `502`, `504`, or a `503` without `DATABASE_BUSY`) has an unknown outcome: the change may already be committed. (Confirmed by the user on 2026-11-02.)
    - The dialog stays open and keeps the input. It shows `Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje naloga pre ponovnog pokušaja.` For create, reactivate, and password reset it adds `Ako je izmena sačuvana, novu privremenu lozinku dobijate resetovanjem lozinke.`
    - The users list and that account's query are marked stale, so the next successful read shows the true state. Nothing is resent automatically; the administrator may save again by hand.
    - There are no idempotency keys and no server changes. A repeated save is safe because of existing server rules: profile and role saves get `409 USER_VERSION_CONFLICT`, create gets `400 USERNAME_TAKEN`, deactivate and reactivate get `ACCOUNT_ALREADY_INACTIVE` and `ACCOUNT_ALREADY_ACTIVE`, unlock returns `200` without an audit entry, and a password reset runs again, replacing a password that was never shown and adding a second audit entry. A temporary password lost in transit is not recoverable; the administrator runs a reset.
    - Frontend only: after a connectivity failure, the dialog remembers that its last attempt had an unknown outcome. If the manual save again then returns `USER_VERSION_CONFLICT`, `USERNAME_TAKEN`, `ACCOUNT_ALREADY_ACTIVE`, or `ACCOUNT_ALREADY_INACTIVE`, the form shows that error's normal message and adds `Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje naloga u listi.` For create and reactivate it also adds `Ako je nalog sačuvan, novu privremenu lozinku dobijate resetovanjem lozinke.` The flag clears only when a save from the dialog gets a successful (`2xx`) reply or when the dialog closes. Every other reply keeps it, including `503 DATABASE_BUSY`, a `400` `ValidationProblemDetails`, and `500`, because they say nothing about whether the earlier attempt was committed. Keeping the flag longer is harmless because the hint appears only with the four codes above. (Refined by the user on 2026-11-02.)
- User-management rejections:
  - Missing required fields and field format errors return `400` all at once as the framework's `ValidationProblemDetails`, so the form shows every field error in one pass. `errors` maps each field to its messages, and there are no per-field error codes.
    - Validation is done by data-annotation attributes on the request DTOs, with small custom attributes where needed, so the automatic `[ApiController]` response reports everything before the service runs. There is no custom response factory.
    - Attributes check the trimmed value, so a value of only whitespace counts as blank. The service still trims before saving. Format attributes ignore blank values, so an empty required field shows only its required message.
    - The keys of `errors` are camelCase and match the JSON request names. `SystemTextJsonValidationMetadataProvider` is registered in `ModelMetadataDetailsProviders`, which applies to every controller, and a test checks the keys.
      - Verified on .NET 10 (infrastructure Slice 04): the provider has no effect on the constructor parameters of a positional record; their keys stay PascalCase. `SignInRequestDto`, `PasswordChangeRequestDto`, and `MandatoryPasswordChangeRequestDto` were therefore converted to records with `[Required]` properties, keeping the password redaction in `PrintMembers`. The C# `required` modifier is not used on these properties: System.Text.Json would reject a missing member as a JSON error (keys `$` and `request`) instead of field errors. (Confirmed by the user on 2026-11-04.)
    - Every attribute has an explicit Serbian message:
      - `username`: `Korisničko ime mora imati od 3 do 50 karaktera i može sadržati samo slova a-z i A-Z, cifre i znakove - . _ @ +.`
      - `firstName`: `Ime je obavezno i može imati najviše 100 karaktera.`
      - `lastName`: `Prezime je obavezno i može imati najviše 100 karaktera.`
      - `email`: `E-pošta nije u ispravnom formatu ili je duža od 256 karaktera.`
      - `phoneNumber`: `Broj telefona može imati najviše 32 karaktera.`
      - `role`: `Izabrana uloga nije ispravna.`
      - `concurrencyStamp` (profile edit): required, `Verzija naloga je obavezna.` A missing or blank stamp is a field error, not a `409`. The dialog never sends a blank stamp, so it shows this error only as the generic form error. (Confirmed by the user on 2026-11-10, user-management Slice 05.)
      - `concurrencyStamp` (role change): the same rule and message as for the profile edit; a missing or blank stamp is a field error, not a `409`. (Confirmed by the user on 2026-11-11, user-management Slice 06.)
    - Malformed JSON keeps the framework's default response, and the form shows a general error.
  - The frontend tells the two `400` shapes apart by `errors` and `code`. It shows each `errors` message beside its field and `USERNAME_TAKEN` beside the username field, not as a general form error.
  - State and business rules return only the first failing rule, as `ApiErrorDto { code, message }`:
    - `400` `USERNAME_TAKEN` — `Korisničko ime je već zauzeto.` This covers a username taken by a deactivated account. When two creates race for one username, the unique index rejects the second, and that must also return this error, not `500`.
    - `400` `ACTIVE_ACCOUNT_LIMIT_REACHED` — `Dostignut je najveći dozvoljeni broj aktivnih naloga.` Applies to create and reactivate when six or more accounts are active.
    - `400` `LAST_ACTIVE_ADMINISTRATOR` — `Mora ostati bar jedan aktivan administrator.`
    - `400` `ACCOUNT_ALREADY_INACTIVE` — `Nalog je već neaktivan.` Applies to deactivate.
    - `400` `ACCOUNT_ALREADY_ACTIVE` — `Nalog je već aktivan.` Applies to reactivate.
    - `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.` Applies to password reset.
    - `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan i ne može se otključati.` Applies to unlock.
    - `400` `ACCOUNT_INACTIVE` — `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.` Applies to profile edit and role change.
    - `403` `OWN_ACCOUNT_ACTION_FORBIDDEN` — `Ovu radnju nad vašim nalogom može da izvrši drugi administrator.`
    - `404` `USER_NOT_FOUND` — `Korisnik nije pronađen.`
    - `409` `USER_VERSION_CONFLICT` — `Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`
  - `409` stays reserved for optimistic concurrency conflicts, so a taken username and the account limit use `400`.
  - The re-check of the acting administrator inside the transaction returns `401` for a missing or inactive administrator or a changed security stamp, and an empty `403` for any other failure of the administrator check.
  - Checks run in this order: request format, acting administrator, target account exists (`404`), own account (`403`), stale stamp (`409`), state and business rules (`400`).
  - For create, `USERNAME_TAKEN` is checked before `ACTIVE_ACCOUNT_LIMIT_REACHED`: when both apply, the response is `USERNAME_TAKEN`. (Confirmed by the user on 2026-11-07, user-management Slice 04.)
  - A stale request that repeats the same role gets `409`, not a no-op. With a current stamp, saving the same role or the same profile returns `200` without an audit entry. Unlocking an account that is not locked returns `200` without an audit entry.
- There is no public registration or password reset by email.
- Temporary passwords for administrator account creation and administrator password reset are generated only by the server. The administrator cannot choose a custom temporary password through the UI or API.
  - The generated password is random, satisfies the password policy, and contains no look-alike characters (`0`/`O`, `1`/`l`/`I`), because the administrator may read it aloud or write it down for the user.
  - It is returned exactly once, in the create, reset, or reactivate response, with `Cache-Control: no-store`. It is never logged, never written to the audit trail, and never kept in the TanStack Query cache.
  - The administrator sees it in a one-time dialog with a copy button and hands it to the user. The dialog does not close on an outside click; it closes only through an explicit button meaning "I've copied it". After account creation, the dialog also shows the username, so the administrator can spot a typo before handing the credentials over.
  - It cannot be displayed again. If the dialog is closed or the response is lost, the administrator runs a reset to obtain a new one.
  - `--bootstrap-admin` and `--recover-admin` keep the operator-typed temporary password because they run locally and have no response to return a generated one in.
- The initial administrator account is created with the local interactive command `TransportManager.Api.exe --bootstrap-admin` before the service is started for the first time.
- Bootstrap runs only when no administrator account exists yet; a later attempt is rejected and recorded.
- The username and temporary password are entered interactively on the server, and the password is entered using hidden input and confirmed.
- The temporary password must not be a command-line argument, hardcoded value, `.env` value, configuration value, or log content.
- ASP.NET Core Identity stores only the password hash, and the first sign-in requires the temporary password to be changed.
- Recovery of the sole administrator uses the local elevated command `TransportManager.Api.exe --recover-admin` on the server computer.
- The recovery command is not a web endpoint and is not available over the network; it requires an elevated Windows administrator process.
- The command selects an existing administrator account and receives a new temporary password using hidden input; it does not reveal the existing password or silently create an additional administrator.
- Recovery reactivates or unlocks the selected account when necessary, updates the Identity security stamp, and terminates all of its existing sessions.
- The recovered administrator must change the temporary password at the next sign-in.
- The recovery event is recorded as a local system operation in protected technical and audit records.
- Administrator recovery implementation (confirmed by the user in Slice 07):
  - Elevation is checked with `Environment.IsPrivilegedProcess`: an elevated administrator token on Windows, root on Unix. It is the first step of `--recover-admin`, before any console input, database connection, or account read. A refused run exits non-zero with a message on stderr and changes nothing. No flag, environment variable, configuration value, or Development-only switch bypasses the check; tests replace it only through dependency injection.
  - Order: elevation check, database file check, pre-migration backup and pending migrations, production seed, account list, username, temporary password and confirmation, recovery. The full resolved database path is always printed before the account list.
  - The database path is resolved from the configured connection string as SQLite resolves it (relative to the current directory). A data source that is not a plain file path is refused. A missing file is refused with its full path, and no file, directory, or database is created. Pending migrations are applied only to an existing database file, outside the recovery transaction; a migration failure ends the command non-zero without any recovery attempt.
  - Eligibility uses the sign-in role rule: an account is recoverable only when its only role is `Administrator`. Accounts with several roles are refused; fixing roles belongs to user management.
  - The list shows only eligible accounts, sorted by username (ordinal), with username and status only: `neaktivan`/`aktivan` from `IsActive`, and `zaključan` when `LockoutEnd` is later than the current time. The operator types the username, which is looked up with the sign-in normalization. An unknown username, a non-administrator, a multi-role administrator, and empty input all produce the same message, a non-zero exit, and no changes, without a second prompt. Eligibility is checked again inside the recovery transaction.
  - When no account has the `Administrator` role, the command refers to `--bootstrap-admin` (which then works, with a username that does not exist yet). When administrators exist but none is eligible, it refuses without that reference.
  - Successful recovery writes, in one transaction: `IsActive = true`, `LockoutEnd = null`, `AccessFailedCount = 0`, a new password hash that satisfies the password policy, `MustChangePassword = true`, and a rotated security stamp. `LockoutEnabled`, names, username, email, and roles are not changed. Any failure rolls back all of these and the audit entry.
  - Each successful recovery adds one row to the append-only `AuditEntries` table in the same transaction: `OccurredAtUtc`, `ActorType = LocalSystemOperation`, `ActorUserId = null`, `ActorName` (the operating-system account `DOMAIN\user`), `Operation = AdministratorRecovery`, `EntityType = User`, `EntityId` (user Id), `EntityKey` (username), and `Changes` (previous and new `IsActive`, locked-out state, `LockoutEnd`, `AccessFailedCount`, `MustChangePassword`, plus `PasswordReplaced` and `SecurityStampRotated`). It never contains a password, password hash, security stamp, or token. The audit repository can only add entries; no endpoint reads them.
  - Refused attempts are not written to the audit table. They are logged at Warning (migration failure at Error) with the operating-system account and the reason, never with a password or a typed username.
- Local command-line rules (confirmed by the user in Slice 07): `--bootstrap-admin` and `--recover-admin` must each be the only argument; for both, the database is selected only through the environment variable `ConnectionStrings__DefaultConnection`. Before the host is built, the application rejects, with a Serbian message on stderr naming the argument and a non-zero exit (for an argument containing `=`, only the part up to and including `=` is shown and the value is replaced by `…`, for example `--recover-admin=…`, because the value may be a password; an argument without `=` is shown unchanged; the argument text is never logged): a local command combined with any other argument; an argument whose name (case-insensitive, before `=`, with `/name` treated as `--name`) starts with `--bootstrap` or `--recover` but is not exactly a local command; any single-dash argument; and a `--name` or `/name` without `=` that is the last argument or is followed by an argument starting with `--`. Values consumed by a preceding name are never checked. A mistyped command therefore no longer starts the web server; legitimate `--Section:Key=value` and `--key value` overrides still work for a normal server start.
- Open items from Slice 07:
  - `--bootstrap-admin` can still create a database silently in the wrong folder.

### Bootstrap administrator profile data

- The bootstrap administrator requires a username, first name, last name,
  and temporary password.
- The bootstrap command collects the username, first name, and last name
  interactively from the local server operator.
- First name and last name are required and must not be blank.
- The temporary password is entered and confirmed interactively using hidden
  console input.
- First name and last name are not treated as credentials or secrets, but
  they must not be unnecessarily included in authentication/security logs.

The decision on cookie authentication and same-origin hosting is described in [ADR-0002](adr/0002-same-origin-cookie-authentication.md).

## Roles and permissions

- `Administrator` manages users, system settings, and all business data.
- `Operator` enters and modifies business data but does not manage users.
- `Viewer` can view, filter, search, print, and export data but cannot modify it.
- The backend is the authority for authorization; hiding controls in the frontend is not a security control.
- The user-management API is protected as a whole by a named `Administrator` authorization policy, which reads only the claims of the current principal and adds no custom authorization handler and no database query.
  - The policy requires an authenticated user, `RequiresPasswordChange` equal to `False`, and exactly one role claim, whose value is `Administrator` (for example through `RequireAssertion`). An account with several roles therefore fails it, in line with the single-role rule of `UserRoles.TryGetSingleRole`.
  - An anonymous or revoked session gets `401`. A restricted session or a session that fails the role requirement gets `403`. Both have an empty body, like the existing policies.
  - Read endpoints rely on the policy. Write endpoints also re-check the acting administrator inside the transaction on freshly read data.
  - An integration test must prove that a demoted administrator is rejected. Whether the role claim is rebuilt from the database on each request has not been tested, so the design does not rely on that assumption without this test.

## Lifecycle, audit, and concurrent changes

- All business-data changes have an audit trail separate from technical logs.
- The audit records the user, time, operation, record type and identifier, and the previous/new values of relevant changed fields.
- Regular users cannot modify audit data.
- Trips and expenses use soft delete with the time, user, and a required deletion reason.
- An operator can soft-delete trips and expenses regardless of which operator entered them, with explicit confirmation and a required reason.
- Soft-deleting a trip is blocked while it has expenses that are not soft-deleted. Before deleting the trip, associated expenses must be reassigned to another permitted ownership type or soft-deleted individually; the system does not delete them automatically and does not leave active expenses associated with a deleted trip.
- Restoring a soft-deleted trip does not automatically restore its previously soft-deleted expenses. An administrator restores the trip and each expense through separate explicit actions.
- Restoring an expense of type `Tura` is blocked while its associated trip is soft-deleted. Before restoring the expense, an administrator must restore the trip or change the expense ownership to another permitted value.
- An administrator can restore a historical expense of type `Vozilo` even when the associated vehicle is inactive. The inactive vehicle remains unavailable for creating a new expense and for newly reassigning an existing expense.
- Vehicles and drivers do not use soft delete; they use the explicit state `Aktivan/Neaktivan`.
- Only an administrator can deactivate a vehicle or driver, with explicit confirmation and a required reason. An operator cannot deactivate a vehicle or driver. (Changed by the user on 2026-11-18; this replaces the earlier rule that allowed an operator to deactivate.)
- The deactivation reason is stored on the vehicle or driver itself, together with the deactivation time and the acting administrator (the user identifier and the administrator's full name `Ime Prezime` at that moment, for example `Petar Jović`), and is also written to the audit entry. (Confirmed by the user on 2026-11-18; the stored name was refined to the full name on 2026-11-19, while the audit entry's `ActorName` stays the username, as in user management.)
  - The app shows them on an inactive row: the `Neaktivan` label has a tooltip such as `Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato 15.11.2026.`
  - Reactivation clears the stored reason, time, and actor; earlier deactivations remain in the audit trail.
- Deactivating and reactivating a vehicle or driver do not use the optimistic-concurrency version, like user accounts. They check the current state inside the transaction on freshly read data and are rejected with a stable error code only when that state no longer allows the action, for example deactivating an already inactive vehicle (`Vozilo je već neaktivno.`) or reactivating an already active driver. A status change, driver change, or edit made by someone else in the meantime does not block them. (Confirmed by the user on 2026-11-18.)
- A deactivated vehicle or driver cannot be selected for a new trip, expense, or new assignment but remains visible in historical records and reports.
- A deactivated vehicle or driver is read-only except for reactivation, for every role including the administrator. (Confirmed by the user on 2026-11-18.)
  - Its data, its operational status, and its driver assignment cannot be changed. The server rejects such a change with a stable error code and changes nothing.
  - Like a deactivated user account, it stays visible in its list. The UI shows the blocked actions disabled, not hidden, with a short Serbian explanation (for example `Neaktivan vozač se ne može menjati.`), following the existing rule for buttons blocked by a rule.
  - To correct data on a deactivated record, an administrator reactivates it, edits it, and deactivates it again with a reason; each step writes its own audit entry.
- Deactivating a vehicle automatically removes its current driver assignment but does not deactivate the driver or change historical trips.
- Deactivating a driver removes their current vehicle assignment but does not change historical trips.
- Only an administrator can restore a soft-deleted trip/expense or reactivate a vehicle/driver.
- A reactivated vehicle receives the operational status `AVAILABLE` (`Slobodno`) and remains without a currently assigned driver; the previous status and assignment are not restored automatically.
- An operator cannot deactivate or manage the lifecycle of countries, cities, VAT rates, or other reference data; an administrator has that right.
- A viewer has no right to soft-delete, deactivate, restore, or reactivate.
- The first version has no function for physically deleting business or audit data; data is retained without a time limit.
- Used reference data and users are deactivated instead of deleted.
- Vehicles, drivers, trips, and expenses use optimistic concurrency. A stale change must not overwrite a newer one, and the API returns `409 Conflict`. (Drivers added by the user on 2026-11-18.)
- User accounts use Identity's `ConcurrencyStamp` as the version token, without a separate version column.
  - Profile edit and role change send the version the client saw and return `409 Conflict` when the account has changed since then. The check compares the stamp the client sent (set as `OriginalValue` or compared explicitly), never the freshly loaded value. Because the stamp changes on every user update, a user's own sign-out, failed sign-in, or password change can also cause a `409`; the administrator reloads and saves again.
  - Deactivate, reactivate, reset, and unlock do not use a version. They check the current state inside the transaction on freshly read data and reject the action with a stable error code when that state no longer allows it.
  - The acting administrator is also re-checked inside the transaction; an administrator demoted or deactivated a moment earlier is refused.
  - `ConcurrencyStamp` may be sent to the client. `SecurityStamp` never is.

The context of the data-retention decision is described in [ADR-0003](adr/0003-audit-soft-delete-and-no-purge.md).

## Vehicles, drivers, and mileage

- Scope of the vehicles-and-drivers management feature (confirmed by the user on 2026-11-18):
  - Included: separate vehicle and driver pages, each with a server-side paginated, filtered, searchable, and sortable list; creating and editing vehicles and drivers; assigning and removing a vehicle's current driver; changing a vehicle's operational status; deactivation with a required reason and reactivation (both administrator only); the `Uskoro ističe` and `Isteklo` warnings for registration expiration and the next inspection on the vehicle list.
  - Until trips exist, the displayed estimated mileage equals the starting mileage and is still labeled as estimated; trip distances are added when the trips feature is implemented.
  - The vehicle operational statuses are the three seeded values only. This feature adds no administrator screen for managing status definitions.
  - Deferred to later features: Excel export and print views of the vehicle and driver lists (to be designed once for all business lists), expiration warnings on the dashboard (with the dashboard feature), and administrator management of vehicle-status definitions.
- The driver (`Driver`, displayed in the Serbian UI as `Vozač`) is a separate entity and can be active or inactive.
- A driver has separate required `Ime` and `Prezime` text fields, optional `Broj telefona` and `Napomena` fields, and a system-internal identifier.
- First name and last name are not unique; different drivers may have the same name and are distinguished by the internal identifier.
- A new driver is created as `Aktivan`.
- The driver's license number and its expiration date are not part of the first version.
- A vehicle can optionally have a currently assigned driver.
- A driver can be the currently assigned driver of at most one vehicle at a time. (Confirmed by the user on 2026-11-18.)
  - Saving a vehicle with a driver who is already assigned to another vehicle is rejected with a stable error code; the Serbian message names the other vehicle's registration plate, for example `Vozač je već dodeljen vozilu BG 253-KL.` Nothing is changed.
  - The system never moves a driver automatically. To move a driver, the user first removes the driver from the other vehicle and then assigns the driver to the new one; each save changes only the vehicle being edited and writes its own audit entry.
  - The rule is enforced by a database unique constraint on the vehicle's current-driver reference (ignoring vehicles without a driver), so it also holds when two saves happen at the same time; a violation caused by such a race is reported with the same error code.
- A completed trip must reference the driver who completed it.
- Selecting a vehicle can preselect its currently assigned driver, but the operator can select a different driver for the specific trip.
- Changing the vehicle's current driver does not change historical trips.
- A vehicle's estimated mileage equals its starting mileage when the vehicle was entered plus the sum of the distances of all its trips that are not soft-deleted.
- Starting mileage is a required nonnegative value in whole kilometers; the value `0` is permitted.
- Starting mileage stays editable after the vehicle is created, through `Izmeni`, by an operator or an administrator, so that an entry error can be corrected. The change immediately changes the derived estimated mileage, and the audit entry records the old and new values. (Confirmed by the user on 2026-11-18.)
- Creating, editing, moving, soft-deleting, and restoring a trip changes the derived estimated mileage of the affected vehicles.
- The value must be clearly labeled as estimated, not as the exact odometer reading.
- The vehicle operational status (`VehicleStatus`) is a reference entity separate from the vehicle lifecycle state `Aktivan/Neaktivan`.
- The initial vehicle-status values are exactly the stable English codes `AVAILABLE`, `IN_SERVICE`, and `ON_TRIP`, stored in the database and used in the API, and displayed in the Serbian UI as `Slobodno`, `Na servisu`, and `Na turi`. (Confirmed by the user on 2026-11-18; this replaces the earlier Serbian codes `SLOBODNO`, `NA_SERVISU`, and `NA_TURI`, in line with `CONTEXT.md` and the `AGENTS.md` naming rule.)
- A new vehicle is created as `Aktivan` with the operational status `AVAILABLE` (`Slobodno`); the current driver can optionally be assigned during entry or later.
- The operator changes the vehicle's operational status manually; the status is not derived automatically from completed trips because the first version has no planning or currently active trip tracking.
- Vehicle changes are split into separate actions, each with its own endpoint, its own audit entry, and the vehicle's optimistic-concurrency version check (`409 Conflict` when stale). (Confirmed by the user on 2026-11-18.)
  - `Izmeni` (edit): registration plate, make, model, starting mileage, registration expiration date, next inspection date, and consumption norm (`Normativ potrošnje`). It does not change the operational status or the current driver.
  - `Promeni status` (change status): a small dialog on the vehicle row with one choice of operational status.
  - `Dodeli vozača` (assign driver): a small dialog on the vehicle row that assigns a driver or removes the current one.
    - Choosing the driver who is already the vehicle's current driver (for example Marko is on `BG 253-KL` and Marko is chosen again for `BG 253-KL`), or removing the driver from a vehicle that has none, is a successful no-op. The server first runs all checks in the agreed order (vehicle exists, version is current, vehicle is active, driver exists and is active), so a stale version still returns `409` and an inactive vehicle still returns `VEHICLE_INACTIVE`. When the chosen driver equals the current one, nothing is written to the database: the response is success with the vehicle's current state, the version is not raised, and no audit entry is written. The service checks this condition explicitly in code, not through EF Core change tracking, and a test covers both cases. (Confirmed by the user on 2026-11-19.)
  - Every successful action changes the vehicle's version, so an edit form opened earlier gets `409 Conflict` after a status change or driver change, and the user reloads and saves again.
- Version storage for vehicles and drivers (confirmed by the user on 2026-11-19): each table has an integer `Version` column, configured as the EF Core concurrency token. A new record starts at `1`, and the service adds 1 on every save that changes the record. The API exposes it as `version` (a number) in the vehicle and driver responses, and the versioned write requests send back the `version` the client loaded. The check compares the sent value (set as the `OriginalValue` or compared explicitly), never the freshly loaded value. Example: an edit form loaded at version `4`; someone else changes the status, so the version becomes `5`; saving the form with `4` returns `409 Conflict` and changes nothing. User accounts keep Identity's `ConcurrencyStamp`.
  - Every write that changes a vehicle or driver row raises that row's version by 1, including writes that do not check the version: edit, status change, driver assignment or removal, deactivation, reactivation, and the automatic removal of a deactivated driver from their vehicle (which raises the vehicle's version). Deactivating a vehicle raises only the vehicle's version, because the assignment is stored on the vehicle and the driver's row does not change. So a dialog opened before a deactivation, a reactivation, or an automatic driver removal gets `409 Conflict` on save. (Confirmed by the user on 2026-11-19.)
- Vehicle and driver error codes (confirmed by the user on 2026-11-19). They follow the user-management pattern: custom exceptions with a stable code and a Serbian message, returned as `ApiErrorDto`; `409` is used only for a stale version; state and business-rule refusals use `400`; one code may carry a different message per action. Field-format errors (length, range, an unknown status value) are the framework's `400` `ValidationProblemDetails`, without a code.
  - `404` `VEHICLE_NOT_FOUND` — `Vozilo nije pronađeno.`
  - `404` `DRIVER_NOT_FOUND` — `Vozač nije pronađen.` Also applies when the driver chosen for a vehicle (on create or through `Dodeli vozača`) does not exist.
  - `409` `VEHICLE_VERSION_CONFLICT` — `Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.`
  - `409` `DRIVER_VERSION_CONFLICT` — `Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`
  - `400` `VEHICLE_PLATE_TAKEN` — `Vozilo sa registarskom oznakom BG 253-KL već postoji.` (the normalized plate of the existing vehicle). Covers a plate held by an inactive vehicle, and a violation of the unique index when two saves race, which must return this error, not `500`.
  - `400` `DRIVER_ALREADY_ASSIGNED` — `Vozač je već dodeljen vozilu BG 253-KL.` (the other vehicle's plate). Also covers a violation of the unique index on the current-driver reference when two saves race.
  - `400` `VEHICLE_INACTIVE` — `Neaktivno vozilo se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.` Applies to edit, status change, and driver assignment or removal on an inactive vehicle.
  - `400` `DRIVER_INACTIVE` — `Neaktivan vozač se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.` Applies to editing an inactive driver.
  - `400` `DRIVER_INACTIVE` — `Neaktivan vozač se ne može dodeliti vozilu.` Applies when an inactive driver is chosen for a vehicle, on create or through `Dodeli vozača`.
  - `400` `VEHICLE_ALREADY_INACTIVE` — `Vozilo je već neaktivno.`; `400` `DRIVER_ALREADY_INACTIVE` — `Vozač je već neaktivan.` Apply to deactivate.
  - `400` `VEHICLE_ALREADY_ACTIVE` — `Vozilo je već aktivno.`; `400` `DRIVER_ALREADY_ACTIVE` — `Vozač je već aktivan.` Apply to reactivate.
  - `503` `DATABASE_BUSY` with the existing message when `SQLITE_BUSY` retries are exhausted, handled by the form as in user management.
  - A role that lacks permission (a Viewer for any change, an Operator for deactivate or reactivate) gets the existing empty `403`, without a code.
  - Check order: request format, target record exists (`404`), stale version (`409`, only for versioned actions), then state and business rules (`400`).
- Vehicle and driver pages and permissions (confirmed by the user on 2026-11-19):
  - Pages: `/vozila` (vehicles) and `/vozaci` (drivers), each inside `NormalSessionRoute` and open to every role with a normal session. The side menu shows `Vozila` and `Vozači` entries to all roles with a normal session; each entry is added by the slice that makes its page exist. (This replaced the earlier home-page links and "no shared navigation menu" rule on 2026-11-20; see "Application look and navigation". Slice 04's home-page link instruction is superseded and must be revised in planning.)
  - Buttons that a role can never use are hidden; buttons blocked only by the record's state stay disabled with a short explanation, as already decided for inactive records.
    - `Viewer`: no change buttons at all. `Novo vozilo` and `Novi vozač` are hidden, and the whole row-actions column of both lists is hidden, so the list has no empty column.
    - `Operator`: `Novo vozilo`, `Novi vozač`, `Izmeni`, `Promeni status`, and `Dodeli vozača`, disabled on an inactive record; `Deaktiviraj` and `Ponovo aktiviraj` are hidden.
    - `Administrator`: everything the operator has, plus one status-action slot per row, as in the user list: `Deaktiviraj` on an active record, `Ponovo aktiviraj` on an inactive one.
  - Backend authorization: read endpoints use the fallback normal-session policy. Create, edit, status change, and driver assignment use a new `OperatorOrAdministrator` policy in `Startup/AuthenticationPolicies.cs`: an authenticated user, `RequiresPasswordChange` equal to `False`, and exactly one role claim whose value is `Operator` or `Administrator`, reading only the current principal's claims like the `Administrator` policy. Deactivate and reactivate use the existing `Administrator` policy. A role that fails a policy, or a restricted session, gets the existing empty `403`; an unauthenticated call gets the existing empty `401`.
  - Integration tests cover both refused and allowed cases: a `Viewer` gets `403` on every write; an `Operator` gets `403` on deactivate and reactivate; an `Operator` succeeds on create, edit, status change, and driver assignment; an `Administrator` succeeds on every write, including deactivate and reactivate; an unauthenticated call gets `401`, not `403`.
- Vehicle and driver API (confirmed by the user on 2026-11-19). It follows the user-management API pattern. Every write requires the `X-CSRF-TOKEN` anti-forgery header. List query values are accepted only as the listed names, in any letter case; an unknown value, a numeric value, a comma-separated combination, or a filter or sort parameter given more than once returns `400` `ValidationProblemDetails`; an empty value is treated as absent; `search` is trimmed and a blank value means no search; a page beyond the last returns `200` with an empty list, and a page below 1 returns `400`. Sorting is always ascending.
  - `GET /api/vehicles`: query `status` (`active` default, `inactive`, `all`), `operationalStatus` (`AVAILABLE`, `IN_SERVICE`, `ON_TRIP`; absent means all), `warningsOnly` (boolean, default `false`), `search`, `sort` (`plate` default, `makeModel`, `estimatedMileage`, `nearestExpiration`), `page`. Returns `200` with a page.
  - `GET /api/vehicles/{id}`: `200` with the vehicle; used to reload after a `409`.
  - `POST /api/vehicles`: body is the edit fields plus optional `driverId`. Returns `201` with the vehicle and a `Location` header pointing to `GET /api/vehicles/{id}`.
  - `PUT /api/vehicles/{id}`: body is plate, make, model, starting mileage, both dates, consumption norm, and `version`.
  - `PUT /api/vehicles/{id}/status`: body is `status` and `version`.
  - `PUT /api/vehicles/{id}/driver`: body is `driverId` (`null` removes the driver) and `version`.
  - `POST /api/vehicles/{id}/deactivate`: body is `reason`. `POST /api/vehicles/{id}/reactivate`: no body.
  - `GET /api/drivers`: query `status` (`active` default, `inactive`, `all`), `assignment` (`all` default, `assigned`, `unassigned`), `search`, `sort` (`lastName` default, `firstName`, `vehiclePlate`), `page`. Returns `200` with a page.
  - `GET /api/drivers/{id}`, `POST /api/drivers` (`201` with `Location`), `PUT /api/drivers/{id}` (first name, last name, phone, note, and `version`), `POST /api/drivers/{id}/deactivate` (body `reason`), `POST /api/drivers/{id}/reactivate` (no body).
  - `GET /api/drivers/assignable` with optional `vehicleId`, as described under the driver picker.
  - Every write endpoint returns the full updated record with its new version: the vehicle for vehicle writes, the driver for driver writes, including `PUT .../status`, `PUT .../driver`, `POST .../deactivate`, and `POST .../reactivate`. Successful writes other than create return `200`. The frontend updates the row from that reply without an extra `GET`. A no-op driver assignment returns `200` with the unchanged vehicle.
  - `GET /api/vehicles` and `GET /api/drivers` return a page in the same shape as the user list: `items`, `page`, `pageSize` (always `25`), `totalCount`, and `totalPages` (zero when nothing matches), without the user list's active-account count.
  - One data shape per record is used for both list rows and single records, so each row carries its `version` and the `Promeni status` and `Dodeli vozača` dialogs open directly from the row.
    - Vehicle: `id`, `plate`, `make`, `model`, `startingMileage`, `estimatedMileage`, `registrationExpiresOn` with `registrationExpiryWarning`, `nextInspectionOn` with `nextInspectionWarning` (each warning `none`, `expiringSoon`, or `expired`, calculated by the server), `consumptionNorm`, `status`, `currentDriver` (`{ id, firstName, lastName }` or `null`), `isActive`, `deactivation` (`{ reason, deactivatedAt, deactivatedByName }` or `null`), and `version`.
    - Driver: `id`, `firstName`, `lastName`, `phoneNumber`, `note`, `currentVehicle` (`{ id, plate }` or `null`), `isActive`, `deactivation` (the same shape as for the vehicle), and `version`.
    - `deactivatedAt` is the moment of the deactivation as a UTC instant in ISO 8601 form, for example `2026-11-15T13:30:00Z`; the database stores it in UTC. The frontend converts it to the local date for display (`15.11.2026.`). (Confirmed by the user on 2026-11-20.)
    - The registration plate's API field is named `plate` everywhere: on the vehicle, in a driver's `currentVehicle`, and in request bodies. (The audit `Changes` uses the entity property name `RegistrationPlate`, under the audit field-name rule.)
- Vehicle and driver audit entries (confirmed by the user on 2026-11-19). Every successful vehicle or driver action adds rows to the append-only `AuditEntries` table in the same transaction as the change, following the user-management shape: actor type `SignedInUser`, the acting user in `ActorUserId` and `ActorName`, `EntityType` `Vehicle` or `Driver`, `EntityId` (the record's identifier), `EntityKey`, the operation, and `Changes` with each changed field as `{ Old, New }`. Rejections and no-ops (including re-assigning the same driver or removing a driver from a vehicle without one) are not audited.
  - Field names in `Changes` are always the entity's property names (for example `RegistrationPlate`), never the API field names (for example `plate`). This applies to every vehicle and driver field. (Confirmed by the user on 2026-11-19.)
  - `EntityKey` always holds the value after the change: the vehicle's normalized registration plate, or the driver's `Prezime Ime` (for example `Petrović Marko`). When an edit changes the plate or name, `EntityKey` is the new value and the old value stays in `Changes`.
  - Values in `Changes` use a stable form: dates as `yyyy-MM-dd` (`2026-12-20`), the consumption norm as a number (`32.5`), the operational status as its English code (`AVAILABLE`), and a driver reference as `{ "Id": 7, "Name": "Petrović Marko" }` with the name as it was at that moment, or `null` for no driver. A later rename does not change earlier entries.
  - `VehicleCreated`: every field as `{ Old: null, New }`: `RegistrationPlate`, `Make`, `Model`, `StartingMileage`, `RegistrationExpiresOn`, `NextInspectionOn`, `ConsumptionNorm`, `Status` (`AVAILABLE`), `CurrentDriver`, and `IsActive` (`true`).
  - `VehicleUpdated`: only the changed fields among `RegistrationPlate`, `Make`, `Model`, `StartingMileage`, `RegistrationExpiresOn`, `NextInspectionOn`, and `ConsumptionNorm`.
  - `VehicleStatusChanged`: `Status: { Old, New }`, for example `{ "Old": "IN_SERVICE", "New": "AVAILABLE" }`.
  - `VehicleDriverChanged` (assign, replace, or remove through `Dodeli vozača`): `CurrentDriver: { Old, New }`.
  - `VehicleDeactivated`: `IsActive: { Old: true, New: false }`, `DeactivationReason: { Old: null, New: reason }`, and `CurrentDriver: { Old, New: null }` only when a driver was removed.
  - `VehicleReactivated`: `IsActive: { Old: false, New: true }`, `DeactivationReason: { Old: reason, New: null }`, and `Status: { Old, New: "AVAILABLE" }` only when the status changed.
  - `DriverCreated`: `FirstName`, `LastName`, `PhoneNumber`, `Note`, and `IsActive` (`true`), each as `{ Old: null, New }`.
  - `DriverUpdated`: only the changed fields among `FirstName`, `LastName`, `PhoneNumber`, and `Note`.
  - `DriverDeactivated` and `DriverReactivated`: `IsActive` and `DeactivationReason`, as for the vehicle.
  - When deactivating a driver removes them from a vehicle, the same transaction writes two entries: `DriverDeactivated` on the driver, and `VehicleDriverRemovedOnDriverDeactivation` on the vehicle with `CurrentDriver: { Old: driver, New: null }`. The distinct operation name records the cause in the vehicle's own history, instead of the plain `VehicleDriverChanged`.
  - An entry never contains a password, token, or other secret. The table remains write-only; this feature adds no endpoint or screen for reading it. For driver assignment the order is: vehicle exists, vehicle version is current, vehicle is active, driver exists, driver is active, driver is not on another vehicle. Example: assigning a driver who is already on `NS 101-AB` to an inactive vehicle returns `VEHICLE_INACTIVE`.
  - Creating a vehicle may include an optional current driver, as already allowed above; a new vehicle always starts with the operational status `AVAILABLE`.
- An administrator manages vehicle-status definitions, while an operator selects an existing status on a vehicle.
- A vehicle registration plate is required and unique across all vehicles, including inactive vehicles.
- The registration plate uniqueness check ignores letter case, spaces, and hyphens, so their variations cannot produce a duplicate.
- The registration plate is normalized before storage and is then stored and displayed exclusively in uppercase in a uniform format; for example, the input `bg 253-kl` becomes `BG 253-KL`. The original input form is not retained for display.
- Registration plate format (confirmed by the user on 2026-11-18): the format is flexible, not limited to the Serbian pattern, so foreign and special plates (for example `W-12345A`) are accepted.
  - Before validation and storage, the server trims leading and trailing whitespace, collapses repeated spaces into one, and uppercases the value with `sr-Latn-RS` casing rules, so `ča 123-ab` becomes `ČA 123-AB`.
  - The normalized value contains only Latin letters (`A`–`Z` and `Č`, `Ć`, `Đ`, `Š`, `Ž`), digits, spaces, and hyphens, contains at least one letter or digit, and is 2 to 15 characters long. Otherwise the request is rejected as a field validation error.
  - The uniqueness comparison uses the normalized uppercase value with all spaces and hyphens removed, so `BG253KL`, `bg 253-kl`, and `BG 253-KL` are the same plate. It must therefore work correctly for Serbian letters, not only ASCII.
- A vehicle has two separate required text fields, `Marka` and `Model`; no separate reference catalog of manufacturers or models is introduced.
- The registration expiration date and the date of the next six-month inspection are optional calendar dates without a time component.
- When either date is entered, the application displays it and uses it for a warning. Passing the date does not block use of the vehicle and does not automatically change its operational status or `Aktivan/Neaktivan` state.
- For both dates, the `Uskoro ističe` warning begins 30 calendar days before the date. Starting on the first day after the date, the `Isteklo` state is displayed and remains until a new date is entered.
  - "Today" for these warnings is the server's local calendar date, the same rule that trip completion dates and expense business dates already use, never the browser's date. For example, with a registration expiration date of 20.12.2026, the vehicle shows `Uskoro ističe` from 20.11.2026, is still `Uskoro ističe` on 20.12.2026, and shows `Isteklo` from 21.12.2026. The warning filter, the expiration sort, and the displayed badge all use this one date. (Follows the existing trip and expense rule; recorded on 2026-11-19.)
- Warnings are visible to all signed-in roles on the dashboard and vehicle overview. The first version does not send email or other external notifications for these dates.
- Vehicle list (confirmed by the user on 2026-11-18):
  - Columns: registration plate; make and model; operational status; current driver (last name and first name, or `—`); estimated mileage labeled as an estimate (for example `125.000 km (procena)`); `Normativ potrošnje`; registration expiration date and next inspection date, each with its `Uskoro ističe` or `Isteklo` badge; `Aktivan`/`Neaktivan` state; row actions.
  - Filters: lifecycle state `Aktivna` (the default), `Neaktivna`, or `Sva`; operational status (all, `Slobodno`, `Na servisu`, or `Na turi`); a `Samo sa upozorenjem` checkbox that keeps only vehicles with at least one date in the `Uskoro ističe` or `Isteklo` state.
  - Search: one text field across registration plate, make, model, and the current driver's first and last name, using the same `sr-Latn-RS` case-insensitive substring rules as the user list (`š` finds `Š`, but `s` does not find `š`).
  - Sort: registration plate (the default), make and model, estimated mileage, or nearest expiration date (the earlier of the two dates); the registration plate is always the final tie-breaker so that paging stays stable.
  - Because filtering by warning and sorting by expiration are server-side, the server determines the warning state.
- Driver list (confirmed by the user on 2026-11-19):
  - Columns: last name and first name (`Prezime i ime`); `Broj telefona`; `Vozilo`, the registration plate of the vehicle the driver is currently assigned to, or `—`; the `Aktivan`/`Neaktivan` state, where `Neaktivan` has the same deactivation tooltip as an inactive vehicle; row actions. `Napomena` is not a list column; it is shown in the edit form.
  - Filters: lifecycle state `Aktivni` (the default), `Neaktivni`, or `Svi`; assignment `Svi` (the default), `Sa vozilom` (currently assigned to a vehicle), or `Bez vozila` (not assigned to any vehicle).
  - Search: one text field across first name, last name, phone number, and the assigned vehicle's registration plate, using the same `sr-Latn-RS` case-insensitive substring rules as the user list (`š` finds `Š`, but `s` does not find `š`); for example, `253` finds the driver of `BG 253-KL`.
    - Phone matching ignores spaces, slashes, and hyphens: they are removed from both the stored phone number and the search text before the substring comparison, so `0641234` and `064-1234` both find `064 123 4567` and `064/123-4567`. The stored and displayed phone number keeps the form in which it was entered. When nothing remains of the search text after removing those characters, the phone number is not matched.
  - Driver picker (confirmed by the user on 2026-11-19): the `Dodeli vozača` dialog and the optional driver field of the `Novo vozilo` form offer only drivers who can be chosen, sorted by last name, then first name, then internal identifier, with the hint `Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.` under the picker.
    - Data comes from `GET /api/drivers/assignable`, which returns the matching drivers without paging (a read endpoint, so the normal-session policy applies).
    - With `vehicleId` (used by `Dodeli vozača`), it returns every active driver who has no vehicle plus that vehicle's current driver, if any. The dialog also offers `— bez vozača —` to remove the driver. An unknown `vehicleId` returns `404` `VEHICLE_NOT_FOUND`.
    - Without `vehicleId` (used by `Novo vozilo`, because the vehicle does not exist yet), it returns only active drivers who have no vehicle. "No driver" there is simply the empty optional field.
    - If a save is refused with `DRIVER_ALREADY_ASSIGNED` or `DRIVER_INACTIVE` because someone changed the driver after the picker loaded, the dialog or form shows that error's message, keeps itself open, and reloads the picker list.
  - The driver list has no assignment action. A driver is assigned to or removed from a vehicle only on the vehicle: through `Dodeli vozača` on the vehicle row, or by choosing an optional driver when creating a vehicle. The `Vozilo` column only displays the current assignment. (Confirmed by the user on 2026-11-19.)
  - Sort: last name (the default), first name, or assigned vehicle's registration plate (drivers without a vehicle come after all drivers with one). Ties are broken by last name, then first name, then the driver's internal identifier, so paging stays stable for two drivers with the same name.
- A vehicle stores a consumption norm: the expected fuel consumption in liters per 100 km, entered by the user. It is displayed in the Serbian UI as `Normativ potrošnje` and is never calculated from fuel expenses. Technical identifiers use the term "consumption norm", not "average consumption", so it cannot be confused with a calculated average consumption that may be added later. (Label and naming confirmed by the user on 2026-11-18.)
- In the first version, the consumption norm is informational and is not used for automatic fuel allocation, expense calculation, or operating-result calculation.
- The consumption norm is optional; when entered, it must be strictly greater than zero. The system does not require an invented default value when consumption is unknown.
- Vehicle and driver field limits (confirmed by the user on 2026-11-19). SQLite does not enforce column lengths, so the API enforces these limits, and the frontend form repeats them for convenience. A value outside them is rejected as a field validation error and nothing is saved. "Whitespace normalized" means the same rule as for user-account names: leading and trailing whitespace is trimmed and repeated spaces are collapsed into one.
  - `Marka` and `Model`: required, whitespace normalized, not blank, at most 50 characters each.
  - `Ime` and `Prezime`: required, whitespace normalized, not blank, at most 100 characters each (the same as user accounts).
  - `Broj telefona`: optional, whitespace normalized, at most 32 characters, with no other format check; a blank value is stored as null (the same as user accounts).
  - `Napomena`: optional, trimmed, at most 1000 characters, line breaks permitted; a blank value is stored as null.
  - `Normativ potrošnje`: optional; when entered, strictly greater than `0`, at most `100` l/100 km, with no more than one decimal place (`32,5` is accepted; `0`, `32,55`, and `150` are rejected).
  - Starting mileage: required whole kilometers from `0` to `9.999.999` inclusive (`-5` and `12.345.678` are rejected).
  - Deactivation reason for a vehicle or driver: required, whitespace normalized, not blank, at most 500 characters.
  - Registration expiration date and next inspection date: optional valid calendar dates without a range limit; a past date is accepted because it is a real case shown as `Isteklo`.
- Vehicle and driver field error messages (confirmed by the user on 2026-11-19). Each field validation error carries an explicit Serbian message, keyed by the camelCase request field, as in user management:
  - `plate`: `Registarska oznaka je obavezna, mora imati od 2 do 15 karaktera i može sadržati samo latinična slova (uključujući Č, Ć, Đ, Š, Ž), cifre, razmake i crtice.`
  - `make`: `Marka je obavezna i može imati najviše 50 karaktera.`
  - `model`: `Model je obavezan i može imati najviše 50 karaktera.`
  - `startingMileage`: `Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.`
  - `consumptionNorm`: `Normativ potrošnje mora biti veći od 0 i najviše 100 l/100 km, sa najviše jednom decimalom.` (The norm is optional, so the message does not say it is required.)
  - `status` (status change): `Izabrani status nije ispravan.`
  - Driver `firstName`: `Ime je obavezno i može imati najviše 100 karaktera.`; `lastName`: `Prezime je obavezno i može imati najviše 100 karaktera.`; `phoneNumber`: `Broj telefona može imati najviše 32 karaktera.` (the same as for user accounts)
  - Driver `note`: `Napomena može imati najviše 1000 karaktera.`
  - `reason` (deactivation): `Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.`
  - `version`: required; `Verzija vozila je obavezna.` or `Verzija vozača je obavezna.` A missing version is a field error, not a `409`.
  - The two dates have no message of their own: the date input cannot send an invalid date, so a malformed date comes only from a broken request and is shown as the general form error, like malformed JSON.
- Vehicle and driver planning decisions (confirmed by the user on 2026-11-19, during slice planning). They apply to every vehicle and driver slice.
  - Dialogs: create, edit, status change, driver assignment, deactivation, and reactivation are dialogs on `/vozila` and `/vozaci`, without routes of their own, and follow every user-management dialog rule (focus kept in the dialog, session UI usable above it, hidden with the content during the session check, Escape handling). Since the UI restyle, create and edit open as the side panel, a variant of the dialog that follows the same rules (see "Application look and navigation").
  - Version conflict in a dialog: after `409` `VEHICLE_VERSION_CONFLICT` or `DRIVER_VERSION_CONFLICT`, the dialog shows the conflict message, reloads the record through `GET /api/vehicles/{id}` or `GET /api/drivers/{id}`, and replaces the typed values or the choice with the reloaded values and version; the user then enters the change again.
  - Unknown outcome: a vehicle or driver write that gets a connectivity failure is handled as in user management. The dialog stays open, keeps its input, resends nothing, and shows `Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.` (for a driver: `… Proverite stanje vozača u listi pre ponovnog pokušaja.`); the affected list and record queries are marked stale. If the manual save again then returns `VEHICLE_PLATE_TAKEN`, `VEHICLE_VERSION_CONFLICT`, `DRIVER_VERSION_CONFLICT`, `VEHICLE_ALREADY_INACTIVE`, `VEHICLE_ALREADY_ACTIVE`, `DRIVER_ALREADY_INACTIVE`, or `DRIVER_ALREADY_ACTIVE`, the dialog adds `Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.` (for a driver: `… Proverite stanje vozača u listi.`). The flag clears on a `2xx` reply or when the dialog closes. `503` `DATABASE_BUSY` is handled as in user management. Accepted risk: a driver has no unique field, so saving a new driver again after an unknown outcome can create a duplicate, which can then only be deactivated.
  - Unchanged save: an edit that changes no field, or a status change to the current status, runs every check in the agreed order (so a stale version still returns `409` and an inactive record still returns its inactive code) and then returns `200` with the unchanged record, without raising the version and without an audit entry. The service checks this explicitly in code, not through EF Core change tracking. This matches the rule for re-assigning the same driver.
  - Reactivation of a vehicle or driver asks for confirmation in a dialog before it sends the request (for example `Vozilo BG 253-KL biće ponovo aktivirano sa statusom Slobodno, bez vozača.`), so its failures appear in that dialog.
  - List controls on `/vozila` and `/vozaci` follow `/korisnici`: filter and sort choices apply as soon as they change; the search text applies on `Pretraži` or Enter, and with any change of a filter or sort; typing alone sends no request; any change returns to page 1. After a successful row action, the row is updated in place from the response and stays in the current filtered view until the list is read again (filter, page, reload, or a refetch on window focus).
  - A write that changes data shown in the other list marks that list's queries stale: assigning or removing a driver, creating a vehicle with a driver, deactivating a vehicle that had a driver, deactivating a driver who had a vehicle, and editing a driver's name while the vehicle list shows current drivers.
  - Vehicle creation check order: when the plate is taken and the chosen driver is also refused (on another vehicle or inactive), the response is `VEHICLE_PLATE_TAKEN`, as `USERNAME_TAKEN` comes first for user creation. A `404` `DRIVER_NOT_FOUND` still comes before both, following the general order (`404` before `400`).
  - Sort by nearest expiration: the earlier of the two dates, so expired dates come first; vehicles without either date come after all vehicles with at least one date; the registration plate is the final tie-breaker.
  - Explanations on buttons blocked because the record is inactive: `Neaktivno vozilo se ne može menjati.` and `Neaktivan vozač se ne može menjati.`
  - Rule rejections reuse the error-code messages above unchanged, and the driver picker shows its hint `Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.`

## Trips

- The first version records only completed trips; it does not support planned or canceled trips, and a trip has no `Aktivna/Pasivna` status.
- The trip completion date is a required calendar date without a time component and must not be in the future relative to the server's local date. Today and earlier dates are permitted.
- A trip references an origin and destination city and can have an optional route note.
- The origin and destination city may be the same; even then, a route note is not required.
- Trip distance is required, strictly greater than zero, and expressed in kilometers with no more than one decimal place.
- The trip price can be expressed only in EUR or RSD. The currency is required, has no default value, and the operator must explicitly select it before saving.
- The trip-price net amount is required, strictly greater than zero, and has no more than two decimal places.
- A VAT rate is required for every trip. The operator must explicitly select one active `PdvStopa` value; the field has no default value, and the trip cannot be saved without a selection.
- Per diem and overnight stay are optional amounts in RSD, must be nonnegative, and may have no more than two decimal places. An empty value is treated as `0` when saved.
- For an EUR trip, the EUR/RSD exchange rate is a required field that the operator can freely enter or change; for an RSD trip, the rate is neither displayed nor stored as an applied value.
- The exchange rate must be strictly greater than zero and may have no more than four decimal places. Final monetary amounts from conversion and calculation are rounded to two decimal places using `MidpointRounding.AwayFromZero` (`10,125` becomes `10,13`).
- A new EUR trip is prefilled with the rate from the previously recorded trip, but the operator must clearly see and explicitly confirm the rate before saving; prefilling alone is not confirmation.
- Every EUR trip stores its own exchange rate so future changes do not alter historical amounts.
- The first version does not display profitability per trip.
- A trip displays revenue and known direct items, but fuel is neither estimated nor allocated to the trip.

## Expenses and profitability

- An expense belongs to one of three ownership categories: `Tura`, `Vozilo`, or `Opšti`.
- Expense ownership is exclusive: an expense of type `Tura` must reference exactly one existing completed trip that is not soft-deleted; an expense of type `Vozilo` must reference exactly one active vehicle without a trip association; an `Opšti` expense references neither a trip nor a vehicle.
- The trip completion date does not restrict linking an expense, so an expense can be associated retroactively with any non-deleted completed trip.
- An expense cannot belong to both a trip and a vehicle, preventing double counting.
- Every expense must reference one `KategorijaTroska` value.
- `KategorijaTroska` has a name, stable internal code, display order, and `Aktivna/Neaktivna` status.
- An operator selects an existing active category but cannot create, modify, or deactivate categories.
- An administrator can add, rename, and deactivate an expense category.
- A used category is not deleted; a deactivated category remains on historical expenses but is not offered for new entries.
- Categories in the first version have no special program logic; `Gorivo` remains an ordinary vehicle expense.
- The initial category seed contains exactly the following stable codes and names: `GORIVO` — Gorivo, `PUTARINA` — Putarine, `SERVIS` — Servis i održavanje, `REGISTRACIJA` — Registracija i tehnički pregledi, `OSIGURANJE` — Osiguranje, and `OSTALO` — Ostalo.
- Per diems and overnight stays are not expense categories because they belong to trip data and must not be duplicated through expenses.
- Trip and vehicle expenses are expected in initial use; the general expense remains supported for future shared or office expenditures.
- In the first version, expenses are entered exclusively in RSD.
- The business date of the expense or invoice is a required calendar date without a time component and must not be in the future relative to the server's local date.
- The expense net amount is required, strictly greater than zero, and may have no more than two decimal places.
- The expense VAT rate is required, has no default value, and the operator must explicitly select one active `PdvStopa` value before saving.
- The invoice number is a required text field but is not unique because different issuers may use the same number.
- The expense description is required text and must not be empty after leading and trailing whitespace is removed.
- Fuel is an ordinary vehicle expense. Additional fields for liters, mileage at refueling, and consumption calculations are not part of the first version.
- Profitability is displayed only at the vehicle and whole-company levels.
- The dashboard and profitability analysis use amounts excluding VAT.
- Gross amounts and VAT are displayed separately.
- For the selected period, a vehicle's operating result equals the sum, in RSD, of the revenue net amounts of its completed trips, reduced by the net amounts of expenses directly associated with its trips, the net amounts of expenses associated with the vehicle, and the per diems and overnight stays of its trips.
- EUR trip revenue is converted using the trip's stored exchange rate; RSD revenue is used directly.
- The company's operating result equals the sum of the operating results of all vehicles, reduced by the net amounts of general expenses.
- Soft-deleted records are excluded from the calculation.
- The result is called `operating result`, not `accounting profit`, because the application does not guarantee coverage of all accounting expenses, taxes, and depreciation.
- The reports page must allow period selection using `date from` and `date to` filters and calculate the result only for that period.
- On the vehicle analysis page, the records and operating result of the selected vehicle must support the same `date from` and `date to` filter.
- `Date from` and `date to` are inclusive calendar dates without a time component.
- A trip belongs to a period according to its completion date; per diem and overnight stay belong to the same date.
- An expense belongs to a period according to the business date of the expense or invoice, not the time it was entered into the application.
- The on-screen view, operating calculation, and Excel export must apply exactly the same period policy.
- Audit and technical creation times store a full timestamp but do not determine inclusion in a business reporting period.

## VAT and currencies

- `PdvStopa` is a separate reference entity.
- The initial values are `Bez PDV-a` (0), `10%`, and `20%`.
- A separate `PdvSePrimenjuje` boolean is not stored; treatment is derived from the selected VAT rate.
- A trip and expense store a reference to the rate, a snapshot of the numeric rate, the net amount, VAT amount, total amount, and currency.
- VAT amounts, currency conversions, and final monetary amounts are consistently rounded to two decimal places using `MidpointRounding.AwayFromZero`.
- A used VAT rate is not deleted; it may be deactivated for future entries.
- Changing a reference rate must not retroactively alter historical records.

## Countries and cities

- `Drzava` is a reference entity with a name, ISO code, and active status.
- `Grad` belongs to a country and has a name, postal code, abbreviation, and active status.
- A trip's origin and destination reference cities.
- Administrators and operators can enter cities.
- The combination of country and postal code must be unique; the same postal code cannot belong to two cities within the same country, while an identical number in different countries is not considered a duplicate.
- A normalized city name can be repeated within the same country only when the postal code differs. Because the combination of country and postal code is unique, the same name and same postal code in the same country cannot produce a duplicate.
- A city that has been used is not deleted but deactivated.
- The seed contains at least Serbia; other countries and cities can be added when the need arises.

## Lists, filtering, and export

- Vehicle, trip, expense, driver, city, and user lists use server-side pagination, filtering, and sorting.
- On-screen lists have a fixed maximum of 25 rows per page; the user does not select the page size.
- A paginated response contains the page number, `pageSize = 25`, total result count, and total page count.
- Excel `.xlsx` export includes all results matching the active filters, independently of on-screen pagination.
- Printed views may span multiple A4 pages, repeat the table header, and must not force all 25 on-screen rows onto one page.
- In the first version, PDF is produced through browser `Print to PDF`; a separate server-side PDF generator has not been confirmed.
- The backend reapplies authorization and filters during export.
- Export is recorded in the audit trail.

## Application look and navigation

UI restyle of the whole application (design interview started on 2026-11-20). The accepted visual reference is `docs/ui/maketa-korisnici.html`, a standalone HTML mockup of the user list. The mockup simplifies some things on purpose, and these parts do not change the application: its filtering runs in the browser with 5 rows per page (the application keeps server-side filtering, sorting, and paging with 25 rows per page, see "Lists, filtering, and export"); its role names and new-user form fields are placeholders (the application keeps its role labels and the fields defined under "Authentication, sessions, and users"); and its styling is plain CSS with variables in `:root` (the application uses SCSS).
The mockup is a visual reference only: wherever it differs from this document, this document wins (confirmed by the user on 2026-11-21; the same note is at the top of the mockup file). Known differences, each decided below: the mockup's filters have no visible labels and its sort options carry a `Sortiraj:` prefix; it hides `Otključaj nalog` from the `Još` menu when the account is not locked; its active-accounts note reads `Može još 2.` instead of `Slobodnih mesta: 2.`; and it loads the Inter font and the Lucide icons from the internet.

- Side menu (confirmed by the user on 2026-11-20): every page of a normal session is shown inside a shared layout with the mockup's left side menu and top bar. This replaces the earlier rule that user management and vehicles-and-drivers add no shared navigation menu, and the home-page links to `Promeni lozinku`, `Vozači`, and `Korisnici`.
  - The menu shows only pages that already exist and that the signed-in user may open. It shows no disabled or "uskoro" entries for features that are not built yet. For example, an Operator sees `Početna` and `Vozači` but not `Korisnici`; `Vozila` appears only once the vehicle list exists.
  - Each future slice that adds a page adds its own menu entry, under the same visibility rule, instead of a home-page link.
  - Menu visibility is a convenience only; route guards and the API still enforce access.
- Home page (confirmed by the user on 2026-11-20): `/` stays the landing page after sign-in and the target of unknown addresses. It is a simple welcome page inside the shared layout, with the `Početna` menu entry and the heading `Dobro došli, {first name}.` unchanged. The background access check and its message `Privatni sadržaj trenutno nije dostupan.` stay as they are. The links and the sign-out button move to the side menu. The future dashboard feature replaces this content; until then the page shows nothing else.
- Font and icons (confirmed by the user on 2026-11-21): the application must render its font and icons without internet access, because it runs on the company LAN. It loads nothing from Google Fonts, unpkg, or any other external host. Both come from frontend packages bundled into the build: `@fontsource/inter` and `lucide-react`.
  - Inter: only the weights 400, 500, 600, and 700 are included, with the `latin-ext` subset enabled, so Serbian Latin letters such as `č`, `ć`, `š`, `đ`, and `ž` render in Inter and not in a fallback font. The font stack is `'Inter', 'Segoe UI', system-ui, sans-serif`.
  - lucide-react: each icon is imported individually by name (for example `import { Search } from 'lucide-react'`). `DynamicIcon` and `import *` are not used, so the build contains only the icons actually used. Icon names must be valid for the installed Lucide version; a mockup name that is outdated or renamed is replaced by its current equivalent.
- Row actions in lists (confirmed by the user on 2026-11-21, decided for the user list; drivers and vehicles reuse the pattern): each row shows `Izmeni podatke` and the one status action (`Deaktiviraj` or `Ponovo aktiviraj`, as defined under "Authentication, sessions, and users"). The other actions — for users `Promeni ulogu`, `Resetuj lozinku`, and `Otključaj` — are in a menu opened by a `Još ▾` button on the row. The current labels are kept; the mockup's `Izmeni` and `Otključaj nalog` are not used.
  - The confirmed "disabled, not hidden" rule applies inside the menu: a blocked action stays in the menu, greyed out, with its explanation shown as visible small text on a second line of the item (for example `Otključaj` with the not-locked explanation). Activating a blocked item does nothing. The mockup's hiding of `Otključaj nalog` on an account that is not locked is not adopted.
  - A blocked menu item uses `aria-disabled="true"`, not the `disabled` attribute, so arrow keys still move to it and screen readers read it; its explanation text is linked to it with `aria-describedby`.
  - Keyboard behavior: Enter or Space on `Još` opens the menu, the arrow keys move between items, Escape closes it and returns focus to `Još`. (Accepted by the user on 2026-11-21.)
  - The menu is never clipped by the table's horizontal scroll container or any other scrolling ancestor. When there is not enough room below the button, it opens upward. A click or tap outside the menu closes it.
  - A blocked button that stays on the row or elsewhere on a page (for example `Izmeni podatke` on a deactivated account, `Deaktiviraj` on the administrator's own row, `Ponovo aktiviraj` at the limit, or the blocked `Novi korisnik`) shows its explanation in its existing tooltip bubble, which also opens on a tap or click (confirmed by the user on 2026-11-21). Hover and keyboard focus keep showing it as today.
    - The blocked state uses `aria-disabled="true"`, never the `disabled` attribute, because a `disabled` button receives no taps and the bubble could never open. (`RuleBlockedButton` already does this; `disabled` stays reserved for waiting on the server.) On a blocked button, the click handler does nothing except toggle the bubble.
    - Only one bubble is open at a time: opening one closes any other. A second tap on the same button closes it, as do a tap elsewhere, Escape, and focus leaving the button.
    - Like the `Još` menu, the bubble is never clipped by a scrolling ancestor and opens on the other side when there is no room.
  - On a narrow screen, each user card uses the same pattern: `Izmeni podatke`, the status action, and the `Još` menu (see "Narrow-screen list layout").
- Side panel for create and edit forms (confirmed by the user on 2026-11-21): the create and edit forms open as the mockup's panel that slides in from the right edge (about 440 px wide, title in the header, scrolling fields, `Otkaži` and the save button fixed at the bottom; full screen on a phone). This applies to `Novi korisnik`, `Izmeni podatke`, and the create and edit forms of vehicles and drivers. Every other dialog stays a centred dialog: `Promeni ulogu`, `Deaktiviraj`, `Ponovo aktiviraj`, `Resetuj lozinku`, `Otključaj`, the one-time password dialog, `Promeni status`, and `Dodeli vozača`.
  - The panel is a variant of the existing `Dialog` component, not a separate component, so it shares the same focus, session-UI, and Escape logic. Every dialog rule under "Authentication, sessions, and users" applies to it unchanged: focus stays in the panel and the page behind is inert, the session warnings stay usable above it, it is hidden with the content during `Provera sesije`, and Escape behaves as in a dialog.
  - A click on the dimmed area outside the panel does not close it, so a stray click cannot discard typed data. This is the same as the current dialogs, which never close on an outside click.
  - The panel closes only through `Otkaži`, its close button, or Escape, and none of them works while a save is waiting for the server (as `Otkaži` and Escape in the current dialogs). Closing discards typed input without asking for confirmation, also as today.
  - Close button (confirmed by the user on 2026-11-21): the panel header has a ✕ button with the accessible name `Zatvori`. It behaves exactly like `Otkaži`, including being `disabled` while a save is waiting for the server. The icon may stay small, but its tap area is at least 44 × 44 px on touch screens. Centred dialogs get no ✕ button.
- Narrow-screen list layout (confirmed by the user on 2026-11-21): at a screen width of 860 px or less, every list (users, drivers, and every later list such as vehicles, trips, and expenses) shows one card per record instead of the table; above 860 px it shows the table. Data, filters, sorting, and paging at 25 rows per page are identical in both layouts; only the presentation differs. Each later list slice defines its own card content.
  - One shared card-list component renders the cards as a list (`<ul>`, one `<li>` per record). Each list only defines which fields go in the card's top, middle, and bottom areas; the top area holds the record's name as the card heading, so a screen reader announces the record before its actions. The bottom area holds the row actions under "Row actions in lists".
  - Only one layout is in the DOM at a time. The list is not rendered twice with one copy hidden by CSS: a shared hook `useNarrowLayout()` uses `window.matchMedia('screen and (max-width: 860px)')` and the list page renders either the table or the card list. So tests in jsdom (which applies no media queries) never see a row or button twice, and screen readers read only one layout.
  - The hook reads the width synchronously on the first render (through `useSyncExternalStore`), so a phone never shows the table for a moment before switching to cards. It updates when the width crosses the breakpoint, for example when a tablet is rotated; an open `Još` menu or reason bubble then closes because its row is redrawn, while an open side panel or dialog is unaffected because it is rendered outside the list.
  - Breakpoint: one shared SCSS variable (`$narrow-layout-max: 860px` in a shared SCSS file) used by every narrow-screen media query (side menu, toolbar, side panel, and the rest), and one matching TypeScript constant in `src/utils/` used by the hook. A Vitest test reads the SCSS file and fails if the two values differ. (Two-place value accepted by the user on 2026-11-21.)
  - Printing: because the media query includes `screen`, printing always reports a wide layout and prints the table, also from a narrow window. Printed lists stay tables as required under "Lists, filtering, and export". React may not re-render before the browser takes its print snapshot, so the slice that builds the cards includes a manual test: open print preview in a narrow Edge or Chrome window and confirm that the table, not the cards, is printed. If the cards are printed, the slice handles it (for example by re-rendering in a `beforeprint` handler with `flushSync`) or reports the problem to the user.
  - Tests (narrow layout): a shared test helper stubs `window.matchMedia` to set a wide or narrow screen before rendering; the shared test setup defaults to wide, so existing tests keep checking the table. Every list page has narrow-screen tests that check the cards are shown, the table is absent, and actions work from a card (for example `Deaktiviraj` on a card opens the confirmation). The shared card component has its own tests for its three areas and its heading. One test crosses the breakpoint in both directions and checks that exactly one layout is in the DOM each time.
- List search (confirmed by the user on 2026-11-21): the restyle keeps the confirmed search behavior of `/korisnici` (and the drivers list and later lists that follow it): the search text applies only on `Pretraži` or Enter, or together with a change of another filter or the sort; typing alone sends no request. Search-while-typing from the mockup is not adopted.
  - The field shows the mockup's magnifier icon inside it, with a compact `Pretraži` button next to it. The button stays on phones too.
  - The field uses `enterKeyHint="search"`, so phone keyboards show a search key that submits like Enter.
  - No control may empty the field without searching, so the list always matches the field. If the field is `type="search"`, the browser's built-in clear ✕ is either hidden or runs the search immediately with the empty text (which means no search); a test covers the chosen behavior.
- Status filter (confirmed by the user on 2026-11-21): the `Status` dropdown is replaced by the mockup's three-button switch `Aktivni` / `Neaktivni` / `Svi` on the user list, and the drivers list and later lists with the same `active` / `inactive` / `all` filter use the same switch. Its behavior is the dropdown's: a click applies immediately, takes the current search text with it, and returns to page 1; `Aktivni` is the default.
  - Built as a group of three ordinary buttons (`role="group"`, accessible name `Status`); the selected button has `aria-pressed="true"`, the others `aria-pressed="false"`, and Tab reaches each button. On a narrow screen the switch spans the full width.
  - Clicking the already selected button sends no request (as re-choosing the same dropdown value fires no change today).
  - On a failed list request, the switch behaves exactly like today's dropdown, so the highlighted button never disagrees with the list shown. Today's behavior (from `UsersPage.tsx`; it was not written down before): the control shows the new value at once, and the list of the previous value is not kept (the query has no `placeholderData`). `Učitavanje korisnika...` is shown while loading. On failure no list is shown: a connectivity failure shows the shared connection notice with its retry, `403` shows `Nemate pravo pristupa ovoj stranici.`, any other failure shows `Lista korisnika trenutno nije dostupna.`, and `401` is handled centrally as a session loss. `DATABASE_BUSY` does not occur on list reads, because it is returned only by writes. The restyle keeps this: the list of a previous filter is never shown under a newly selected button.
- Filter labels (confirmed by the user on 2026-11-21): every filter keeps its visible label above it (`Status`, `Uloga`, `Sortiranje`, `Pretraga` on the user list), restyled small and compact to fit the mockup's typography; the mockup's unlabelled toolbar is not adopted. Option texts stay plain values as today (for example `Prezime`, `Ime`, `Korisničko ime`; `Sve uloge` for no role filter), with no prefixes such as `Sortiraj:` and no extra wording. Future filter bars (drivers, vehicles, and later lists) follow the same rule.
- Active-accounts card (confirmed by the user on 2026-11-21): on the user list, the line `Aktivnih naloga: N` is replaced by the mockup's card labelled `Aktivni nalozi`, showing `N / 6` and a progress bar. As today, the card appears only once the list has loaded, and its count is the same whatever filter is selected (`activeAccountCount`).
  - Note below the count: with fewer than six active accounts, `Slobodnih mesta: {6 − N}.` (for example `Slobodnih mesta: 2.`; the form is correct for every number 1–5, so no plural handling is needed). With exactly six, `Dostignut je najveći dozvoljeni broj aktivnih naloga.` With more than six, the existing over-limit warning word for word, `Aktivno je {N} naloga, a dozvoljeno je najviše 6. Broj aktivnih naloga može se smanjiti samo deaktivacijom.`, still announced as an alert (`role="alert"`). It replaces the separate warning paragraph; the mockup's texts `Može još …`, `Dostignut limit — …`, and `Upozorenje: više od 6 aktivnih naloga.` are not used.
  - At six the card uses the mockup's amber state and above six its red state. The bar fills to at most 100 %. The bar is decorative (hidden from screen readers); only the text is read.
  - The text on the amber and red card states has a contrast ratio of at least 4.5:1 against its background.
  - The reason bubbles of the blocked `Novi korisnik` and `Ponovo aktiviraj` buttons stay unchanged.
- Success pop-ups (confirmed by the user on 2026-11-21): after a successful write that does not end in the one-time password dialog, the application shows a short pop-up message (toast). Today it shows none; the dialog or panel closes and the row updates, which leaves, for example, a deactivated account's row vanishing from the `Aktivni` list without confirmation.
  - Texts on the user list: `Podaci korisnika {username} su sačuvani.` after `Izmeni podatke`; `Uloga korisnika {username} je promenjena.` after `Promeni ulogu`; `Nalog {username} je deaktiviran.` after `Deaktiviraj`; `Nalog {username} je otključan.` after `Otključaj`. No pop-up follows create, password reset, or reactivation, because the one-time password dialog is their confirmation. Drivers, vehicles, and later features define their own texts in their slices under the same rules.
  - Placement: bottom-right corner; across the full bottom width on a narrow screen. Several pop-ups stack, newest on top.
  - Each pop-up disappears after 5 seconds and has a ✕ button (accessible name `Zatvori`) to close it earlier. The timer pauses while the pointer is over the pop-up or focus is on its ✕, and resumes when that ends. A pop-up never moves focus.
  - Screen readers announce it politely through a `role="status"` live region.
  - A pop-up is private content: it is hidden together with the private content while `Provera sesije` hides it, and all pop-ups are removed on sign-out or any other clearing of private client data.
  - Pop-ups are for success only. Errors keep today's behavior: they are shown in the dialog, panel, or page and never disappear on their own.
- Screens without the side menu (confirmed by the user on 2026-11-21): sign-in (`/login`), the mandatory password change (`/promena-lozinke`), and the start-up session screens (`Provera sesije...` and `Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.` with `Pokušaj ponovo`) use one centred card in the mockup's style, built from the mockup's parts (Inter, colours, inputs, buttons, corner radius, and shadow), with the mockup's brand on top (the blue square with the `truck` icon and `TransportManager`). On a narrow screen the card spans the width. The mandatory password change shows no side menu, because a restricted session may open no other page.
  - The idle and absolute session warnings and the `Provera sesije` screen that hides the content take the look of the mockup's centred confirmation dialog; the connection notice takes the look of a mockup notice strip.
  - Only the look changes: every text, field, button, focus rule, Tab order, and Escape behavior of these screens stays as confirmed under "Authentication, sessions, and users".
- Restyle and the approved vehicles-and-drivers slices (confirmed by the user on 2026-11-21): the unbuilt vehicles-and-drivers slices 02–15 are built in the new look from the start, not in the old look with a later conversion. Their shared parts (side menu, side panel, `Još` menu with the tap-opened reason bubble, narrow-screen card list, status switch, success pop-ups, and the restyled screens and existing pages) are planned as their own slices. Constraints for the planning step:
  - The approved slices 02–15 still describe parts of the old look (for example slice 04's home-page `Vozila` link and its test, centred dialogs for the create and edit forms in slices 02, 03, 05, and 06, and a `Status` dropdown in slices 11 and 14). Revising them is a separate, reviewable step: planning lists each affected slice and what changes in it, and the user approves the list before any slice document is changed. Slice documents are never changed silently during implementation.
  - Each vehicles-and-drivers slice states which shared restyle parts it depends on, so a slice whose parts are ready can start without waiting for the whole restyle.
- Input text size (confirmed by the user on 2026-11-21, applies to every input, select, and textarea in the application): in the narrow layout (860 px or less) their text is at least 16 px, so iOS Safari does not zoom the page when a field is tapped. Wide screens keep the mockup's sizes: 13 px input text (accepted by the user on 2026-11-21) and 14 px body text.

## Backup, host computer, and future variants

- The first LAN version initially runs on an existing Windows computer.
- The project must support later migration to a dedicated computer without changing business logic or data.
- The production process runs as a Windows Service and uses Kestrel directly, without IIS.
- The Windows Service must be configured to start automatically with Windows.
- The React production build and API are served from the same ASP.NET Core application and the same origin.
- The SQLite database, logs, Data Protection keys, configuration, and backup data must be separate from replaceable application publish files.
- Automatic daily backup is confirmed.
- The latest 30 daily backup copies are retained.
- A backup must be a consistent SQLite snapshot; uncontrolled copying of an active `.db` file is not an acceptable backup procedure.
- A newer successful copy must not remove the previous one until it has been confirmed that the new copy was created successfully.
- A copy older than the retention period is deleted only when at least one confirmed valid newer copy exists.
- Every daily backup has a local copy on the server computer and a secondary copy on another physical device.
- The secondary destination is a configurable network directory on another computer or NAS; an external USB drive is an acceptable temporary substitute but not the only long-term strategy.
- Failure of secondary copying does not delete the local copy and must produce a clear administrator warning.
- Access to the secondary destination is limited to the service identity required for backup.
- Every daily backup automatically undergoes a SQLite integrity check.
- Once a month, the system performs an automated test restore of the latest copy in a temporary isolated directory.
- The test restore must not open or overwrite the production database; it verifies the expected schema and the ability to read key tables.
- The results of integrity checks and test restores are written to the technical log.
- The administrator sees the dates of the last successful local backup, secondary copy, and test restore check.
- A check failure produces a clear administrator warning and never triggers an automatic restore over the production database.
- The Windows Service runs under a dedicated service identity that is not a local administrator and has no interactive sign-in right.
- The service identity has only read/execute access to publish files, read/write access to the database, logs, Data Protection keys, and local backup, read access to the server certificate private key, and write access to the confirmed secondary backup destination.
- The exact identity type is intentionally selected only during deployment verification: a dedicated domain service account when Active Directory is available, or a dedicated local account with separately protected credentials for network backup in a workgroup environment.
- Installation must not assume AD or workgroup and must not complete production deployment until the environment and access to the secondary backup have been verified.
- Database migration on start-up (confirmed by the user on 2026-11-02):
  - A normal server start runs, in order: pre-migration backup, pending migrations, production seed, and only then takes requests. Any failure is logged at Error and stops the start-up.
  - `--bootstrap-admin` and `--recover-admin` use the same migrate-with-backup step, followed by the production seed.
  - The step first calls `GetPendingMigrationsAsync()`. With no pending migrations it takes no backup, so a normal restart costs nothing. On a database with no applied migrations, such as the empty database of a first bootstrap, there is nothing to back up and the backup is skipped.
  - With pending migrations, it copies the database with `SqliteConnection.BackupDatabase`, not a plain file copy, into the pre-migration backup folder. The file name contains a timestamp and the name of the last applied migration. The backup path is logged at Information, so the administrator knows which file to restore.
  - If the backup fails, no migration is applied, and the start-up or command stops with an Error log.
  - When the configured data source is not a plain file path, the backup is skipped, the skip is logged, and the pending migrations are applied. (Confirmed by the user on 2026-11-03.)
  - The pre-migration backup folder is a dedicated folder named `pre-migration-backups` next to the database file (name confirmed by the user on 2026-11-03), separate from the daily backup folder. Daily retention never touches it, and it is not part of the monthly test restore or the secondary copy. It counts as local backup data: the service identity has read/write access to it, and installation creates it with that access. The application does not create it. (Confirmed by the user on 2026-11-02.)
  - When a backup is needed and the folder is missing or not writable, the Error log names the full folder path and the reason (missing or access denied), so the administrator can fix it without reading the code.
  - Pre-migration backups are not deleted automatically for now; they are created only on upgrades.
  - Tests: a pending migration produces a backup file and an updated schema; no pending migrations produce no backup file; a backup failure applies no migration and the start-up fails.
  - The installation and operations documentation must include a restore procedure: stop the service, replace the database file with the pre-migration backup, and start the previous application version.

The context and trade-off of production hosting are described in [ADR-0005](adr/0005-host-lan-edition-as-windows-service-with-kestrel.md).

The trust model for LAN HTTPS is described in [ADR-0006](adr/0006-use-an-internal-certificate-authority.md).

## Testing

- Automated tests are introduced from the first phase.
- The backend has unit tests for business rules and calculations.
- The backend has integration API tests with an isolated test database using the appropriate selected database provider.
- Authorization for `Administrator`, `Operator`, and `Viewer` must be tested.
- The frontend uses Vitest and React Testing Library for important forms and display of permitted actions.
- End-to-end tests cover sign-in and key flows once the first complete functional flow exists.
- No arbitrary mandatory code-coverage percentage is introduced.
