# Implementation record: User-management Slice 05 — Edit a user's profile

## Pass 1 - 2026-11-10 - initial

The repository's `implement-slice` skill was followed. The session started in `TransportManager-fe/`, not the repository root; the root `CLAUDE.md` (→ `AGENTS.md`) and the skill loaded and were read in full. The preview was approved in this session after three revisions (scope addition, its revised design, and the approval conditions below).

### Implemented

User-management Slice 05, "Edit a user's profile":

- **Backend:** `PUT /api/users/{id}/profile` with anti-forgery, the same field validation as create plus a required `concurrencyStamp`, and one transaction in the busy retry policy. Checks run in the DESIGN order: acting administrator (`401`/empty `403`), target exists (`404 USER_NOT_FOUND`), stale stamp (`409 USER_VERSION_CONFLICT`), deactivated account (`400 ACCOUNT_INACTIVE`, edit message).
  - The sent stamp is compared explicitly. As a backstop, Identity's concurrency token turns a write that slips in after the check into the same `409`.
  - Values are trimmed and normalized; a blank email or phone is stored as null.
  - The same values with a current stamp are a no-op: `200`, no write, no audit entry, unchanged stamp.
  - A change adds one `UserProfileUpdated` audit entry with only the changed fields, in the same transaction.
  - No session ends: properties are set directly, never through `SetEmailAsync`/`SetPhoneNumberAsync`.
  - An administrator can edit their own profile.
- **Frontend:**
  - A `Radnje` column with `Izmeni podatke` on `/korisnici`. For a deactivated account it is disabled, not hidden, with the explanation `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.`
  - The `Izmena podataka korisnika` dialog reads the account fresh on every open (`fetchQuery`, `staleTime: 0`) and shows the username as text.
  - It uses the shared Slice 04 write-failure handling, including the remembered-outcome hint on `USER_VERSION_CONFLICT`.
  - After a `409` it shows the message and reloads the account, replacing the typed values with the reloaded values and stamp, even when the account is not in the current list page or filter.
  - On success it updates the row in every cached list page and the detail cache from the response, without a refetch.
- **Approved scope addition and fix of a Slice 04 defect:** the shared `Dialog` keeps focus inside, makes only the page underneath inert, and leaves the session UI usable above dialogs (details below).

#### Fix of Slice 04 defect (session UI blocked or overlaid by dialogs)

Found during the preview by reading the code, then confirmed red first by tests on the unchanged code:

- `TemporaryPasswordProvider` made `.app-content` inert and `aria-hidden`. That element wrapped the routes and with them `SessionLifetimeMonitor`, so while the one-time password dialog was open, the session warnings, `Nastavi sesiju`, and the session-check screen were inert and hidden.
- The password dialog was rendered outside `.session-content`, so the session check did not hide it.
- `.dialog-backdrop` (z-index 30) covered `.session-warning`/`.connection-notice` (10) and was drawn above `.session-check` (20). This affected every dialog, including create.

Red-first run (`src/components/DialogSessionInteraction.test.tsx` before any change to `Dialog.tsx`, `SessionLifetimeMonitor.tsx`, or `TemporaryPasswordContext.tsx`): **3 failed, 3 passed**.

- Failed, all for the temporary-password dialog:
  - "keeps the idle warning visible and Nastavi sesiju operable while the dialog is open": `TestingLibraryElementError: Unable to find role="alertdialog" and name "Sesija uskoro ističe zbog neaktivnosti"`.
  - "keeps the absolute warning visible while the dialog is open": `Unable to find role="alertdialog" and name "Sesija uskoro ističe"`.
  - "hides the open dialog with the content behind the session check": `Unable to find role="alertdialog" and name "Provera sesije"`.
- The DOM dump confirmed the cause: the warning was rendered, but inside `<div aria-hidden="true" class="app-content" inert="">`.
- Passed: the three create-dialog cases. The create dialog's defect is the CSS stacking only, which jsdom does not model; it is covered by the manual steps below (`NOT VERIFIED` until run).

### Decisions

Material decisions resolved before the preview. The user chose the recommended option each time; all are recorded in `docs/DESIGN.md` with "(Confirmed by the user on 2026-11-10, user-management Slice 05.)".

1. **Username in the body.**
   - Alternatives: ignore it, the framework default (recommended); or reject it with `400`.
   - User chose: ignore.
