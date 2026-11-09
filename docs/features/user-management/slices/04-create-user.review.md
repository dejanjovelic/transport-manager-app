# Review record: User-management Slice 04 — Create a user and show the temporary password once

## Review 1 - 2026-11-09 - ACCEPT

- Base commit: `212568a11fa29d01ab7bb157435763c2f72d243c` (`master`). HEAD: `212568a11fa29d01ab7bb157435763c2f72d243c` (no commits on the branch).
- Implementation record reviewed: Passes 1–3 of `04-create-user.implementation.md`. The latest is Pass 3 (2026-11-09, documentation only).
- User's manual report, supplied with the review request:
  - Pass 1 steps 1, 2, and 4–9 passed, including `DATABASE_BUSY` in step 9 and success after Revert Changes.
  - Step 3 through the Korisnici link passed: Back went to `/` with no warning, and the dialog stayed open.
  - A reload with Ctrl+Shift+R showed the leave-page warning. Cancel kept the dialog with the same password, and a completed reload removed it.
  - Step 3a (Back after a typed URL) was not run by hand.
  - The cleanup SQL was run.
  - The report is consistent with the records and the code. Nothing in it is a placeholder or a contradiction.

### Verdict

**ACCEPT.**

Every acceptance criterion has adequate evidence, and no defect, authoritative violation, or material verification gap remains. The backend and frontend suites passed 10 of 10 runs each in an isolated copy, and six independent mutations were all caught.

Real-browser behavior was confirmed by the user's manual run, with one exception: the cross-document Back after a typed URL (step 3a). The implementer reproduced it in Pass 3 with automated Chrome and Edge; this review did not reproduce it. That path is browser behavior, not application code. The application's only part in it is the `beforeunload` listener, and the user confirmed that listener in the browser (reload, tab close, and the Ctrl+Shift+R check). So this limitation does not block acceptance.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Optional improvements:**

1. **The create dialog does not make the page underneath inert.**
   - `components/Dialog.tsx` blocks pointer clicks with a backdrop and sets `aria-modal`, but it does not trap focus. While **Novi korisnik** is open, Tab can reach controls on the page behind it.
   - The slice requires inertness only for the one-time password dialog, which has it (`TemporaryPasswordContext.tsx`, `inert={open}`).
   - Possible improvement: trap focus in `Dialog`, or make the page inert while any dialog is open. Slices 05–10 will reuse this component.
2. **The unique-index race mapping matches the SQLite message text.**
   - `IsUsernameUniqueViolation` in `Services/UserManagementService.cs` matches the text `AspNetUsers.NormalizedUserName` in the SQLite error message.
   - It works and is guarded by the injected-conflict test (mutation B3 below). A change in provider message wording would turn the race into a `500`, and the test would catch it.
   - No change is needed now.

### Acceptance criteria

1. **`GET /api/users/{id}`: PASS.**
   - Implementation: `UsersController.GetUser`, and `GetUserAsync` with `ReadUserAsync` → `UserDto` (it has no security-stamp field).
   - Tests: `Get_user_returns_the_account_with_its_concurrency_stamp_and_never_the_security_stamp`, `Get_unknown_user_returns_user_not_found`, and the policy theory (anonymous `401`; restricted administrator and operator `403`). `no-store` is asserted.
2. **Valid create returns `201` with `{ user, temporaryPassword }` and a resolvable `Location`: PASS.**
   - Implementation: `CreatedAtAction(nameof(GetUser), …)`.
   - Test: `Valid_create_returns_201_with_user_password_and_a_location_that_resolves`.
3. **Account state and normalization: PASS.**
   - Implementation: `IsActive = true`, `MustChangePassword = true`, `TryGetRole` returns the canonical role, and `TrimToNull` / `NormalizePhoneNumber`.
   - Tests: the normalization test, and the blank email and phone theory (null, empty, whitespace).
4. **Temporary password: PASS.**
   - Implementation: `TemporaryPasswordGenerator` draws from `RandomNumberGenerator` over a set with no `0 O 1 l I`, takes one character from each class, and shuffles.
   - Tests: 10,000-sample generator tests, and 1,000 samples against the configured Identity validators. `Temporary_password_signs_the_new_user_in_to_a_restricted_session` checks `requiresPasswordChange` and a `403` on a normal endpoint.
   - Manual: step 6 passed (user).
