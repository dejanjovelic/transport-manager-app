# Implementation record: User-management Slice 04 — Create a user and show the temporary password once

## Pass 1 - 2026-11-07 - initial

The repository's `implement-slice` skill was followed by hand. The session started outside the repository, so the skill was not loaded automatically. Before code was written, `AGENTS.md` and `.claude/skills/implement-slice/SKILL.md` were re-read in full (approval condition 1).

### Implemented

User-management Slice 04, "Create a user and show the temporary password once". The pass delivers:

- **Single-user read:** `GET /api/users/{id}`.
- **Create:** `POST /api/users`, with:
  - anti-forgery protection;
  - field validation through shared attributes;
  - an in-transaction re-check of the acting administrator;
  - the username and active-account rules, in the agreed order;
  - mapping of the username race;
  - busy retry ending in `503 DATABASE_BUSY`;
  - the audit entry;
  - `201` with a `Location` header.
- **Temporary password:** a server-generated 12-character password that is redacted from the response record's string form.
- **Frontend:**
  - the create dialog on `/korisnici`;
  - the create action, disabled with an explanation at six or more active accounts;
  - the one-time password dialog above `<Routes>`, with an inert page underneath and a `beforeunload` warning, cleared on a confirmed session loss;
  - the shared write-failure handling (`DATABASE_BUSY`, unknown outcome, remembered-outcome hint) that Slices 05–10 reuse.

### Decisions

Material decisions resolved during this pass. Each is recorded in `docs/DESIGN.md` with "(Confirmed by the user on 2026-11-07, user-management Slice 04.)".

1. **Single-user DTO shape.**
   - Alternatives: a new `UserDto` with the list row's fields plus `concurrencyStamp`; or adding the stamp to `UserListItemDto`.
   - Recommended: the new DTO. The user chose the new DTO.
   - Result: `UserDto` with the 10 fields of `UserListItemDto` plus `concurrencyStamp`; `UserListItemDto` unchanged. Create returns `{ user: UserDto, temporaryPassword }`.
2. **Email format check.**
   - Alternatives: a `MailAddress`-based rule (recommended); the `EmailAddressAttribute` rule; or a `MailAddress` rule that requires a dot in the domain.
   - The user chose the dot-in-domain variant and refined it: the dot must not be the domain's first or last character.
   - Required tests: `a@`, `@b`, `a b@c.rs`, `Ana <a@b.rs>`, `ana@firma`, and `ana@firma.` rejected; `ana@firma.rs` accepted.
   - Condition: if `MailAddress` behaved differently in any case, stop and report. The probe (see Verification) matched in every case, so the condition did not trigger.
3. **Rule order.**
   - Alternatives: username first (recommended) or limit first. The user chose username first.
   - Condition: a test where both apply must return `USERNAME_TAKEN`.
4. **Audit `Changes` for create.**
   - Alternatives: Old/New with `Old = null` (recommended); new values only; or Old/New without the password fact.
   - The user chose Old/New with `Old = null`, plus `TemporaryPasswordGenerated: true`.

Proposals that the slice defers to the preview, approved by the user with one change:

- Audit names: `SignedInUser` and `UserCreated`. Recorded in DESIGN.
- Serbian UI wording, approved as proposed.
- The disabled-create explanation, changed by the user to `Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).` More than six accounts can be active after `--recover-admin`, so the action is disabled at six or more. Recorded in DESIGN.

Further approval conditions:

- **Condition 3: update the AGENTS.md places that list exception types and folders.**
  - `AGENTS.md` §11 already lists `UnauthorizedException` among its examples, so it was left unchanged.
  - The §4 folder tree gained `Services/Validation/`.
  - Note: `docs/DESIGN.md` line 60 lists the user-management exception types without `UnauthorizedException` or `ServiceUnavailableException`. It was left unchanged, because that list is a design record the user did not ask to change.
- **Condition 4: username race.** The probe confirmed the expected behaviour (see Verification). The unique-index mapping is therefore tested with an injected conflict.
- **Condition 5: `DATABASE_BUSY` timing.**
  - Production configuration: `Default Timeout=5` in `appsettings.json` and the fallback, 3 attempts, and 100–250 ms delays.
  - Estimate: about 15.5 s.
  - Measured with the production 5 s timeout: **19.0 s** to the `503` (three attempts, delays of 231 ms and 108 ms), about 6.2 s per attempt.
  - This is under the frontend's 30 s timeout, with about 11 s to spare. The manual step was added to the script below.

### Changed files

Backend (`TransportManager-be/TransportManager.Api/`):

