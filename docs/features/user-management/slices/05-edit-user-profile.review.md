# Review record: User-management Slice 05 — Edit a user's profile

## Review 1 - 2026-11-10 - ACCEPT

- Base commit: `bb763b0a858876685631536dc49f47a5f36c703a`. HEAD reviewed: `bb763b0a858876685631536dc49f47a5f36c703a` (no commits; the slice is uncommitted in the working tree).
- Implementation-record pass reviewed: Pass 1 (2026-11-10, initial).
- Inputs: the slice, `AGENTS.md`, `docs/DESIGN.md` (base and diff), the full diff against the base plus every untracked file, the implementation record, and the user's manual-test report after Pass 1.

### Verdict

**ACCEPT.**

- No defects, authoritative violations, or material verification gaps remain.
- Backend behavior matches the slice and the DESIGN check order. All required behavior has meaningful automated tests. I reproduced the builds, the tests, lint, API generation, and 10 full frontend runs independently. Six mutations of my own were each caught.
- The user ran all 11 manual steps in Chrome, which covers the real-browser parts of AC 10 and of the dialog/session rules R1–R5.
- One part is still not verified in a real browser: the session check ending with the server confirming the session, so that the dialog comes back with its input (step 11, second branch). It is covered only by the automated condition-2 test in jsdom. This does not block acceptance, because the code path matches the confirmed rule and the test ran its mutation (M-F8). It is recorded under Tests and verification.

### Findings

**Required findings:** none.

**Completion-report finding (not an implementation defect):**

- **P3 — Manual script step 8 states the wrong expected focus.**
  - The script expects focus on `Sačuvaj` after Enter on `Nastavi sesiju`. In its own key sequence, though, Tab from `Nastavi sesiju` goes to the dialog's first field (`Ime`) before Shift+Tab goes back. So the last focused dialog control is `Ime`.
  - DESIGN (user-management page, dialog rules) says focus returns to "the dialog control that last had focus". The user observed `Ime`, which is correct.
  - The code (`Dialog.tsx` `onFocusIn` → `lastFocused`) and the automated test (which tabs directly from the last control to the warning) agree with DESIGN.
  - Correction boundary: none in code. A later record pass or a reused script should state `Ime` as the expected result.

**Open decisions:**

- **Escape while focus is on the session warning closes the open dialog.**
  - Observed: `Dialog.tsx` handles Escape on `document` for the top dialog. The guard checks only whether the dialog itself is inert, not where focus is. With focus on `Nastavi sesiju` (reachable by Tab under R4), Escape closes the edit or create dialog and discards the typed input. The warning stays.
  - Consequence: a user who presses Escape to dismiss the warning loses unsaved input. DESIGN does not define Escape while focus is on a companion.
  - Decision needed: whether Escape from a session-warning control should be ignored by the dialog. This does not block acceptance.

**Optional improvements:**

- **The edit dialog keeps initial focus on the dialog section after the account loads.**
  - At mount, only the loading text is rendered, so `Dialog` focuses the section (`tabIndex={-1}`). Focus does not move to `Ime` when the form appears, so a keyboard user presses Tab once.
  - DESIGN sets no initial-focus rule. The create dialog focuses its first field because its form is present at mount.
- **The opener can be disabled when the dialog closes.**
  - Opening or reloading the dialog updates the row from the fresh read. If the account was deactivated meanwhile, the row's `Izmeni podatke` becomes disabled.
  - On close, focus is restored to that disabled button, which cannot take focus, so focus falls to `body`. This is marginal (it needs a concurrent deactivation, which Slice 07 adds).

### Acceptance criteria

1. **Valid edit with the current stamp: `200`, updated user, new stamp; trimmed and normalized values; blank email/phone stored as null — PASS.**
   - Implementation: `UserManagementService.UpdateUserProfileAsync`/`UpdateProfileOnceAsync`. Normalization uses the same `Trim`/`TrimToNull`/`NormalizePhoneNumber` as create. `UpdateAsync` writes a new `ConcurrencyStamp` and `NormalizedEmail`.
   - Evidence: `Valid_edit_returns_200…` and the `Blank_email_and_phone_are_stored_as_null` theory (null, empty, whitespace) assert stored values. Reproduced in the 503/503 run.
2. **No username in the request; the username never changes — PASS.**
   - `UpdateUserProfileRequestDto` has no username, and the generated schema has none.
   - `A_username_in_the_body_is_ignored_and_the_username_never_changes` asserts the stored username. The DESIGN update records "ignore" as confirmed.
3. **Stale stamp → `409`, nothing written, including after the user's own failed sign-in, sign-out, or password change — PASS.**
   - The explicit ordinal comparison against the sent stamp is backed by `UpdateAsync` → `ConcurrencyFailure` → `409`.
   - The theory drives the three real HTTP actions and asserts that the stamp changed and the profile is unchanged. The stored-stamp-only test covers the read/save gap.
   - My mutation RM1 (compare the loaded stamp with itself) failed 6 tests.
