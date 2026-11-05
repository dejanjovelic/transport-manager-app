# Review record — user-management Slice 02: Administrator views the active user list

## Review 1 - 2026-11-05 - ACCEPT

- Base commit: `493a72e33f893e58d21a18fc1023e2f94f23bbd8` (`master`). HEAD: `493a72e33f893e58d21a18fc1023e2f94f23bbd8` (no commits on the branch).
- Reviewed: implementation record Pass 1 (initial) and Pass 2 (narrow-layout correction), and the working-tree diff against the base, including untracked files.
- User-supplied evidence: after Pass 2, every step of the manual script passed in a real browser, including the 360 px layout. Before Pass 2, the role steps passed (Operator through a direct database change, a demoted administrator, and the restore), and the narrow layout failed. Below 320 px, every page, including the login page, scrolls sideways with background seams. This comes from the existing `body { min-width: 320px }` and is not part of this slice. The review confirmed that this rule exists at the base commit (`main.scss` line 14).

### Verdict

**ACCEPT.** No blocking defect, authoritative violation, or material verification gap remains. Every acceptance criterion has adequate implementation and test evidence. I reproduced the full backend and frontend verification in an isolated copy, and nine of my own ten mutations were caught. The one partial survivor is a weakness in a test's sensitivity, not a defect (see Optional improvements). The parts that depend on a real browser (layout, guard, link, and warning) rest on the user's manual run, not on automation. The Serbian ordering relies on ICU and was verified only on the development machine. The design already requires the ICU-mode check on the server.

### Findings

**Required findings:** None.

**Open decisions**