- `Controllers/UsersController.cs`: adds `GET /api/users/{id}` and `POST /api/users` (`[ValidateAntiForgeryToken]`, `CreatedAtAction`).
- `Controllers/ExceptionHandling/ApiExceptionHandler.cs`: maps `UnauthorizedException` to `401`, and writes no body for a rejection without a code (empty `401`/`403`).
- `Services/Exceptions/ApplicationRejectionException.cs`: adds `HasBody`.
- `Services/Exceptions/ForbiddenException.cs`: adds a constructor without a code, for the empty `403`.
- `Services/Exceptions/UnauthorizedException.cs` (new): the in-transaction `401`.
- `Services/IServices/IUserManagementService.cs`: adds `GetUserAsync` and `CreateUserAsync`.
- `Services/UserManagementService.cs`:
  - single-user read and the create workflow;
  - acting-administrator re-check;
  - username and limit rules;
  - race mapping (Identity `DuplicateUserName` and the unique-index `DbUpdateException`);
  - audit entry;
  - the existing inline `DATABASE_BUSY` conversion extracted into one helper shared by all three methods.
- `Services/TemporaryPasswordGenerator.cs` (new): uses `RandomNumberGenerator`, with one character per required class and a Fisher–Yates shuffle.
- `Services/Validation/UserFieldRules.cs` (new): the Serbian messages, the limits, the normalization (trim to null, phone whitespace collapse), and the format attributes. They are shared with Slice 05.
- `Services/Dtos/Users/UserDto.cs`, `CreateUserRequestDto.cs`, `CreateUserResponseDto.cs` (new): the response record redacts `TemporaryPassword` in `PrintMembers`.
- `Domain/AuditEntry.cs`: adds `AuditActorTypes.SignedInUser` and `AuditOperations.UserCreated`.
- `Domain/ActiveAccountLimit.cs`: adds `IsReached(count) => count >= Maximum`.
- `Domain/UserRoles.cs`: adds `TryGetRole` (case-insensitive lookup returning the canonical name).
- `Startup/ServiceCollectionExtensions.cs`: registers `TemporaryPasswordGenerator` as a singleton.

Frontend (`TransportManager-fe/src/`):

- `api/generated/api-schema.d.ts`: **generated** by `npm run generate:api` (two operations, three schemas).
- `api/users.ts`: types, `userQueryKeys`, and `createUser` (fetches the anti-forgery token, then sends `X-CSRF-TOKEN`).
- `utils/userWriteFailure.ts` (new): `classifyUserWriteFailure` (DATABASE_BUSY before the connectivity check), the messages, and the remembered-outcome hint for the four DESIGN codes. `isConnectivityFailure` is unchanged.
- `utils/useUserWriteOutcome.ts` (new): the shared dialog hook. It holds the remembered unknown-outcome flag and marks stale queries without refetching.
- `components/Dialog.tsx` (new): a minimal modal. It never closes on an outside click; Escape works only when the caller allows it.
- `components/CreateUserDialog.tsx` (new): the React Hook Form create dialog. It cannot be closed while a save is in flight.
- `components/TemporaryPasswordDialog.tsx` (new): username, password, the copy button, and the explicit close button.
- `context/TemporaryPasswordContext.tsx`, `context/TemporaryPasswordContextDefinition.ts` (new): the provider above the routes, with the inert wrapper, `beforeunload`, and the clear on leaving the authenticated state.
- `App.tsx`: wraps `<Routes>` in the provider.
- `pages/UsersPage.tsx`: the "Novi korisnik" action, disabled with the explanation at six or more active accounts, and the dialog. The list query key now uses `userQueryKeys.list`, which is the same key.
- `styles/main.scss`: styles for the dialog, the backdrop, the hint, the actions, and the password.

Documentation:

- `docs/DESIGN.md`: confirmed decisions 1–4, the audit names, and the disabled-create explanation (design-record update).
- `AGENTS.md`: §4 tree gains `Services/Validation/` (condition 3).
- `docs/features/user-management/slices/04-create-user.implementation.md`: this record.

### Tests added or changed

Backend (`Tests/TransportManager.Api.Tests/`):

- `Controllers/UserCreateTests.cs` (new, 46 cases), HTTP integration:
  - GET `200` with the stamp and without the security stamp; `404`; policy `401`/`403`; `no-store` on every response;
  - `201` with a body and a resolvable `Location`;
  - stored normalization (trim, phone collapse, role case, blank email/phone to null);
  - restricted sign-in with the temporary password;
  - the password absent from every log record at every level (Trace and Debug captured) and from the audit entry;
  - the audit entry's fields and its exact 9-key `Changes`;
  - all six field errors at once with their messages; whitespace-only and missing fields showing only the required message;
  - boundaries (username 3/50/51 characters; names 100/101; email 256/257; phone 32/33 after normalization; character set; role case; email cases);
  - malformed JSON keeping the framework response;
  - `USERNAME_TAKEN` for the same name, a different letter case, and a deactivated account;
  - a concurrent race giving one `201` and one `USERNAME_TAKEN`, without a `500`;
  - the limit at 4, 5, 6, and 7 active accounts;
  - username taken reported before the limit;
  - deactivated acting administrator gets `401`; changed stamp gets `401`; demoted gets an empty `403`;
  - missing or invalid anti-forgery token gets `400`;
  - exhausted busy retries return `503 DATABASE_BUSY`;
  - every rejection writes nothing.
  - The setup helper now disposes its factory when setup fails (see Verification, artifacts).