2. **Missing or blank `concurrencyStamp`.**
   - Alternatives: a `400` field error `Verzija naloga je obavezna.` (recommended); or treat it as `409`.
   - User chose: the `400` field error.
3. **Typed values after a `409`.**
   - Alternatives: replace them with the reloaded values (recommended); or keep them and swap only the stamp.
   - User chose: replace them.
4. **Audit operation name.**
   - Alternatives: `UserProfileUpdated` (recommended); or `UserUpdated`.
   - User chose: `UserProfileUpdated`. `Changes` lists only the changed fields, each as `{ Old, New }`.
5. **Approved scope addition.** Focus containment in the shared `Dialog` for the create and edit dialogs, from Slice 04 Review 1. The user then extended it into requirements R1–R5, all recorded in DESIGN under "User-management page" as dialog rules for every user-management dialog:
   - **R1:** the Tab cycle and an inert page behind the dialog.
   - **R2:** the session UI stays visible and operable above dialogs.
   - **R3:** the session check hides open dialogs.
   - **R4:** a visible session warning's controls join the Tab cycle (the user chose this over a strict dialog-only trap or moving focus to the warning).
   - **R5:** with the user's condition: when the warning closes while it has focus, focus returns to the dialog control that last had it.
6. **Approval conditions.**
   - Red first, and the fix reported as a Slice 04 defect.
   - No dialog key handling while the session check hides the content, with tests and a mutation.
   - R1–R5 recorded in DESIGN.

Proposals approved with the preview: the Serbian UI wording (`Izmena podataka korisnika`, `Izmeni podatke`, `Radnje`, `Učitavanje podataka korisnika...`, `Podaci korisnika trenutno nisu dostupni.`, `Podaci korisnika nisu sačuvani. Pokušajte ponovo.`).

Implementation detail that differs from the preview text, with no change in behavior: the preview said `SessionLifetimeMonitor` would wrap its output in the layer provider. The provider is instead in `App.tsx`, above `TemporaryPasswordProvider`, because that provider sits above the routes and could not consume a context provided inside the monitor. The monitor renders the underlay, the dialog host, and the warning companion refs, exactly as previewed.

### Changed files

Backend (`TransportManager-be/TransportManager.Api/`):

- `Controllers/UsersController.cs`: `PUT {id}/profile` with `[ValidateAntiForgeryToken]` and response types 200/400/401/403/404/409/503.
- `Services/Dtos/Users/UpdateUserProfileRequestDto.cs` (new): first name, last name, email, and phone with the create attributes, plus a required `ConcurrencyStamp`. No username.
- `Services/Validation/UserFieldRules.cs`: adds `UserFieldMessages.ConcurrencyStamp`.
- `Domain/AuditEntry.cs`: adds `AuditOperations.UserProfileUpdated`.
- `Services/IServices/IUserManagementService.cs`: adds `UpdateUserProfileAsync`.
- `Services/UserManagementService.cs`: `UpdateUserProfileAsync` and `UpdateProfileOnceAsync`, which hold the check order, the explicit stamp comparison, the no-op, direct property updates plus `UpdateAsync` (with `ConcurrencyFailure` → `409`), the audit entry, and building the DTO before commit. Also adds the `UserVersionConflict()` helper and the `UserProfile` record.

Frontend (`TransportManager-fe/src/`):

- `api/generated/api-schema.d.ts`: **generated** by `npm run generate:api` (one operation, one schema).
- `api/users.ts`: `UpdateUserProfileRequest`, `getUser`, and `updateUserProfile` (anti-forgery then `X-CSRF-TOKEN`).
- `utils/userForm.ts` (new): the shared first- and last-name messages and `notBlank`. `components/CreateUserDialog.tsx` now imports them, with no behavior change.
- `components/EditUserProfileDialog.tsx` (new): the edit dialog.
- `pages/UsersPage.tsx`: the `Radnje` column, the row action with its disabled explanation, and the dialog.
- `components/DialogLayerDefinition.ts`, `components/DialogLayer.tsx` (new):
  - the layer context;
  - `DialogLayerProvider`, which tracks open dialogs and the stack, restores focus to the opener after `inert` is lifted, and handles the session-warning companions with their focus restore;
  - `DialogUnderlay`: the page wrapper, inert while a dialog is open, and the portal host.