1. **A `503 DATABASE_BUSY` on the list read shows the connectivity notice.**
   - Observed: `UsersPage` gets no list content for this error. `ListFailure` returns null because `isConnectivityFailure` treats every `503` as a connectivity failure ([requestFailure.ts:3](../../../../TransportManager-fe/src/api/requestFailure.ts#L3)). The global `ConnectionNotice` then shows `Veza sa serverom nije dostupna…` with a retry button.
   - Consequence: when the database is busy, the administrator reads that the server is unreachable. Retry works, and nothing is lost. A busy error on a read is rare under WAL, and no test covers this path.
   - The design defines `DATABASE_BUSY` handling only for user-management forms (DESIGN "API error handling"). It does not define it for list reads.
   - Decision needed: keep the connectivity notice for list reads, or show the `DATABASE_BUSY` message on the list. This is not blocking. It can be decided together with the form handling in Slices 04–10.

**Optional improvements**

1. **The multi-role rejection test does not reliably catch a "first role claim" mistake.**
   - [UserListTests.cs](../../../../Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs), `Callers_other_than…(AdministratorWithSecondRole)`.
   - Mutation: the policy assertion changed from `roles.Count == 1 && roles[0] == Administrator` to `roles.Count >= 1 && roles[0] == Administrator`. In six identical runs, the test caught it 3 times and missed it 3 times.
   - Cause: the order of the role claims follows `GetRolesAsync`, which has no `ORDER BY`. That order effectively follows the random role IDs.
   - The real policy (`Count == 1`) does not depend on order, so the shipped code is correct and its test result is deterministic.
   - Possible hardening: a second case in which the extra role sorts first (for example `Viewer` added before `Administrator`), or an assertion that does not depend on claim order.
2. **A doc comment is attached to the wrong class.** In [AdministratorRecoveryServiceTests.cs:413-418](../../../../Tests/TransportManager.Api.Tests/Services/AdministratorRecoveryServiceTests.cs#L413-L418), the new `FailingActiveCountInterceptor` was inserted between the existing `<summary>` of `FailingCommitUnitOfWork` and that class. As a result, the interceptor has two summaries and `FailingCommitUnitOfWork` has none. This is cosmetic only.

### Acceptance criteria

1. **`GET /api/users` returns 200 to a normal administrator: active accounts only, in Serbian order, with the username tie-break.** PASS.
   - Implementation: [UserManagementService.cs](../../../../TransportManager-be/TransportManager.Api/Services/UserManagementService.cs) filters on `IsActive` and sorts with `sr-Latn-RS`, then by username with Serbian and then ordinal comparison.
   - Test: `Administrator_gets_active_accounts_in_serbian_alphabetical_order…` covers C/Č/Ć, D/Dž/Đ, L/Lj, N/Nj, S/Š, and Z/Ž, the `petrovic1`/`petrovic2` tie-break, and an excluded inactive account.
   - My mutation M3 (filter removed) was caught.
   - Limitation: ICU behavior was verified on this machine only.
2. **At most 25 rows per page; the response contains the page number, `pageSize = 25`, the totals, and the active count.** PASS.
   - Test: `Pages_hold_at_most_25_rows…` covers 25 accounts and 26 accounts.
   - Test: `Rows_contain_only…` asserts the exact set of top-level properties.
3. **A page beyond the last returns 200 with an empty list and the total.** PASS.
   - Test: page 2 of 1, page 3 of 2, `int.MaxValue`, and `100000001`. The last case guards against int overflow; the service uses `long` for the offset.
4. **A page below 1 returns 400 `ValidationProblemDetails` and no list.** PASS.
   - Implementation: `[Range(1, int.MaxValue)]` on `page`.
   - Test: theory with `0` and `-1`. It checks `application/problem+json`, that only `errors.page` is present with the Serbian message, and that there is no `items`.
5. **The active-account count includes every `IsActive` account, whatever its roles.** PASS.
   - Test: `Active_account_count_includes…` uses a no-role account, a two-role account, and an excluded inactive account.
   - My mutation M4 (every account counted) was caught.
6. **Anonymous gets an empty 401. A restricted session, an Operator, a Viewer, and a multi-role administrator get an empty 403.** PASS.
   - Implementation: the policy in [ServiceCollectionExtensions.cs](../../../../TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs) uses `RequireAuthenticatedUser`, `RequireClaim(RequiresPasswordChange, "False")`, and `RequireAssertion` for exactly one role claim equal to `Administrator`. It reads claims only: no handler and no database query.
   - Test: the theory covers all five callers and checks the empty body and `no-store`.
   - My mutation M2 (role value ignored) was caught for Operator and Viewer.
   - M1 was caught only sometimes; see Optional improvement 1.
7. **A demoted administrator is rejected on the next request.** PASS.
   - Mechanism: `SecurityStampValidator` with `ValidationInterval = 0` rebuilds the principal through the role-aware `AuthenticationClaimsPrincipalFactory` on every request. A role change through `UserManager` does not rotate the stamp, so the test proves that the role claim is rebuilt, which the design requires to be proven.
   - Test: `Demoted_administrator_is_rejected_on_the_next_request`.
   - Manual: the user confirmed it in a real browser on reload.
8. **`no-store` and `no-cache` on `GET /api/users` responses.** PASS. `AssertNoStore` is asserted on 200, 400, 401, and 403 responses.
9. **Lockout flag only while `LockoutEnd` is later than now; pending-change flag; invalid-role marker.** PASS.
   - Service test with `MutableTimeProvider`: `LockoutEnd` at now−1 s, now, now+1 s, and none, then again after advancing the clock.
   - Integration test for both flags.
   - The `role: null` cases are covered in the backend tests and the frontend columns test.
   - My mutations M5 (first role used instead of the single role) and F2/F3 (frontend marker and flag) were caught.
10. **No password hash, security stamp, or last-sign-in value in a row.** PASS.
    - DTO: [UserListItemDto.cs](../../../../TransportManager-be/TransportManager.Api/Services/Dtos/Users/UserListItemDto.cs) has no such field.
    - Test: exact row property set, plus the stored hash, security stamp, and concurrency stamp values are absent from the response text.
11. **`/korisnici` shows the list to an administrator; others go to `/` silently; the link is shown only to administrators.** PASS.
    - Implementation: `AdministratorRoute` nested inside `NormalSessionRoute`, and the conditional link on the home page.
    - Tests: guard tests for Operator and Viewer (no list request is sent), and link tests.
    - My mutation F1 (link shown to everyone) was caught.
    - Real browser: verified by the user.
12. **An empty 403 shows `Nemate pravo pristupa ovoj stranici.` and keeps the session.** PASS.
    - Test: the frontend 403 test checks that no sign-out is sent and that the page stays.
    - My mutation F4 (403 treated as a session loss in the interceptor) was caught.
13. **The page shows the active-account count, and the over-limit warning appears only above six.** PASS.
    - Tests: frontend tests at 6 (no warning) and 7 (exact warning text).
    - Real browser: the user reported that every step of the manual script passed. Step 5 (the warning) is marked optional in the script. I take the user's statement to include it, but this is user-reported evidence.
14. **`--recover-admin` prints the warning with more than six active accounts, and not otherwise.** PASS.
    - Implementation: the count is read inside the recovery transaction before commit, as recorded in DESIGN.
    - Tests: three `RecoverAdminCommandTests` (7 accounts warns even when the count did not change; 6 accounts does not warn; a refusal with 7 accounts does not warn).
    - The rollback when the count read fails is tested at service level.

### Tests and verification

**What the tests prove**

- Real HTTP integration through `AuthenticationWebApplicationFactory`, covering:
  - the policy for every caller;
  - per-request rebuilding of the role claim;
  - ordering, paging, and validation;
  - `no-store`;
  - the exact JSON contract.
- At service level: the exact lockout time boundaries, and the mapping of exhausted `SQLITE_BUSY` retries to `DATABASE_BUSY`.
- The recovery count and the rollback of the whole recovery when the count read fails.
- Frontend behavior in jsdom through `renderApp` and the session test server.

**What they do not prove**

- Real-browser layout. jsdom cannot render layout; the user's manual run covers it.
- ICU behavior on the production server.
- How the page shows a `503 DATABASE_BUSY` (Open decision 1).
- The page-level 401 exclusion in isolation. The implementer disclosed this as a surviving mutation; the user-visible 401 behavior is covered end to end.
- The integration test for the lockout flag uses the system clock. The exact boundaries are proven only at service level, which is adequate.

**Independently reproduced** (isolated copy of the working tree in the session scratchpad):

- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `dotnet format TransportManager.sln --verify-no-changes`: PASS.
- `dotnet test TransportManager.sln`: PASS, 317/317.
- `npm run generate:api`: the regenerated `api-schema.d.ts` hash is identical to the committed diff.
- `npm run lint`: PASS.
- `npm run build` (includes `check:api` and `tsc -b`): PASS.
- `npx vitest run`: PASS, 8 files, 177/177.
- The first frontend attempt failed with `MODULE_NOT_FOUND`, and one test failed. Cause: my copy step excluded every `bin` directory, including those inside `node_modules`. After `node_modules` was copied in full, all checks passed. This was a review-environment error, not a project problem.

**My own mutations** (each restored byte for byte, checked with SHA-256; each run executed tests):

| # | Mutation | Result |
|---|---|---|
| M1 | Policy checks only the first role claim (`Count >= 1`) | caught in 3 of 6 runs (order-dependent) |
| M2 | Policy ignores the role value | caught (Operator and Viewer) |
| M3 | Active filter removed | caught (3 tests) |
| M4 | Active count counts every account | caught (3 tests) |
| M5 | First role instead of `TryGetSingleRole` | caught |
| F1 | `Korisnici` link shown to everyone | caught |
| F2 | `Neispravna uloga` marker removed | caught |
| F3 | Lockout badge driven by `mustChangePassword` | caught |
| F4 | Interceptor treats 403 as a session loss | caught |

**Reported by the implementer but not independently confirmed**

- The implementer's own mutation table.
- The headless-Chrome layout measurements from Pass 2.
- That the Serbian wording and the two DESIGN decisions were approved in the preview. The preview conversation is not in the repository.

**Manual checks**

- Reported by the user: every step of the manual script, after Pass 2.
- Not run by anyone: the ICU-mode check on the server. This is a deployment item, not part of this slice.

**Artifacts**

- The verification ran only in `…\scratchpad\review02\repo`, a robocopy of the working tree without `.git`, `bin`, `obj`, the database, or logs.
- In that copy, the runs created `bin/`, `obj/`, `openapi/`, `wwwroot/`, test logs, and temporary test databases.
- The copy was deleted after the review. Only the mutation helper script remains in the scratchpad, outside the repository.
- Nothing ran in the repository. Its `git status` is the same as at the start (15 modified, 12 untracked). No ignored file in the repository was touched by the review.

### Scope assessment

The implementation stayed within the slice.

**Necessary supporting work**

- `ActiveAccountLimit`.
- `AdministratorRecoveryOutcome`, the changed `IAdministratorRecoveryService` signature, and the mechanical `.Result` adaptations in the existing tests.
- `isForbidden`.
- `.page-link + .page-link` spacing.
- The two DESIGN entries recording confirmed decisions.

**Approved additions**

- Prev/Next paging controls, approved per the record.
- The loading text `Učitavanje korisnika...`, flagged by the implementer. It is small and harmless.

**Not implemented, as required**

- Filters, search, and other sort keys (Slice 03).
- `GET /api/users/{id}` and every write action (Slices 04–10).
- Disabling the create and reactivate actions.
- A shared navigation menu.
- Excel export and print view.

The narrow-layout fix in Pass 2 is scoped to `.users-page`, so other pages are unaffected. The sideways scroll below 320 px exists at the base commit and is outside this slice.

### Completion-report assessment

**Accurate**

- The changed-file set matches `git status` exactly.
- Base and HEAD are correct.
- The build and test claims were reproduced.
- The generated file is reproducible.
- The test descriptions match the code.
- The AutoMapper exception is justified: the package is not installed, and the row combines the user, the roles store, and the injected clock.
- The 401 mutation survivor, the ICU limitation, and the Vitest drive-letter quirk are disclosed honestly.

**Out of date, but not wrong when written**

- Pass 2 left criterion 13's real-browser warning and step 3 open. The user's later manual run closes them.

**Incomplete**

- The report does not mention the doc comment placed on the wrong class (Optional improvement 2).
- The report does not mention that the multi-role test depends on claim order (Optional improvement 1).
- The report does not mention how a `DATABASE_BUSY` on the list read is shown (Open decision 1).

**Contradicted:** None.

### Handoff

Ready to accept and proceed. Optionally, before committing:
- harden the multi-role test (Optional improvement 1);
- move the misplaced doc comment (Optional improvement 2).

Record Open decision 1 for Slices 04–10.

#### Commit proposal — Slice 02, Review 1

Paths that belong to the slice:

```
Tests/TransportManager.Api.Tests/Controllers/AdministratorRecoveryTests.cs
Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs
Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs
Tests/TransportManager.Api.Tests/Services/AdministratorRecoveryServiceTests.cs
Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/ActiveAccountLimit.cs
TransportManager-be/TransportManager.Api/LocalCommands/RecoverAdminCommand.cs
TransportManager-be/TransportManager.Api/Services/AdministratorRecoveryService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/UserListDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/UserListItemDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IAdministratorRecoveryService.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/Models/AdministratorRecoveryOutcome.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-be/TransportManager.Api/Startup/AuthenticationPolicies.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/requestFailure.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/pages/PrivateHomePage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/routes/AuthRoutes.tsx
TransportManager-fe/src/styles/main.scss
docs/DESIGN.md
docs/features/user-management/slices/02-view-active-user-list.implementation.md
docs/features/user-management/slices/02-view-active-user-list.review.md
```

Do not include these ignored items:
- `bin/`, `obj/`, `openapi/`, and `wwwroot/` (build output);
- `TransportManager-be/TransportManager.Api/transport-manager.db*` (the local database used for the manual test);
- `Tests/.../bin/.../Logs/` (test logs);
- `.vs/`, `*.csproj.user`, `.claude/settings.local.json`, `TransportManager-be/.claude/`;
- `docs/conversations/`.

Nothing unexpected was found. No non-ignored item outside the slice is present.

Suggested commit message:

```
feat(user-management): administrator views the active user list

Add the claims-only Administrator policy and GET /api/users with the
default view: active accounts in Serbian order with a username
tie-break, 25-row pages, and the active-account count. Add the
administrator-only /korisnici page with flags, the invalid-role
marker, the over-limit warning, and the 403 message, and the home
link. --recover-admin warns after a successful recovery that ends
with more than six active accounts.
```

## Review 2 - 2026-11-05 - ACCEPT

- Base commit: `493a72e33f893e58d21a18fc1023e2f94f23bbd8` (`master`). HEAD: `493a72e33f893e58d21a18fc1023e2f94f23bbd8` (no commits on the branch).
- Reviewed: implementation record Pass 3 (Review 1 optional improvements), and the final working-tree state of the whole slice against the base, including untracked files. Passes 1 and 2 were reviewed in Review 1. This review rechecks only what Pass 3 or the new user evidence could change.
- User-supplied evidence: the manual script was run after Pass 2. It was not repeated after Pass 3, which changed only tests. Every step passed except optional step 5 (the over-limit warning), which was not run. The narrow layout passes at 360 px. Below 320 px every page scrolls sideways because of the existing `body { min-width: 320px }`, which is outside this slice.
- **Correction to Review 1.** Review 1 read "every step" as including step 5 and listed a real-browser run of the warning as user-reported evidence for criterion 13. The user has now said step 5 was not run. Review 1 is left unchanged as a historical record. This review supersedes it for criterion 13: the warning is covered by automated tests only.

### Verdict

**ACCEPT.** Pass 3 changed only two test files, and both changes do what the record claims:

- The new policy theory catches the "first role claim" mutation deterministically.
- The misplaced doc comment is back on `FailingCommitUnitOfWork`.

I reproduced the full backend and frontend verification on the final code in an isolated copy, and every one of my three policy mutations was caught.

**Limitation that needs a real browser.** Without manual step 5, nobody has seen the over-limit warning in a real browser:

- jsdom proves that the warning appears at 7 active accounts and not at 6, with the exact text.
- The page uses the count from the integration-tested API contract, and the warning uses the existing `.alert` class.
- Only how the warning looks on screen is unverified. That is a small residual risk, not a material gap.

Running step 5 before committing is recommended but not required for acceptance.

### Findings

**Required findings:** None.

**Open decisions**

1. **A `503 DATABASE_BUSY` on the list read shows the connectivity notice.** This is carried over unchanged from Review 1, Open decision 1, and was left out of Pass 3 on purpose.
   - The design defines `DATABASE_BUSY` handling for user-management forms only.
   - Decision needed: keep the connectivity notice for list reads, or show the busy message on the list. This can be decided together with the form handling in Slices 04–10. It is not blocking.

**Optional improvements**

1. **One `using` is out of order.** In [UserListTests.cs:2](../../../../Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs#L2), `using System.Security.Claims;` sits between `System.Net` and `System.Net.Http.Json`. `dotnet format --verify-no-changes` passes, so no rule enforces the order. This is cosmetic only.

### Acceptance criteria

Criteria 1–5, 7–12, and 14 are unchanged since Review 1: no production code changed in Pass 3 (see the evidence under Tests and verification). Their Review 1 status and evidence stand, and all their tests passed again in this review.

1. Active accounts, Serbian order, username tie-break. **PASS** (as in Review 1).
2. At most 25 rows per page; page, `pageSize`, totals, and active count in the response. **PASS** (as in Review 1).
3. A page beyond the last returns 200 and an empty list. **PASS** (as in Review 1).
4. A page below 1 returns 400 `ValidationProblemDetails`. **PASS** (as in Review 1).
5. The active count includes every `IsActive` account. **PASS** (as in Review 1).
6. Anonymous gets an empty 401; a restricted session, Operator, Viewer, and a multi-role administrator get an empty 403. **PASS**, now with stronger evidence.
   - The new theory `Administrator_policy_rejects_a_second_role_claim_in_either_order` evaluates the registered `Administrator` policy through `IAuthorizationService`. It checks that a single `Administrator` role succeeds and that a second role fails in both claim orders.
   - My mutations, all caught:
     - M1 (`Count >= 1` plus a first-claim check) failed both Administrator-first cases in 3 of 3 runs.
     - M6 (any `Administrator` claim accepted) failed all four theory cases.
     - M7 (policy always fails) failed the single-role assertion.
   - The HTTP case still depends on claim order under M1: it failed in 1 of my 3 runs. It stays as end-to-end evidence, which is acceptable.
7. A demoted administrator is rejected on the next request. **PASS** (as in Review 1).
8. `no-store` and `no-cache` headers. **PASS** (as in Review 1).
9. Lockout flag, pending-change flag, and invalid-role marker. **PASS** (as in Review 1).
10. No hash, security stamp, or last-sign-in value in a row. **PASS** (as in Review 1).
11. The page, the guard, and the link. **PASS**. The user verified them in a real browser after Pass 2. Pass 3 changed no frontend file.
12. An empty 403 shows the message and keeps the session. **PASS** (as in Review 1).
13. The active-account count is shown, and the over-limit warning appears only above six. **PASS**, with one limitation.
    - Implementation: [UsersPage.tsx:72-77](../../../../TransportManager-fe/src/pages/UsersPage.tsx#L72-L77). The warning renders only when `activeAccountCount > maxActiveAccounts`, as a `p.alert` with `role="alert"`.
    - Tests: jsdom tests at 6 (no warning) and 7 (exact text). Review 1's mutation of the limit (`>=` 6) was caught.
    - Real browser: the user saw the count in manual step 2. The warning (step 5) was **not run**, which corrects Review 1.
    - Remaining limitation: nobody has seen the warning rendered in a real browser.
14. `--recover-admin` prints the warning above six, and not otherwise. **PASS** (as in Review 1).

### Tests and verification

**What Pass 3's tests prove**

- The real registered `Administrator` policy rejects two role claims in either order and accepts exactly one `Administrator` claim. This no longer depends on the order in which `GetRolesAsync` returns roles.

**What they do not prove**

- That the test principal matches the shape of the cookie-built principal exactly. The test builds the principal by hand.
- That gap is covered end to end by the existing HTTP theory and the demoted-administrator test.

**The new theory's host**

- It starts the test host without `InitializeDatabaseAsync`.
- `AuthenticationWebApplicationFactory.Dispose` deletes the temporary database and its `-shm` and `-wal` files.
- No test database remained in `%TEMP%` after my runs.

**Production code unchanged in Pass 3**

- `ServiceCollectionExtensions.cs` was last written at 21:17, after the Pass 3 test edits at 21:15. That timing fits the restore after the implementer's M1 mutation.
- Its diff against the base contains exactly the policy and registration that Review 1 inspected: `Count == 1` with an ordinal `Administrator` comparison.
- Review 1 recorded no hash for the file, so a byte-level comparison with Review 1's state is not possible.
- Every other production file was last modified before Review 1 was written at 21:03.

**Independently reproduced** (on the final code, in an isolated copy)

| Check | Result |
|---|---|
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS |
| `dotnet test TransportManager.sln`, two runs | PASS, 321/321 both times |
| `npm run lint` | PASS |
| `npm run build` (includes `check:api` and `tsc -b`) | PASS |
| `npx vitest run` | PASS, 8 files, 177/177 |
| Line endings of the two edited test files | LF, confirmed with `file` |

**My own mutations** (all in the copy)

- Each run executed tests: 17 `UserListTests`.
- The file was restored and checked with SHA-256 against the original and against the repository file.

| # | Mutation | Result |
|---|---|---|
| M1 | Policy assertion `Count >= 1` | caught 3/3 by the new theory's two Administrator-first cases; the HTTP case also failed in 1 of 3 |
| M6 | Any `Administrator` claim accepted | caught: all 4 theory cases and the HTTP case |
| M7 | Policy always fails | caught: 13 tests, including the theory's single-role assertion |

- **Restore incident.** My first helper script stored its backup in `/tmp` but restored from a different path. As a result, M6 and M7 were not applied, and the copy stayed in the M1 state for a moment.
  - I restored the copy from the backup and confirmed its SHA-256 equal to the repository file before running M6 and M7.
  - This happened only in the copy. The repository was not touched.

**Reported by the implementer but not independently confirmed**

- The implementer's own three M1 runs. My runs agree with them.

**Required checks not run**

- `npm run generate:api` was not rerun in this review.
- The backend contract has not changed since Review 1, which confirmed that the regenerated file is identical.
- `npm run build` ran `check:api`, which passed.

**Manual checks**

- Step 5 (the over-limit warning in a real browser) was not run by anyone. It is recommended before committing:
  1. Make more than six accounts active.
  2. Open `/korisnici`.
  3. Expected: the red `Aktivno je N naloga, a dozvoljeno je najviše 6. …` warning appears under the count.
- The ICU-mode check on the server remains a deployment item.

**Where the checks ran and what they created**

- Location: `…\scratchpad\review02b\repo`, a robocopy of the working tree without `.git`, `bin`, `obj`, `node_modules` (copied separately in full), `openapi`, `wwwroot`, `Logs`, `docs/conversations`, or the databases.
- Created in the copy: `bin/`, `obj/`, `openapi/`, `wwwroot/`, test logs, and temporary test databases (the factory deletes them).
- Also created: a temporary `/tmp/orig.cs` backup, which was deleted.
- Cleanup: the whole copy was deleted after the review.
- In the repository: nothing ran, and `git status --untracked-files=all` lists the same 29 entries as at the start. The only write is this review entry.

### Scope assessment

Pass 3 stayed within the approved optional improvements:

- one new test theory, with its helper and the usings it needs;
- the moved doc comment.

It changed no production or frontend code and adds no behavior. Open decision 1 was deliberately left out. The scope assessment of the whole slice from Review 1 stands.

### Completion-report assessment (Pass 3)

**Accurate**

- The trigger and the scope of the changes.
- "No production code changed": consistent with the diff content and the modification times.
- 321/321, the build, and the format check: reproduced.
- M1 caught 3/3 by the two Administrator-first cases, while the reversed-order cases pass under M1: reproduced.
- LF line endings: confirmed.
- The frontend was not rerun because no frontend file changed: true, and my rerun passed.

**Incomplete (minor)**

- The record does not say that the HTTP case still fails only sometimes under M1. It does say the HTTP case is kept as end-to-end evidence.

**Contradicted:** None.

### Handoff

Ready to accept and proceed. Optionally, before committing:

- run manual step 5 to see the over-limit warning in a real browser;
- reorder the misplaced `using` (Optional improvement 1).

Record Open decision 1 for Slices 04–10.

#### Commit proposal — Slice 02, Review 2

Paths that belong to the slice, from `git status --untracked-files=all`:

```
Tests/TransportManager.Api.Tests/Controllers/AdministratorRecoveryTests.cs
Tests/TransportManager.Api.Tests/Controllers/UserListTests.cs
Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs
Tests/TransportManager.Api.Tests/Services/AdministratorRecoveryServiceTests.cs
Tests/TransportManager.Api.Tests/Services/UserManagementServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/ActiveAccountLimit.cs
TransportManager-be/TransportManager.Api/LocalCommands/RecoverAdminCommand.cs
TransportManager-be/TransportManager.Api/Services/AdministratorRecoveryService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/UserListDto.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/UserListItemDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IAdministratorRecoveryService.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/Models/AdministratorRecoveryOutcome.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-be/TransportManager.Api/Startup/AuthenticationPolicies.cs
TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/requestFailure.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/pages/PrivateHomePage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/routes/AuthRoutes.tsx
TransportManager-fe/src/styles/main.scss
docs/DESIGN.md
docs/features/user-management/slices/02-view-active-user-list.implementation.md
docs/features/user-management/slices/02-view-active-user-list.review.md
```

Do not include these ignored items:
- `bin/`, `obj/`, `openapi/`, and `TransportManager-be/TransportManager.Api/wwwroot/` (build output);
- `TransportManager-be/TransportManager.Api/transport-manager.db`, `-shm`, and `-wal` (the local database used for the manual test);
- `TransportManager-fe/node_modules/`;
- `.vs/`, `TransportManager.Api.csproj.user`, `.claude/settings.local.json`, and `TransportManager-be/.claude/` (local tooling);
- `docs/conversations/`.

Nothing unexpected was found. Every non-ignored item in the working tree belongs to the slice.

Suggested commit message:

```
feat(user-management): administrator views the active user list

Add the claims-only Administrator policy and GET /api/users with the
default view: active accounts in Serbian order with a username
tie-break, 25-row pages, and the active-account count. Add the
administrator-only /korisnici page with flags, the invalid-role
marker, the over-limit warning, and the 403 message, and the home
link. --recover-admin warns after a successful recovery that ends
with more than six active accounts.
```