- `Services/UserCreateServiceTests.cs` (new, 11 cases):
  - the in-transaction re-check on stale claims: missing, deactivated, stamp changed, or no stamp claim gives `401`; demoted, a second role, or a pending password change gives an empty `403`;
  - a username conflict injected before Identity's validator and before the insert, each giving `USERNAME_TAKEN`;
  - a failed audit write rolling the account back.
- `Services/TemporaryPasswordGeneratorTests.cs` (new): 10,000 samples (length, set, no look-alikes, each class, no repeats); the character sets; 1,000 samples against the configured Identity validators.
- `Services/UserFieldRulesTests.cs` (new): the seven agreed email cases plus edge cases; username characters equal Identity's defaults; phone normalization; role names in any letter case.
- `Services/RequestDtoRedactionTests.cs`: adds a `CreateUserResponseDto` case.

Frontend (`TransportManager-fe/src/`):

- `utils/userWriteFailure.test.ts` (new):
  - classification, with DATABASE_BUSY before connectivity; network error, timeout, `502`, `504`, and `503` without the code as unknown outcomes; validation, rejection, `401`, and other failures;
  - the hook marks only the given queries stale;
  - the flag survives busy, validation, and `500` replies and clears on success;
  - the hint with and without the password note; no hint for unrelated codes.
- `components/CreateUserDialog.test.tsx` (new, through `renderApp`):
  - the hint shown up front; the request body and `X-CSRF-TOKEN`;
  - success caches only `user`, refetches the list, opens the one-time dialog, and leaves no password in the cache;
  - field errors from `errors`; `USERNAME_TAKEN` beside the username field; other rejections as a form error;
  - DATABASE_BUSY keeps the input and saves again only by hand;
  - five unknown-outcome replies, each marking the list stale with no request resent;
  - the remembered hint after network error, then `400`, then busy, then `USERNAME_TAKEN`;
  - the flag is forgotten on close;
  - no hint without an earlier unknown outcome;
  - the dialog cannot be closed while a save is in flight.
- `context/TemporaryPasswordContext.test.tsx` (new):
  - explicit close only (Escape and an outside click do nothing);
  - the inert page underneath;
  - survives Back and in-app navigation;
  - `beforeunload` calls `preventDefault()` only while open;
  - no password in storage, the URL, or the query cache;
  - copy and copy failure;
  - cleared on a confirmed session loss.
- `pages/UsersPage.test.tsx`: create enabled at 5, disabled with the accessible explanation at 6 and 7, and disabled until the list has loaded.

### Verification performed

All in the repository working tree on branch `claude/user-management-create-user`, after the last code change, unless stated otherwise.

- Email probe (before any other code; a file-based .NET 10 program in the session scratchpad): every input matched decision 2.
  - `a@` and `@b` fail to parse.
  - `a b@c.rs` and `Ana <a@b.rs>` parse (to `b@c.rs` and `a@b.rs`), but the whitespace and Address-equality checks reject them.
  - `ana@firma` and `ana@firma.` parse, but the dot rule rejects them.
  - `ana@firma.rs` is accepted.
- Username race probe (temporary test, removed): in 20 of 20 races the outcome was `201` + `400`, with 0 busy retries, 0 failed user inserts, and 0 unique-constraint errors.
  - The second transaction waits at `BEGIN` (Serializable, which takes the write lock) and is then stopped by the service's pre-check.
  - The unique-index path is therefore unreachable through a real race. It is covered by the injected-conflict tests (condition 4).
- Busy timing probe (temporary test, removed): `503` after 19,041 ms with the production 5 s timeout.
- `dotnet build TransportManager.sln`: PASS, 0 warnings.
- `npm run generate:api`: PASS. A second run after the final code produced a byte-identical file (same SHA-256).
- `npm run build` (check:api + tsc + vite build): PASS.
- `npm run lint`: PASS (exit 0).
- `dotnet format TransportManager.sln --verify-no-changes`: PASS (exit 0).
- `dotnet test TransportManager.sln`, 10 runs on one build, a TRX file per run:
  - Runs 2–10: PASS, 456 of 456 each.
  - Run 1: FAIL, 1 of 456: `LocalCommandProcessTests.Bootstrap_command_writes_serbian_characters_as_utf8`, message "The application did not exit within 00:01:00; it may have started the web server or waited for input.", from `LocalCommandProcessTests.RunApplicationAsync` line 394.
  - This is an existing real-process test. That batch ran during heavy machine load: about 9 minutes per run, against about 1.5 minutes for runs 6–10. The slice does not touch the bootstrap command; its only start-up change is a singleton the command never resolves. Treated as a load timeout.