5. **Not in logs, the audit entry, or the record's string: PASS.**
   - Implementation: the success log line carries only ids and the role; the audit `Changes` holds only `TemporaryPasswordGenerated: true`; `PrintMembers` redacts the password.
   - Tests: the log scan covers every captured record and exception (Trace and Debug included), and the redaction test checks the string form.
   - Mutation B1 (log the password at Debug) was caught.
6. **One `400` with every field error: PASS.**
   - Implementation: `CreateUserRequestDto` uses `[Required]` plus the `TrimmedFormatAttribute` subclasses (blank passes the format check). Its properties are not `required`, so a missing field is a field error. The messages match DESIGN lines 259–264 exactly.
   - Tests: all six errors at once; `{}`, whitespace-only, and nulls show only the required message; exact length boundaries; malformed JSON.
   - Manual: step 2 passed.
7. **`USERNAME_TAKEN` and the race: PASS.**
   - Implementation: `FindByNameAsync` inside the transaction, plus mappings for `DuplicateUserName` and the unique index.
   - Tests: the theory for same case, different case, and a deactivated account. The barrier race gives one `201` and one `USERNAME_TAKEN`, with no handler error logged. Injected conflicts are tested at both points.
   - Mutation B3 was caught.
   - In a real race the second request is stopped by the in-transaction pre-check, as the Pass 1 probe showed. The criterion concerns the outcome, which holds.
8. **Active-account limit: PASS.**
   - Implementation: `ActiveAccountLimit.IsReached` (`>=`).
   - Test: a theory at 4, 5, 6, and 7 active accounts, with a deactivated account excluded from the count. A rejection writes no user or audit entry.
9. **Acting-administrator re-check: PASS.**
   - Implementation: `RequireActingAdministratorAsync`, called first inside the transaction.
   - HTTP tests: deactivated (stamp unchanged, so only the re-check can notice), stamp changed, and demoted (empty `403`), each writing nothing.
   - Service tests: all seven stale-actor cases.
   - Mutation B2 (pending-password-change check removed) was caught.
10. **Anti-forgery: PASS.**
    - Implementation: `[ValidateAntiForgeryToken]`.
    - Test: a missing and an invalid token each return `400` and write nothing.
11. **`DATABASE_BUSY`: PASS.**
    - Implementation: `ExecuteWithBusyRetryAsync` throws `ServiceUnavailableException`.
    - HTTP test with a real write lock: `503`, the code and message, `no-store`, the retry-budget log line, and nothing written.
    - Manual: step 9 passed (user).
12. **Audit entry: PASS.**
    - Implementation: one `AuditEntry` added before `SaveAsync` and `CommitAsync` in the same transaction.
    - Tests: the field-by-field audit test (exactly 9 keys, no hash or stamp), the failed-audit-write rollback, and the empty audit table on every rejection.
13. **One-time dialog: PASS.**
    - Implementation: `TemporaryPasswordProvider` above `<Routes>`, `inert` on the page, a `beforeunload` listener only while open, the password only in React state, and a clear only when the auth status leaves `authenticated`. In `AuthContext` that happens only through `confirmLoss`.
    - Tests: explicit close only, inertness, Back and in-app navigation, `beforeunload`, nothing in storage, the URL, or the cache, copy and copy failure, and session loss. Mutations F1 and F3 were caught.
    - Manual: the user confirmed Escape, outside clicks, inertness, Back through the Korisnici link, the reload and tab-close warning (Ctrl+Shift+R included), and no storage or URL exposure.
    - The manual run used `https://localhost:7155`, which serves `wwwroot`. Rebuilding the final sources in the isolated copy gave the same asset hashes (`index-6VC7jaPl.js`, `index-CVmf0xpK.css`), so the build the user tested was the final code.
    - Remaining limitation: step 3a (cross-document Back after a typed URL) was not run by hand. The implementer reproduced it in Pass 3 with automated browsers, and this review did not reproduce it.
14. **Create disabled at six or more: PASS.**
    - Implementation: `limitReached = activeAccountCount >= maxActiveAccounts`, with the DESIGN text and `aria-describedby`. The action is also disabled until the list loads.
    - Tests: the `UsersPage` cases at 5, 6, and 7, and before load.
    - Manual: step 7 passed.