4. **Unknown id → `404 USER_NOT_FOUND`; deactivated → `400 ACCOUNT_INACTIVE` with the edit message — PASS.**
   - The order is actor → exists → stamp → inactive, as in DESIGN "Checks run in this order". There is no own-account step for this action, which matches the slice.
   - Evidence: the 404 and inactive tests, plus `Deactivated_account_with_a_stale_stamp_returns_409_first` for the order.
5. **An administrator can edit their own profile — PASS.**
   - There is no own-account rejection.
   - `An_administrator_can_edit_their_own_profile_and_keeps_their_session` covers it, and manual step 6 passed.
6. **Unchanged values with the current stamp → `200`, nothing written, no audit entry — PASS.**
   - The no-op short-circuit commits the read-only transaction and returns the unchanged DTO.
   - Two tests cover it: whitespace-only differences, and blank vs null. My mutation RM3 failed both.
7. **Exactly one audit entry with only the changed fields, in the same transaction; none on rejection — PASS.**
   - The audit entry is added after `UpdateAsync` and saved inside the same transaction. `AddChange` records only differing fields as `{ Old, New }`, which matches the DESIGN update.
   - Evidence: the audit tests, the service-level rollback test for a failed audit insert, and the "nothing written" assertions in the rejection tests.
8. **The edited user's sessions remain valid — PASS.**
   - Properties are set directly, never through `SetEmailAsync`/`SetPhoneNumberAsync`. `UpdateAsync` does not rotate the security stamp.
   - `The_edited_users_existing_session_stays_valid` uses a real signed-in client and asserts that the security stamp is unchanged. My mutation RM2 (rotate the security stamp) failed this test and the own-profile test.
9. **Field errors, anti-forgery, acting-administrator `401`/`403`, `503 DATABASE_BUSY` as in Slice 04 — PASS.**
   - The same attributes, messages, and retry helper are used as for create. The controller has `[ValidateAntiForgeryToken]`.
   - Tests cover the exact boundaries, policy and actor `401`/`403`, and a held write lock → `503` with nothing written.
10. **The dialog loads a fresh stamp on open, reloads after `409`, updates the row from the response, and is disabled with an explanation for a deactivated account — PASS.**
    - Implementation: `fetchQuery` with `staleTime: 0` on open and after `409`; `setQueriesData` across every list page; the `disabled` button with `aria-describedby` and visible text.
    - Automated evidence: `EditUserProfileDialog.test.tsx` and `UsersPage.test.tsx`. My mutations RF2 (no reload after `409`) and RF3 (inactive row enabled) were caught.
    - Real-browser evidence: manual steps 1–6, reported as passed by the user.

Scope addition and Slice 04 fix (approved; not slice acceptance criteria):

- **R1–R5 and the session-check key rule — PASS.**
  - The automated tests are reproduced, and my mutation RF1 (never record the last control) failed the three R5 keyboard tests.
  - Manual steps 7–11 passed in Chrome, with the step-8 script correction above.
  - The server-confirms branch after the session check is automated only.

### Tests and verification

What the tests prove:

- Backend HTTP integration against a real temporary SQLite database. This covers every acceptance criterion, persisted state, absence of writes on rejection, audit content, session validity through a real signed-in client, and exact length boundaries.
- Service tests cover the `ConcurrencyFailure` backstop (by injecting a stamp change on the same transaction) and rollback when the audit insert fails.
- Frontend tests drive the dialog through a fake server, and the session interaction through the full app with the fake clock.

What they do not prove:

- Real CSS stacking and real `inert` behavior. The user's manual run covers these.
- The real-browser path where the session check ends with the server confirming the session (step 11, second branch): automated only.

Independently reproduced:

- The isolated copy was `git archive bb763b0` plus the 28 changed and untracked files, byte-compared with the working tree, in the session scratchpad. `node_modules` was a junction to the working tree's folder.
  - `dotnet format TransportManager.sln --verify-no-changes`: exit 0.
  - `dotnet build TransportManager.sln`: 0 warnings, 0 errors.
  - `dotnet test TransportManager.sln`: 503/503 passed.
  - `npm run generate:api`: exit 0; the generated file's hash was unchanged.
  - `npm run lint`: exit 0.
  - `npm run build` (includes `check:api`): exit 0.
  - Full frontend suite ×10: 10/10 runs passed, 276/276 tests each, 25–54 s per run, no failures.
- My own mutations: each executed tests and failed its targeted tests, and each file was restored and byte-compared.