- `npx vitest run`, 10 runs:
  - 8 runs: PASS, 226 of 226.
  - Run 1 failed 2 and run 6 failed 1, all in the existing `SessionLifetimeMonitor.test.tsx > rounded-down boundaries` tests (`expected 300 to be +0`).
  - **Pre-existing:** the same file run on an untouched copy of `master` (`git archive master`, extracted outside the repository) failed 5 of 62 with the same assertions.
  - No new test failed in any run.
- `npm test` (default configuration, single run): 225 of 226, with the same pre-existing failure.
  - Earlier, under heavy machine load, the default parallel run could not start its workers ("Timeout waiting for worker to respond", no tests run). Environmental; resolved once the load dropped.
- Mutation evidence. Each mutation was restored, and the restore was verified by SHA-256 against the bytes captured just before it.

  | # | Mutation | Caught by |
  |---|---|---|
  | M1 | Acting-administrator `IsActive` check removed | HTTP deactivated test and service `Deactivated` case |
  | M2 | Acting-administrator stamp check removed | Service `StampChanged` case |
  | M3 | Acting-administrator role check removed | Service `Demoted` and `SecondRole` cases |
  | M4 | Limit `>=` changed to `>` | Limit case at 6 active accounts |
  | M5 | Service username pre-check removed | The order test; the taken-username tests still pass, because Identity's validator also rejects the name |
  | M6 | `DuplicateUserName` mapping removed | Injected conflict before Identity validation |
  | M7 | Unique-index `DbUpdateException` mapping removed | Injected conflict before the insert |
  | M8 | Audit written in a separate transaction after the account | Failed-audit-write rollback test |
  | M9 | Response redaction removed | Redaction test |
  | M10 | Generator's per-class guarantee removed | Two generator tests |
  | M11 | Look-alike digits allowed | Two generator tests |
  | M12 | Busy conversion to `503` removed | HTTP busy test and the existing service busy test |
  | M13 | Email dot rule removed | Three email cases |
  | M14 | Rule order swapped | The order test |
  | F1 | DATABASE_BUSY checked after the connectivity check | Classification test |
  | F2 | Flag cleared by other replies | Hook test |
  | F3 | Create disabled only above six | UsersPage case at 6 |
  | F4 | Reset on leaving the authenticated state removed | Session-loss test |
  | F5 | `preventDefault()` removed | `beforeunload` test |

  - F4 and F5 survived on their first attempt, and both results led to changes:
    - The first F4 removed an `open` guard that turned out to be redundant. The guard was deleted and the real reset was mutated instead.
    - The first F5 survived because a plain `Event` is also cancelled by `returnValue = ""`. The test now asserts the `preventDefault()` call, and the listener sets `returnValue = true` for older browsers.
  - The F4/F5 re-run with one worker and the default 5 s timeout also showed that the new app-level tests take about 5 s each on this machine. Typing now uses `{ delay: null }`, and those two suites have a 20 s per-test budget.
- Artifacts:
  - Builds wrote ignored `bin/`, `obj/`, `openapi/`, and `wwwroot/` (rebuilt by `npm run build`).
  - The test log `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/log-20261107.txt` (641 lines) contains no `temporaryPassword` field, test secret, or seed password.
  - 46 temporary `transport-manager-auth-tests-*.db` files in `%TEMP%` were left by the first `UserCreateTests` run, whose setup threw before the factory was owned. They held only test data, were deleted, and the helper now disposes the factory on a failed setup.
  - TRX and run logs remain in the session scratchpad.
  - The dev database `TransportManager-be/TransportManager.Api/transport-manager.db` was not used.

### Acceptance criteria status