15. **Frontend `DATABASE_BUSY` and unknown outcome: PASS.**
    - Implementation: `classifyUserWriteFailure` checks busy first; `useUserWriteOutcome` marks queries stale with `refetchType: "none"` and remembers an unknown outcome in a ref.
    - Tests: the five unknown-outcome replies assert invalidation, no extra list read, and no resend. The remembered hint survives `400` and busy replies, is forgotten on close, and is absent without an earlier unknown outcome.
    - Mutation F2 (`refetchType: "active"`) was caught.
    - Manual: steps 8 and 9 passed.

### Tests and verification

**What the tests prove.**
- The backend tests are real HTTP integration tests over a SQLite file. They assert persisted state and that rejections write nothing. They use a real write lock for busy and a transaction barrier for the race.
- The service tests cover the in-transaction re-check and the injected conflicts, which HTTP cannot reach deterministically.
- The frontend tests drive the whole app through `renderApp`. The exception is `TemporaryPasswordContext.test.tsx`, which uses its own render with `MemoryRouter` history so that Back can be simulated. `renderApp` takes a single route with no history, so this departure from the slice's verification wording is justified.

**What they do not prove.**
- jsdom does not enforce `inert`, show browser prompts, or model cross-document history or the back/forward cache. The user's manual run covers the first two; the third is the step 3a limitation above.
- In a real race the unique-index mapping is not reached; it is proven only by injection.

**Independently reproduced**, in an isolated copy at `<scratchpad>/review04`:
- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
- `npm run build` (including `check:api`): PASS. The generated `api-schema.d.ts` has the same SHA-256 as the working tree's.
- `npm run lint`: exit 0.
- `dotnet test --no-build`, 10 runs: 10 of 10 PASS, 456 of 456 each. Runs 3 and 4 took 6 m 47 s and 4 m 53 s under machine load and still had no failure.
- `npx vitest run`, 10 runs (after the backend runs, not concurrently): 10 of 10 PASS, 226 of 226 each.
- Mutations, each restored and checked by SHA-256:

  | # | Mutation | Caught by |
  |---|---|---|
  | B1 | Log the temporary password at Debug | `Temporary_password_appears_in_no_log_entry_at_any_level…` |
  | B2 | Remove the acting administrator's `MustChangePassword` check | `Acting_account_that_is_no_longer_a_normal_administrator…` (1 of 3 cases) |
  | B3 | Unique-index mapping always false | `Username_taken_after_the_check…` (the before-insert case) |
  | F1 | `inert={false}` | "makes the page underneath inert while it is open" |
  | F2 | Stale marking refetches actively | the unknown-outcome cases ("resends nothing") |
  | F3 | Cache the whole create response | "caches only the user, refreshes the list, and opens the one-time dialog" |

**Implementer-reported and not independently confirmed:**
- The email and race probes, and the 19 s busy timing.
- The Pass 1 mutations M1–M14 and F1–F5. They overlap with, but are not identical to, the mutations above.
- The Pass 3 Playwright reproduction in Chrome and Edge.
- The Pass 3 log search, which by its own account left out one run's password. The scratch logs were deleted, so this cannot be checked now. The code-level log test (and B1) covers the behavior.

**User-reported manual checks:** steps 1–9 with the corrected step 3, and the reload check. They are accepted as reported.

**Required checks not run:** manual step 3a, as above. Everything else in the slice's Verification section ran.

**Artifacts:**
- The isolated copy (sources plus `node_modules`, about 211 MB) was built and tested and then deleted.
- Kept: the test logs, TRX files, and mutation logs in `<scratchpad>/review04-out`.
- The working tree was not built or tested. `git status` still shows the same 40 entries, and `wwwroot` keeps its 2026-11-07 18:31 timestamp.
- No `transport-manager-auth-tests-*` files remain in `%TEMP%`.
- Running the copied backend may have added a Data Protection key under `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys`. This was not checked.

### Scope assessment

The implementation stayed within the slice.