- `components/Dialog.tsx`:
  - portals into the layer host, falling back to inline rendering;
  - registers itself with the layer;
  - one document `keydown` handler for the Tab cycle (dialog controls plus companions) and for Escape, which does nothing when the dialog has an `inert` ancestor or is not on top;
  - records the last focused control;
  - adds `tabIndex={-1}` on the section.
- `components/SessionLifetimeMonitor.tsx`: renders `<DialogUnderlay>` inside `.session-content`, and adds `ref={warningRef}` (the companion ref) on both warning sections.
- `App.tsx`: wraps everything in `DialogLayerProvider`.
- `context/TemporaryPasswordContext.tsx`: removes the `.app-content` inert wrapper; the dialog now renders into the layer.
- `styles/main.scss`:
  - `.app-content` is replaced by `.dialog-underlay`/`.dialog-layer` (`display: contents`);
  - `.session-warning`/`.connection-notice` go from z-index 10 to 40;
  - `.session-check` goes from 20 to 50.

Documentation:

- `docs/DESIGN.md` (design-record update): decisions 1–4, and R1–R5 plus the session-check key rule.
- `docs/features/user-management/slices/05-edit-user-profile.implementation.md`: this record.

### Tests added or changed

Backend (`Tests/TransportManager.Api.Tests/`):

- `Controllers/UserProfileEditTests.cs` (new, 37 cases), HTTP integration:
  - `200` with the updated user, a new stamp, and stored normalized values (trim, phone collapse, `NormalizedEmail`);
  - blank email/phone stored as null, three variants;
  - a `username`/`userName` in the body is ignored and the username is unchanged;
  - a stale stamp from the user's own failed sign-in, sign-out, and password change gives `409` and writes nothing;
  - only the stored stamp changed between GET and PUT gives `409`;
  - a stale request with the same values gives `409`, not a no-op;
  - an unknown id gives `404`;
  - a deactivated account gives `400 ACCOUNT_INACTIVE` with a current stamp and `409` with a stale one (order);
  - the administrator edits their own profile and keeps the session;
  - no-ops (whitespace-only differences; blank vs null) give `200` with the same stamp, no audit entry, and no log line;
  - one audit entry with exactly the changed field, its `Old`/`New`, and the actor fields;
  - all four fields with `null ↔ value`, and no stamps in `Changes`;
  - the edited user's existing session still works (`/api/auth/session`, `/api/application/access`) and their security stamp is unchanged;
  - all field errors at once with camelCase keys and messages, including `concurrencyStamp`;
  - missing fields show only their required message;
  - exact boundaries: names 100/101, email 256/257, phone 32/33 after normalization;
  - anti-forgery missing or invalid gives `400`;
  - policy `401`/`403` with an empty body;
  - a deactivated or stamp-changed acting administrator gives `401`, a demoted one an empty `403`;
  - a held write lock gives `503 DATABASE_BUSY` with the retry-budget log and nothing written;
  - `no-store` on the responses.
- `Services/UserProfileEditServiceTests.cs` (new, 10 cases):
  - a fresh administrator edits;
  - stale actor claims give `401` (missing, deactivated, stamp changed, no stamp claim) or an empty `403` (demoted, second role, pending password change);
  - a stamp change injected on the service's own transaction just before the `UPDATE` gives `409` (the `ConcurrencyFailure` backstop);
  - a failed audit insert rolls the profile change back.

Frontend (`TransportManager-fe/src/`):

- `components/EditUserProfileDialog.test.tsx` (new, 20 cases):
  - a fresh GET on every open, even with cached data, and the save sends the newest stamp;
  - the loading text, then the loaded values, with the username as text;
  - the PUT body without a username, plus the header;
  - success updates the row and the detail cache without a list GET or invalidation, and the cached row has no stamp;
  - field errors beside their fields, and an unshown key as the generic error;
  - the client-side not-blank check sends nothing;
  - `409`: message, reload, reloaded values, the row updated, and the next save with the new stamp;
  - `409` reload when the account is not in the cached list;
  - the remembered hint after a network error then `409`, and no hint without one;
  - `ACCOUNT_INACTIVE` as a form error;
  - `DATABASE_BUSY` keeps the input and saves again only by hand;
  - five unknown outcomes mark the list and detail stale and resend nothing;
  - no close while a save is in flight;
  - Escape closes otherwise;
  - a load failure with retry.