1. `GET /api/users/{id}` 200/404/401/403 with `no-store`: **PASS** (UserCreateTests GET tests).
2. `201` with `{ user, temporaryPassword }` and a resolvable `Location`: **PASS** (`Valid_create_returns_201…`).
3. Active, exact role, `MustChangePassword`, normalized values, blank to null: **PASS** (normalization and blank tests).
4. 12 characters, no look-alikes, meets the policy, signs in restricted: **PASS** (generator tests; `Temporary_password_signs_the_new_user_in…`).
5. Not in logs, audit, or `ToString`: **PASS** (log and audit scan at every level; redaction test; M9).
6. One `400` with every field under camelCase keys, Serbian messages, whitespace counts as blank: **PASS** (validation tests).
7. `USERNAME_TAKEN` for deactivated and case-differing names; a race gives `201` + `USERNAME_TAKEN`, never `500`: **PASS** (taken theory; race test; injected-conflict tests; M6, M7).
8. Six active means `400` limit and nothing written: **PASS** (limit theory with boundaries 4–7; M4).
9. Deactivated or stamp-changed administrator gets `401`, demoted gets an empty `403`, nothing written: **PASS** (HTTP and service tests; M1–M3).
10. Missing or invalid anti-forgery token gets `400`, nothing written: **PASS**.
11. Exhausted busy retries give `503 DATABASE_BUSY`, nothing committed: **PASS** (HTTP busy test; M12). The real-database manual step is **NOT VERIFIED** (manual step 9).
12. Exactly one audit entry in the same transaction; a failed audit rolls back; a rejection writes none: **PASS** (audit test; rollback test; M8; the nothing-written assertions).
13. One-time dialog (survives navigation, explicit close, `beforeunload`, no storage, URL, or cache): **PASS in jsdom**. Real-browser Back, the reload prompt, clipboard, and inertness are **NOT VERIFIED** until manual steps 3–5.
14. Create disabled with an explanation at six or more: **PASS in jsdom** (F3). Real-browser rendering is **NOT VERIFIED** (manual step 7).
15. Frontend `DATABASE_BUSY`, unknown outcome, stale marking, remembered hint: **PASS in jsdom** (dialog and hook tests; F1, F2). Real-network behaviour is **NOT VERIFIED** (manual steps 8–9).

### Manual test script

Preconditions: an administrator account exists (from `--bootstrap-admin`). Usernames created here start with `um04-` so the cleanup can find them.

1. Start the backend with Ctrl+F5 (or `dotnet run --project TransportManager-be/TransportManager.Api`), then `npm run dev` in `TransportManager-fe`. Open `https://localhost:5173` and sign in as the administrator.
2. Open `/korisnici` and click **Novi korisnik**.
   - Expected: the allowed-characters hint is visible before anything is typed.
   - Click **Sačuvaj** with empty fields. Expected: the four required messages.
   - Enter username `ab` and email `ana@firma`, fill the rest, and save. Expected: the username and email messages from the server beside their fields.
3. Create `um04-prvi` with role Operater.
   - Expected: the **Privremena lozinka** dialog shows `um04-prvi` and a 12-character password without `0 O 1 l I`.
   - Click outside the dialog and press Escape. Expected: it stays open.
   - Try clicking the page behind it. Expected: nothing reacts.
   - Press the browser Back button. Expected: the page underneath changes and the dialog stays.
4. With the dialog open, press F5 and then try to close the tab.
   - Expected: the browser's leave-page warning both times. Cancel both.
   - Click **Kopiraj** and paste into Notepad. Expected: the same password; the button reads **Kopirano**.
   - Click **Lozinka je kopirana, zatvori**. Expected: the dialog closes; a reload now shows no warning.
5. In DevTools (F12):
   - Application → Local Storage and Session Storage: no password.
   - Network → `POST /api/users`: response headers contain `Cache-Control: no-store`.
   - Expected: the address bar never contained the password.
6. In a private window, sign in as `um04-prvi` with the copied password. Expected: the mandatory password-change page.
7. As the administrator, create `um04-2`, `um04-3`, and so on until **Aktivnih naloga: 6**.
   - Expected: **Novi korisnik** is disabled (still visible), with `Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).`
8. Deactivation is not available yet, so remove one `um04-` account with the cleanup SQL below if you need room. Then open the dialog, fill in a new `um04-` username, and set DevTools → Network → **Offline**. Save.
   - Expected: `Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje naloga pre ponovnog pokušaja.` and `Ako je izmena sačuvana, novu privremenu lozinku dobijate resetovanjem lozinke.`; the dialog and its input stay.
   - Switch back to **No throttling**, change the username to an existing `um04-prvi`, and save.
   - Expected: `Korisničko ime je već zauzeto.` beside the username, plus both remembered-outcome sentences.
9. DATABASE_BUSY (approval condition 5):
   - Open `transport-manager.db` in DB Browser for SQLite and run an `UPDATE` (for example `UPDATE AspNetUsers SET FirstName = FirstName WHERE UserName = 'um04-prvi';`) **without** Write Changes.
   - With the app running (Ctrl+F5), create a user.
   - Expected: after about 19 s, `Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.`; the dialog and its input stay.
   - In DB Browser, click **Revert Changes**, then save again. Expected: success.

Cleanup: stop the backend, back up `transport-manager.db`, and run in DB Browser (then Write Changes). Audit rows are append-only in the application; deleting these dev-database test rows is a manual cleanup of test data only.

```sql
DELETE FROM AspNetUserRoles WHERE UserId IN (SELECT Id FROM AspNetUsers WHERE UserName LIKE 'um04-%');
DELETE FROM AuditEntries WHERE EntityKey LIKE 'um04-%';
DELETE FROM AspNetUsers WHERE UserName LIKE 'um04-%';
```