**Necessary supporting work:**
- The empty-body `401`/`403` support in the exception handler, needed for the confirmed re-check responses.
- `ActiveAccountLimit.IsReached` and `UserRoles.TryGetRole`.
- The extracted busy helper, now shared with the list read. The list read's behavior is unchanged, its tests pass, and DESIGN asks for the shared write behavior.
- The `Services/Validation/` folder and its `AGENTS.md` tree entry.
- A minimal `Dialog` component.
- The `userQueryKeys` refactor of the list key, which produces the same key.

**Not scope creep:**
- The DESIGN updates are confirmed decision records from Passes 1–3.
- `getUser` was correctly left out of the frontend.
- Slices 05–10 were not implemented.

### Completion-report assessment

**Accurate:**
- The changed-file list matches `git status`: 40 entries, all accounted for.
- The decisions match the DESIGN additions.
- The test descriptions match what the tests assert.
- Git state, base, and HEAD are correct.
- The Pass 3 cause analysis matches the code: no application path closes the dialog on navigation.
- The `wwwroot` the user tested was built from the final code.

**Corrected in a later pass, not overstated now:** Pass 1 called the `SessionLifetimeMonitor` failures "pre-existing". Pass 2 corrected this to failures under heavy machine load, and this review's 10 clean runs support that.

**Incomplete but disclosed:**
- One Playwright run's password was not included in the Pass 3 log search.
- Step 3a was not run by the user.

**Unsupported or contradicted claims:** none found.

### Handoff

Ready to accept and proceed.

Before committing, the user may optionally run manual step 3a (Back after typing `/korisnici`, Stay, then Leave). It is not required for acceptance.

#### Commit proposal — Slice 04, Review 1

Paths that belong to the slice:

```
AGENTS.md
docs/DESIGN.md
docs/features/user-management/slices/04-create-user.implementation.md
docs/features/user-management/slices/04-create-user.review.md
Tests/TransportManager.Api.Tests/Controllers/UserCreateTests.cs
Tests/TransportManager.Api.Tests/Services/RequestDtoRedactionTests.cs
Tests/TransportManager.Api.Tests/Services/TemporaryPasswordGeneratorTests.cs
Tests/TransportManager.Api.Tests/Services/UserCreateServiceTests.cs
Tests/TransportManager.Api.Tests/Services/UserFieldRulesTests.cs
TransportManager-be/TransportManager.Api/Controllers/ExceptionHandling/ApiExceptionHandler.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/ActiveAccountLimit.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/UserRoles.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/CreateUserRequestDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/CreateUserResponseDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/UserDto.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/ApplicationRejectionException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/ForbiddenException.cs
TransportManager-be/TransportManager.Api/Services/Exceptions/UnauthorizedException.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/TemporaryPasswordGenerator.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-be/TransportManager.Api/Services/Validation/UserFieldRules.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/components/CreateUserDialog.test.tsx
TransportManager-fe/src/components/CreateUserDialog.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/components/TemporaryPasswordDialog.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.tsx
TransportManager-fe/src/context/TemporaryPasswordContextDefinition.ts
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/utils/useUserWriteOutcome.ts
TransportManager-fe/src/utils/userWriteFailure.test.ts
TransportManager-fe/src/utils/userWriteFailure.ts
```

Do not include (all ignored, so `git add` of the paths above will not pick them up):

- Build and runtime output: `bin/`, `obj/`, `openapi/`, `wwwroot/`, and `node_modules/`.
- The dev database `transport-manager.db`, which held the `um04-` test data before the cleanup SQL.
- `.vs/` and `TransportManager.Api.csproj.user`.
- `.claude/settings.local.json` and `TransportManager-be/.claude/`, of unknown origin and not part of the slice.
- `docs/conversations/`.

Unexpected: nothing in the tracked or untracked set. Outside the repository, Pass 3 and this review may each have added a Data Protection key under `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys`.

Suggested commit message:

```
feat(user-management): create a user and show the temporary password once

Add GET /api/users/{id} and POST /api/users with anti-forgery, field
validation, an in-transaction acting-administrator re-check, the
username and active-account rules, race and busy handling, and an audit
entry. The server generates a 12-character look-alike-free temporary
password that is returned once and redacted everywhere else.

The frontend adds the create dialog, the disabled create action at six
active accounts, the one-time password dialog above the routes, and the
shared write-failure handling (DATABASE_BUSY, unknown outcome,
remembered-outcome hint) for Slices 05-10.
```