| # | Mutation | Result |
|---|---|---|
| RM1 | stamp compared with the loaded value | 6 failed (3 own-action cases, stored-stamp, stale same values, inactive + stale) |
| RM2 | `UpdateSecurityStampAsync` before `UpdateAsync` | 2 failed (edited user's session, own-profile session) |
| RM3 | no-op short-circuit disabled | 2 failed (both no-op tests) |
| RF1 | `lastFocused` never recorded | 3 failed (R5 keyboard for create, edit, password) |
| RF2 | no reload after `409` | 2 failed (both 409-reload tests) |
| RF3 | edit button enabled for inactive rows | 1 failed (disabled-with-explanation test) |

Implementer-reported, not independently reproduced:

- The red-first run on the Slice 04 code.
- Mutations B1–B6 and M-F1–M-F11; my RM1–RM3 and RF1–RF3 overlap B1, B2, B4, M-F7 (in part), M-F9, and the disabled state.
- The battery/AC timing investigation.

User-reported manual verification:

- All 11 steps passed in Chrome, on Kestrel with the `https-short-session` profile and Vite.
- Step 8 ended with focus on `Ime`, which is correct per DESIGN (see the P3 finding).
- Step 11 ended on the sign-in screen with the session-expired notice.
- The cleanup SQL was run afterwards. There is no database trigger on `AuditEntries`; append-only is an application rule, so deleting test rows in the dev database is harmless.

Not run: none of the required checks.

Artifacts created or overwritten by this review:

- In the isolated copy only: `bin/`, `obj/`, `openapi/`, and `wwwroot/`.
- Test databases under `%TEMP%`, deleted by the factories; no `transport-manager-*` entries remained.
- Through the junction: `TransportManager-fe/node_modules/.vite-temp` (ignored Vite config cache) was written today, likely by this review's build.
- Cleanup: the junction was removed first, the real `node_modules` was confirmed intact, and the copy was deleted.
- The working tree is unchanged apart from this record: still 28 entries and the same HEAD.

### Scope assessment

- The slice stayed within its approved scope. Role change, username change, uniqueness rules, and Slices 07–10 are absent.
- The dialog layer (`DialogLayer.tsx`, `DialogLayerDefinition.ts`, the `Dialog.tsx` rewrite, z-index changes, and the `TemporaryPasswordContext`/`SessionLifetimeMonitor`/`App.tsx` changes) is the approved scope addition and Slice 04 fix. It is recorded in DESIGN with confirmation dates.
- `utils/userForm.ts` is a small shared extraction that the second form needs. The `CreateUserDialog` change is import-only.
- The two changed pre-existing tests keep their original assertions and only follow the new structure (the `Radnje` column; `.dialog-underlay` instead of `.app-content`).

### Completion-report assessment

- **Accurate:** the changed-file set (17 modified and 10 new files, plus the record; matches `git status`), the test counts (503 backend, 276 frontend), the decisions and their DESIGN entries, the verification results I reproduced, the artifact disclosure, and the Git state.
- **Contradicted:** manual script step 8's expected focus (P3 above).
- **Incomplete but disclosed:** the step 11 server-confirms branch was automated only. The record states this.
- No overstated `PASS` claims: AC 10 and the real-browser parts were marked `NOT VERIFIED` until the manual run, which has now taken place.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 05, Review 1

Include (from `git status --untracked-files=all`):

```
Tests/TransportManager.Api.Tests/Controllers/UserProfileEditTests.cs
Tests/TransportManager.Api.Tests/Services/UserProfileEditServiceTests.cs
TransportManager-be/TransportManager.Api/Controllers/UsersController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Users/UpdateUserProfileRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IUserManagementService.cs
TransportManager-be/TransportManager.Api/Services/UserManagementService.cs
TransportManager-be/TransportManager.Api/Services/Validation/UserFieldRules.cs
TransportManager-fe/src/App.tsx
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/api/users.ts
TransportManager-fe/src/components/CreateUserDialog.tsx
TransportManager-fe/src/components/Dialog.test.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/components/DialogLayer.tsx
TransportManager-fe/src/components/DialogLayerDefinition.ts
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.tsx
TransportManager-fe/src/components/SessionLifetimeMonitor.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx
TransportManager-fe/src/context/TemporaryPasswordContext.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/utils/userForm.ts
docs/DESIGN.md
docs/features/user-management/slices/05-edit-user-profile.implementation.md
docs/features/user-management/slices/05-edit-user-profile.review.md
```

Do not include:

- Ignored build and runtime outputs: `bin/`, `obj/`, `openapi/`, `wwwroot/`, `node_modules/` (including `.vite-temp`), and the dev database `transport-manager.db`.
- Ignored files of unknown origin that the record also names: `.claude/settings.local.json`, `TransportManager-be/.claude/`, `docs/conversations/`.

Unexpected items: none. No tracked or untracked change outside the slice was found.

Suggested commit message:

```
feat(user-management): edit a user's profile with version check

Add PUT /api/users/{id}/profile with anti-forgery, create-equivalent
field validation, and a required concurrencyStamp. Checks run in the
DESIGN order: acting administrator, 404 USER_NOT_FOUND, 409
USER_VERSION_CONFLICT on the sent stamp, 400 ACCOUNT_INACTIVE. A change
writes one UserProfileUpdated audit entry with only the changed fields;
unchanged values are a no-op; no session ends.

Add the edit-profile dialog on /korisnici: fresh read on open, reload
after 409, row update from the response, disabled action with an
explanation for a deactivated account.

Fix Slice 04: dialogs render into a layer inside the session content,
keep focus inside, make only the page inert, and leave the session
warnings and session check usable above them (DESIGN R1-R5).
```