### Scope check

The change stayed inside the slice. Left out on purpose:

- edit, role change, deactivate, reactivate, reset, and unlock (Slices 05–10);
- a frontend `getUser`, which has no consumer before Slice 05;
- an administrator-chosen password;
- email or phone uniqueness;
- idempotency keys;
- an audit viewer;
- `--bootstrap-admin` changes;
- moving the authentication endpoints to the exception pattern;
- adopting AutoMapper (the project has none; mapping stays manual, as in the existing service).

### Remaining issues

- The `SessionLifetimeMonitor.test.tsx` "rounded-down boundaries" tests fail intermittently on `master` too. Pre-existing and unrelated; not changed.
- `LocalCommandProcessTests.Bootstrap_command_writes_serbian_characters_as_utf8` timed out once under heavy machine load (60 s process limit). Pre-existing test; not changed.
- Real-browser and real-database behaviour (criteria 11, 13, 14, and 15) is NOT VERIFIED until the manual script runs.

### Git state

- Working branch: `claude/user-management-create-user`.
- Base: `master` at `212568a11fa29d01ab7bb157435763c2f72d243c`. HEAD: `212568a11fa29d01ab7bb157435763c2f72d243c` (no commits).
- The working tree contains only the slice changes listed above (19 modified and 21 new `git status` entries, including this record; `Services/Validation/` is one entry). No unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The manual script above remains for the user. Criteria 11 (manual step only), 13, 14, and 15 stay partly NOT VERIFIED until it is run.

## Pass 2 - 2026-11-07 - correction

### Implemented

User-management Slice 04, unchanged in behavior. This pass makes the documentation correction the user requested and repeats verification at normal machine speed. The user reported that the computer went to sleep or into power saving from about 17:15 to 19:20, which matches the slow period in Pass 1. Sleep is now disabled.

### Decisions

None new. The user asked for `docs/DESIGN.md` line 60 to include `UnauthorizedException`, so that it matches the code and `AGENTS.md` §11.

### Changed files

- `docs/DESIGN.md` line 60: adds `UnauthorizedException` to the list of user-management exceptions. The line says each exception carries "a stable code and a Serbian message", which is not true for `UnauthorizedException`, so the entry also states that it and a `ForbiddenException` created without a code produce an empty body, like the policies' own `401` and `403`. That sentence describes existing code; it is not a new decision.
- This record: Pass 2 entry.

No code, test, or generated file changed in this pass.

### Tests added or changed

None.

### Verification performed

In the repository working tree, on the final code, after one `dotnet build TransportManager.sln` (PASS, no warnings).

- `dotnet test TransportManager.sln --no-build`, 10 runs with a TRX file per run (19:41–19:53): **PASS 10 of 10**, 456 of 456 each, 1 m 1 s to 1 m 39 s per run. No failures.
  - `LocalCommandProcessTests.Bootstrap_command_writes_serbian_characters_as_utf8` passed in every run, in 2.6 s to 6.5 s. In Pass 1 run 1 it was stopped at its 60 s process limit during the slow period.
- `npx vitest run`, 10 runs: **PASS 10 of 10**, 226 of 226 each, 19.7 s to 30.5 s per run. No failures.
  - The `SessionLifetimeMonitor.test.tsx` "rounded-down boundaries" tests passed in every run.
- The master-copy rerun was not needed. The user asked for it only if a `SessionLifetimeMonitor` or `LocalCommandProcessTests` test still failed at normal speed, and none did.
- Not repeated in this pass: lint, format, `npm run build`, API generation, and the mutation runs. No code changed since Pass 1, where all of them passed.

Corrected assessment of Pass 1: the `SessionLifetimeMonitor` failures, including the 5 failures on the untouched master copy, and the `LocalCommandProcessTests` timeout all happened during the slow period. They are timing failures under heavy machine load, not defects that reproduce at normal speed. The Pass 1 statement that the `SessionLifetimeMonitor` failures were "pre-existing" means only that master failed the same way under the same load.

### Acceptance criteria status

Unchanged from Pass 1, and supported by the clean repeated runs: criteria 1–10 and 12 **PASS**. Criterion 11 **PASS** for the automated test, with its manual step **NOT VERIFIED**. Criteria 13–15 **PASS in jsdom**, with their real-browser parts **NOT VERIFIED** until the Pass 1 manual script runs.

### Scope check

Inside the slice. The only change is a design-record correction the user requested.

### Remaining issues

- The Pass 1 manual test script has not been run.
- The earlier `SessionLifetimeMonitor` and `LocalCommandProcessTests` failures did not reproduce at normal speed. No known open test failure remains.

### Git state