- `components/Dialog.test.tsx` (new, 7 cases):
  - first-control focus;
  - Tab and Shift+Tab wrap;
  - disabled controls are skipped;
  - Tab from `body` goes to the first control;
  - the underlay is inert and `aria-hidden` only while open;
  - focus returns to the opener;
  - with stacked dialogs, only the top one traps and handles Escape, the page stays inert until both close, and focus goes back to the second dialog's opener.
- `components/DialogSessionInteraction.test.tsx` (new, 21 cases: 7 for each of the create, edit, and temporary-password dialogs, all driving the full app with the Slice 06 fake clock):
  - R2 idle warning: found by role, no inert or `aria-hidden` ancestor, the click renews, and the dialog stays open;
  - R2 absolute warning;
  - R3: the dialog is not found by role, its element is inside `.session-content[inert][aria-hidden]`, and `Pokušaj ponovo` is not inert;
  - R4: the cycle without and with the warning, both directions, and the warning appearing does not take focus;
  - R5: focus returns to the last control after Enter on `Nastavi sesiju`, and to the field after a click;
  - condition 2: during the session check, Tab and Shift+Tab keydowns are not prevented and focus stays on `Pokušaj ponovo`; Escape does not close the dialog; after the retry succeeds, the dialog is back with its input and Escape or Tab works again.
  - The `describe` uses `{ timeout: 20_000 }`, as in `CreateUserDialog.test.tsx` (see Verification).
- `pages/UsersPage.test.tsx`:
  - **pre-existing test changed:** "shows every column…" now expects the `Radnje` column and the `Izmeni podatke` cell in each row. It still asserts every other column and cell as before.
  - New block "edit action on the user list": enabled for active accounts, including the administrator's own, without a description; disabled, not hidden, with the accessible explanation for a deactivated account, and a click opens nothing.
- `context/TemporaryPasswordContext.test.tsx`: **pre-existing test changed:** "makes the page underneath inert while it is open" now targets `.dialog-underlay` instead of the removed `.app-content`. It still asserts that the page underneath is inert, does not contain the dialog, and is not inert after close.

### Verification performed

All in the repository working tree on branch `claude/user-management-edit-user-profile`, after the last code change, unless stated otherwise.