- Branch: `claude/user-management-create-user`.
- Base: `master` at `212568a11fa29d01ab7bb157435763c2f72d243c`. HEAD: `212568a11fa29d01ab7bb157435763c2f72d243c`.
- The working tree contains only the slice changes from Pass 1, the `docs/DESIGN.md` line 60 update, and this entry.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The manual script from Pass 1 remains for the user.

## Pass 3 - 2026-11-09 - correction

### Implemented

User-management Slice 04, unchanged in behavior. This pass handles the user's manual test report for step 3 of the Pass 1 script.

Reported:
- Escape and an outside click left the one-time dialog open, and the page behind did not react. This is the expected behavior.
- Browser Back went to `/` and the dialog disappeared. Forward returned to `/korisnici` with the dialog and the same password.

Cause: Back left the document. It was not an in-app navigation, and no application code closed the dialog.
- When `/korisnici` is opened by a typed URL or a reload, it is a new document, so Back to `/` leaves the single-page application.
- The browser asks through the existing `beforeunload` warning. If the administrator leaves, the dialog is gone with the document.
- Forward then showed the same password because the browser restored the left document from its back/forward cache. Automated browsers usually turn that cache off.

There is no code defect. In-app Back keeps the dialog open, as designed.

Reproduction in a real browser (see Verification) gave these results:
- **Korisnici link**, Chrome and Edge: Back stays in the same document. The URL changes to `/`, the home page renders underneath, and the dialog stays open with the same password. Forward does the same.
- **Typed URL**, Chrome and Edge: Back starts a cross-document navigation, and the browser shows its `beforeunload` "Leave site?" prompt.
  - **Leave**: the home page loads as a new document, without the dialog.
  - **Stay** (Chrome): the page stays on `/korisnici` in the same document, with the dialog and the same password.

Afterwards the user repeated step 3 with the Korisnici link: Back changed the URL to `https://localhost:7155/`, no warning appeared, and the dialog stayed open and visible. The user concluded that the earlier run most likely had a reload before Back.

jsdom cannot show the reported behavior because it has no separate documents, no page unload, and no back/forward cache. No failing test was added. The existing test "survives in-app navigation, including Back, while the page underneath changes" in `TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx` covers the in-app path. The real browser confirmed that path.

### Decisions

- **Question:** what should the app do when Back leaves the document while the one-time dialog is open?
- **Alternatives offered:**
  - (a) No code change. The existing `beforeunload` warning covers it; correct manual step 3 and add a typed-URL step.
  - (b) Clear the password when the page enters the back/forward cache, so Forward after Leave never shows it again.
- **Recommended:** (a).
- **User's choice:** (a). The user also asked that `docs/DESIGN.md` state that the leave-page warning also covers leaving the document.
- **Recorded in:** `docs/DESIGN.md`, "User-management page", as a sub-item under the `beforeunload` bullet, marked "Confirmed by the user on 2026-11-09".

### Changed files

- `docs/DESIGN.md`: one sub-item under "While the dialog is open, a `beforeunload` warning covers reload and tab close." It states that the warning also covers every other navigation that leaves the document. Staying keeps the dialog; leaving closes it; the browser may bring it back on Forward from its back/forward cache. This is a confirmed design-record update.
- This record: Pass 3 entry.

No code, test, or generated file changed.

### Tests added or changed

None. jsdom cannot model a cross-document history traversal (see Implemented), and the in-app path already has its test.

### Verification performed

Reproduction ran outside the repository working tree:
- **Backend:** built with `dotnet build TransportManager-be/TransportManager.Api -o <scratchpad>/be` (PASS, 0 warnings). It ran on `https://localhost:7155` with `ConnectionStrings__DefaultConnection` pointing to a scratch SQLite file. Start-up migrated the database and seeded the three roles.
- **Scratch administrator** (`repro-admin`): inserted directly into the scratch database with an ASP.NET Identity v3 password hash. `--bootstrap-admin` reads the password with `Console.ReadKey`, which cannot be fed through redirected input.
- **Frontend:** the user's running Vite dev server on 5173 proxied to the scratch backend.
- **Browsers:** `playwright-core@1.55.0`, installed only in a scratchpad folder, drove the installed Chrome and Edge in headed mode. Each document got a random id from an init script, so a cross-document navigation was visible.

| Run | Back | Forward | Result |
|---|---|---|---|
| Chrome, link | same document, `/`, dialog open, same password | same document, `/korisnici`, dialog open | PASS |
| Edge, link | same document, `/`, dialog open, same password | same document, dialog open | PASS |
| Chrome, typed URL, Leave | `beforeunload` prompt; new document `/`, no dialog | new document `/korisnici`, no dialog (no bfcache under automation) | Reproduces the report |
| Chrome, typed URL, Stay | `beforeunload` prompt; still `/korisnici`, same document, dialog and same password | — | Expected |
| Edge, typed URL, Leave | `beforeunload` prompt; new document `/`, no dialog | new document, no dialog | Reproduces the report |

User's own rerun of step 3 through the Korisnici link: PASS.

Artifacts and cleanup:
- The scratch backend log and its `Logs/log-20261109.txt` were searched in full for the four temporary passwords printed by the Chrome and Edge link runs and the two Chrome typed-URL runs: 0 matches. The Edge typed-URL run's password was not included in the search.
- The scratch database, build output, and logs were then deleted.
- What remains:
  - the `playwright-core` folder and the reproduction script in the session scratchpad;
  - possibly a Data Protection key added by the scratch backend under `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys`;
  - `dotnet build -o` also refreshed the ignored `obj/` folder of the API project.
- The user's dev database was not touched by the reproduction. The user's own rerun added `um04-back`, which the Pass 1 cleanup SQL removes.

Not repeated: the builds, backend and frontend tests, lint, format, API generation, and mutation runs. No code changed since Pass 1 and the Pass 2 repeated runs.

### Corrected manual test script (replaces Pass 1 step 3; other steps unchanged)

3. On the home page, click **Korisnici** (do not type the URL or reload). Create `um04-prvi` with role Operater.
   - Expected: the **Privremena lozinka** dialog shows `um04-prvi` and a 12-character password without `0 O 1 l I`.
   - Click outside the dialog and press Escape. Expected: it stays open.
   - Try clicking the page behind it. Expected: nothing reacts.
   - Press the browser Back button. Expected: no leave-page warning; the address bar shows `/`; the dialog stays open with the same username and password.
   - Press Forward. Expected: the address bar shows `/korisnici`; the dialog is still open.
   - Keep the dialog open for step 4.

3a. Leaving the document (after step 4 closed the first dialog):
   - Reload `/korisnici` with F5, or type `https://localhost:5173/korisnici` into the address bar. Create `um04-reload`.
   - Press Back. Expected: the browser's leave-page warning.
   - Choose to stay. Expected: still on `/korisnici`, with the dialog open and the same password.
   - Press Back again and choose to leave. Expected: the home page loads and the dialog is gone. This is the confirmed behavior (DESIGN, "User-management page").
   - Press Forward. Expected: `/korisnici`. The browser may restore the dialog from its back/forward cache, or load the page without it. Both are acceptable.
   - If the dialog is shown, close it with **Lozinka je kopirana, zatvori**.

The Pass 1 cleanup SQL also removes `um04-reload` and `um04-back`.

### Acceptance criteria status

1. `GET /api/users/{id}`: **PASS** (Pass 1 automated tests).
2. Valid create returns `201`, `{ user, temporaryPassword }`, and `Location`: **PASS** (Pass 1).
3. Created account state and normalization: **PASS** (Pass 1).
4. Temporary password rules and restricted sign-in: **PASS** (Pass 1; manual step 6 passed for the user).
5. Password not in logs, audit, or record string: **PASS** (Pass 1).
6. Validation `400`: **PASS** (Pass 1; manual step 2 passed).
7. `USERNAME_TAKEN`, including case and the race: **PASS** (Pass 1).
8. Active-account limit: **PASS** (Pass 1).
9. Acting-administrator `401`/`403`: **PASS** (Pass 1).
10. Anti-forgery `400`: **PASS** (Pass 1).
11. `DATABASE_BUSY` `503`: **PASS** (Pass 1 automated; manual step 9 passed for the user).
12. Audit entry in the same transaction: **PASS** (Pass 1).
13. One-time dialog: **PASS**.
    - The automated tests passed.
    - The user's manual run passed: the steps 1–9 report, which includes `beforeunload` (step 4) and no password in storage or the URL (step 5), and the corrected step 3 through the Korisnici link.
    - Corrected step 3a is **NOT VERIFIED** by the user. It is reproduced above with automated Chrome and Edge.
14. Create disabled at six active accounts: **PASS** (Pass 1; manual step 7 passed).
15. Frontend `DATABASE_BUSY` and unknown outcome: **PASS** (Pass 1; manual steps 8 and 9 passed).

### Scope check

Inside the slice. The only changes are a confirmed design-record note and this record. No code was changed, and the "clear on leave" alternative was not implemented.

### Remaining issues

- Manual step 3a has not been run by the user.
- The slice needs a new review-slice after this pass.

### Git state

- Branch: `claude/user-management-create-user`.
- Base: `master` at `212568a11fa29d01ab7bb157435763c2f72d243c`. HEAD: `212568a11fa29d01ab7bb157435763c2f72d243c`.
- The working tree contains only the slice changes from Passes 1 and 2, the `docs/DESIGN.md` note from this pass, and this entry. There are 40 `git status` entries; the count is unchanged because both files were already modified.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. Manual step 3a remains for the user.