| Check | Result |
|---|---|
| Red-first `npx vitest run src/components/DialogSessionInteraction.test.tsx` on the unchanged Slice 04 code | FAIL as intended: 3 failed (password dialog), 3 passed (create) |
| `dotnet format TransportManager.sln --verify-no-changes` | PASS (after `dotnet format --include` fixed LF line endings in the three new C# files) |
| `dotnet build TransportManager.sln` | PASS, 0 warnings, 0 errors |
| `dotnet test TransportManager.sln` | PASS, 503/503 |
| `npm run generate:api` | PASS; regenerating on the final backend left the committed file's SHA-256 unchanged (`2f7c37d0…`) |
| `npm run lint` | PASS |
| `npx tsc -b` | PASS |
| `npm run build` (includes `check:api`) | PASS |
| Full frontend suite, 10 repeated runs on one build, JUnit per run | PASS, 10/10 runs, 276/276 tests each, 0 failures |
| Manual real-browser script below | NOT RUN (for the user) |

Mutation evidence. Each mutation was applied by a script, the targeted tests were run, and the file was restored and checked by SHA-256. Every run executed tests and failed on the targeted test:

| # | Mutation | Caught by |
|---|---|---|
| B1 | compare the loaded stamp with itself instead of the sent one | 6 tests: own failed sign-in/sign-out/password change, stored-stamp change, stale same values, inactive + stale |
| B2 | `SetEmailAsync` instead of setting `Email` (rotates the security stamp) | the edited user's session stays valid; own-profile edit keeps the session |
| B3 | inactive check before the stamp check | inactive + stale → 409 first; inactive with current stamp |
| B4 | no no-op short-circuit | both no-op tests |
| B5 | skip the acting-administrator re-check | 6 service tests, plus the HTTP deactivated-administrator test |
| B6 | no `ConcurrencyFailure` → `409` mapping | the injected stamp-change service test |
| M-F1 | no Tab handling | 10 tests (Dialog wrap, the R4/R5 keyboard cases, the session-check retry case) |
| M-F2 | underlay never inert | Dialog inert and stacked tests; the TemporaryPassword inert test |
| M-F3 | idle warning inert while a dialog is open | R2 idle test for all three dialogs |
| M-F4 | keep the old `.app-content` inert in `TemporaryPasswordProvider` | 7 password-dialog tests (R2, R3, R4, R5, condition 2) |
| M-F5 | portal dialogs into `document.body` | R3 and condition 2 for all three dialogs |
| M-F6 | warning not in the Tab cycle | R4 and R5-keyboard for all three dialogs |
| M-F7 | no focus restore when the warning closes | both R5 tests for all three dialogs |
| M-F8 | no `inert`-ancestor guard | condition-2 test for all three dialogs (the Tab assertion) |
| M-F8b | guard removed for Escape only | condition-2 test for create and edit (the Escape assertion); the password dialog has no Escape, so its case passing is expected |
| M-F9 | skip the reload after `409` | both 409-reload tests |
| M-F10 | invalidate the list instead of updating rows | "updates the row … without reading the list again" |
| M-F11 | cached detail on open (`staleTime: Infinity`) | fresh-read test and both 409-reload tests |

Repeated runs, including the failures and how they were attributed:

- **First 10 runs: 5 had failures.** The laptop was on battery (`BatteryStatus 1`, Balanced plan); suite totals were 185–289 s. Every failure was a 5 s test timeout except one 1 s `findByRole` miss in `App.test` "redirects an unauthenticated private route to login" in run 8, the slowest run (289 s). All messages were captured from the JUnit files.
  - The new "create dialog > keeps the idle warning…" test failed in 5 runs (5.2–8.0 s). It took 2.1–5.0 s even in passing runs, while the same check for the edit and password dialogs took about 1 s: it is the file's first test and pays for the first render. The file lacked the `{ timeout: 20_000 }` that sibling app-level files use. **This was a defect in the new test, now fixed.**
  - Pre-existing tests failed only under load: `UsersPage` "requests the list with each changed control" (normally 3.6–4.2 s, failed at 5.0–5.1 s in runs 4 and 6), and in run 8 alone also `SessionLifetimeMonitor`, `SessionLoss`, `PasswordChangePage`, `UsersPage` "shows every column", and two more create-dialog cases.
- **Control without the suite (still on battery):** five alternating runs of `UsersPage.test.tsx` on base `bb763b0` (an extracted copy in the session scratchpad with a `node_modules` junction) and on the branch. That test took 1.02–1.21 s on base and 0.96–1.15 s on the branch, so the slice does not slow it.
- **After the user switched to AC (`BatteryStatus 2`):** the full suite was run 3 times on base and 3 times on the branch, alternating. Both had 0 failures. Suite totals were 41–56 s on base and 58–104 s on the branch, which adds 50 tests and about 21 s of test time, mainly the two new app-level files. The earlier failing tests took about 1 s each in both.
  - Conclusion: the original failures came from battery throttling, plus the fixed timeout defect. The extra parallel load from the new files makes pre-existing files 20–45% slower in the full suite, but per-test time in isolation is unchanged.
- **Final 10 runs on AC, after the fix:** 0 failures (above).

Where verification ran, and the artifacts it created or overwrote:

- The working tree.
- Ignored outputs: `bin/`, `obj/`, `openapi/` (rebuilt), and `wwwroot/` (frontend build output, overwritten).
- Test databases and web roots under `%TEMP%`: deleted by the factories. A check after all runs found no `transport-manager-*` entries.
- The dev database `transport-manager.db` was not changed. The manual-script SQL was checked on a copy inside a transaction that was rolled back, and the copy was deleted.
- In the session scratchpad: the mutation, failure, and duration scripts, JUnit results, and the red-first output. The base copy was removed afterwards; its junction was deleted first, and `node_modules` was confirmed intact.

### Acceptance criteria status

1. Valid edit with the current stamp: `200` with the updated user and a new stamp; trimmed and normalized values; blank email/phone stored as null. **PASS**: integration tests "Valid_edit…" and "Blank_email_and_phone…".
2. The request does not accept a username, and the username never changes. **PASS**: "A_username_in_the_body_is_ignored…"; the generated schema has no `username`.
3. Stale stamp → `409`, nothing written, including after the user's own failed sign-in, sign-out, or password change. **PASS**: the theory with three cases and the stored-stamp test; mutation B1.
4. Unknown id → `404 USER_NOT_FOUND`; deactivated account → `400 ACCOUNT_INACTIVE` with the edit message. **PASS**: the 404 and inactive tests; order mutation B3.
5. An administrator can edit their own profile. **PASS**: "An_administrator_can_edit_their_own_profile…".
6. Unchanged values → `200`, nothing written, no audit entry. **PASS**: both no-op tests; mutation B4.
7. Exactly one audit entry with only the changed fields, in the same transaction; none on rejection. **PASS**: the audit tests, the rollback service test, and "nothing written" in every rejection test.
8. The edited user's sessions remain valid. **PASS**: "The_edited_users_existing_session_stays_valid"; mutation B2.
9. Field errors, anti-forgery, acting-administrator `401`/`403`, and `503 DATABASE_BUSY` as in Slice 04. **PASS**: the field/boundary, anti-forgery, policy, actor, and busy tests; mutation B5.
10. The dialog loads a fresh stamp on open, reloads after `409`, updates the row from the response, and is disabled with an explanation for a deactivated account. **PASS** (automated): `EditUserProfileDialog.test.tsx`, `UsersPage.test.tsx`; mutations M-F9–M-F11. The real-browser behavior is **NOT VERIFIED** until manual steps 1–6.

Scope addition and Slice 04 fix (not slice acceptance criteria):

- R1–R5 and condition 2: **PASS** (automated; mutations M-F1–M-F8b).
- Real stacking, real `inert` focus blocking, and the create dialog's z-index fix: **NOT VERIFIED** until manual steps 7–11.

### Scope check

The change stayed inside the approved slice plus the approved scope addition and approval conditions. Deliberately left out:

- role change (Slice 06);
- the deactivate, reactivate, reset, and unlock actions and their buttons (Slices 07–10);
- username change;
- email or phone uniqueness;
- an audit viewer.

Approved deviation: the layer provider sits in `App.tsx` instead of inside the monitor (see Decisions); the behavior is as previewed.

### Remaining issues

- The manual script below has not been run. The real-browser parts of AC 10, R1–R5, and the CSS stacking fix stay **NOT VERIFIED** until you report the results.
- The full frontend suite takes about 60–100 s on AC (base: 41–56 s). This is not a defect, but app-level test files near the 5 s default timeout can be pushed over under heavy load or throttling. The new files use 20 s, like their siblings.
- The `Dialog` portal falls back to inline rendering when no layer host exists. No current authenticated screen lacks a host, and the one-time password is cleared whenever the session leaves `authenticated`.

### Manual test script

Preconditions:

- A bootstrapped administrator (`--bootstrap-admin`).
- Run the backend without a debugger, from the repository root: `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session` (idle 3 min, absolute 8 min, warning lead 1 min).
- Run `npm run dev` in `TransportManager-fe/`, and open `https://localhost:5173` in Chrome.
- Accounts created here start with `um05-` so the cleanup can find them.

1. Sign in as the administrator, then click `Korisnici`. On **Korisnici**, click `Novi korisnik`, create `um05-prvi` (Ime `Ana`, Prezime `Anić`, role Operater), and close **Privremena lozinka** with its close button. Create `um05-neaktivan` the same way.
   - Expected: both rows show `Izmeni podatke` in the **Radnje** column.
2. No UI can deactivate an account yet. Close the browser's other tabs of the app, stop the backend (Ctrl+C), open `TransportManager-be/TransportManager.Api/transport-manager.db` in DB Browser for SQLite, run `UPDATE AspNetUsers SET IsActive = 0 WHERE UserName = 'um05-neaktivan';`, click **Write Changes**, close DB Browser, and start the backend again with the same command. If DB Browser is left open with unwritten changes, the backend's writes later get `503 DATABASE_BUSY`.
   - Reload `/korisnici` (F5), sign in again if asked, and set Status to `Neaktivni`.
   - Expected: on the `um05-neaktivan` row, `Izmeni podatke` is greyed out (disabled, not hidden), with `Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.` beneath it; clicking it does nothing.
3. Set Status back to `Aktivni`. Open DevTools → Network, and click `Izmeni podatke` on `um05-prvi`.
   - Expected: **Izmena podataka korisnika** shows `Učitavanje podataka korisnika...` briefly, then the fields; Network shows `GET /api/users/{id}`.
   - Close with `Otkaži` and open it again. Expected: a second `GET /api/users/{id}`.
4. Change `Prezime` to `  Novaković  ` and clear `Broj telefona`, then click `Sačuvaj`.
   - Expected: the dialog closes; the row shows `Ana Novaković` without a reload. Network shows one `PUT …/profile` with status 200, and no `GET /api/users?…` after it.
5. On **Korisnici**, open `Izmeni podatke` on `um05-prvi` and leave it open. In a private window, open `https://localhost:5173` and sign in as `um05-prvi` with a wrong password (`Pogresna1!`); the failed sign-in changes the account's version. Close the private window. Back in the dialog, type `Promena` in `Ime` and click `Sačuvaj`.
   - Expected: `Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.`, a new `GET /api/users/{id}`, and `Ime` shows `Ana` again (the typed value is replaced).
   - Type `Ana2` in `Ime` and save. Expected: 200, and the dialog closes.
6. Open `Izmeni podatke` on your own (administrator) row, change `Ime`, save, then click any link.
   - Expected: 200, and you stay signed in.
   - Change it back the same way. This leaves two `UserProfileUpdated` audit rows for your account; audit rows are append-only and are not removed by the cleanup.
7. **Tab cycle (R1).** Open `Izmeni podatke` on `um05-prvi`. Press Tab repeatedly, then Shift+Tab repeatedly, without reloading.
   - Expected: focus moves only among the dialog's fields and buttons and wraps at both ends.
   - Click on a table row behind the dialog. Expected: nothing happens.
8. **Session warning over the edit dialog (R2, R4, R5).** With the edit dialog open, type a letter in `Ime`, then touch nothing for about 2 minutes.
   - Expected: **Sesija uskoro ističe zbog neaktivnosti** appears above the dialog backdrop, fully visible, and focus stays in the dialog.
   - Tab to `Sačuvaj`, then press Tab once more. Expected: focus on `Nastavi sesiju`.
   - Press Tab again. Expected: the dialog's first field.
   - Shift+Tab back to `Nastavi sesiju` and press Enter. Expected: the warning closes, focus is on `Sačuvaj` (the control you left from), the typed letter is still there, and Network shows `POST /api/auth/session/activity` with status 200.
9. Repeat step 8 with `Novi korisnik`: fill in `um05-drugi`, and use the mouse to click `Nastavi sesiju`.
   - Expected: the warning is clickable above the dialog, and focus returns to the field you were in.
10. **Temporary-password dialog.** Save `um05-drugi` so that **Privremena lozinka** opens. Wait about 2 minutes for the warning, then click `Nastavi sesiju`.
    - Expected: it works (Network shows the 200 activity request), and the password dialog stays open. Then close it with its close button.
11. **Session check (R3, condition 2).** Open `Izmeni podatke` on `um05-prvi` and type a letter in `Ime`. Stop the backend (Ctrl+C) and wait about 3 minutes, without interacting, past the idle deadline.
    - Expected: the **Provera sesije** screen covers the whole window, and the dialog is not visible.
    - Press Tab and Shift+Tab several times. Expected: only `Pokušaj ponovo` gets focus.
    - Press Escape. Expected: nothing changes.
    - Start the backend again with the same command, then click `Pokušaj ponovo`. Expected: the server says the session has expired (its idle period passed while the backend was down), so the sign-in screen shows the session-expired notice. The case where the server confirms the session and the dialog returns with its input is covered only by the automated condition-2 test, because it needs a renewal from another tab during the outage.

Cleanup: stop the backend, open the database in DB Browser for SQLite, run the following, click **Write Changes**, and close DB Browser.

```sql
DELETE FROM AspNetUserRoles WHERE UserId IN (SELECT Id FROM AspNetUsers WHERE UserName LIKE 'um05-%');
DELETE FROM AuditEntries WHERE EntityKey LIKE 'um05-%';
DELETE FROM AspNetUsers WHERE UserName LIKE 'um05-%';
```

### Git state

- Working branch: `claude/user-management-edit-user-profile`.
- Base: `master` at `bb763b0a858876685631536dc49f47a5f36c703a`. HEAD is the same commit (no commits made).
- The working tree contains only the reported slice changes: 17 modified files and 10 new files, plus this record. There are no unrelated changes. Ignored files of unknown origin (`.claude/settings.local.json`, `TransportManager-be/.claude/`, `docs/conversations/`) were not touched.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. The real-browser manual script is open: the user runs it and reports the results.
