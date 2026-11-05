# Implementation record: user-management Slice 01 — Production seed creates the three roles

## Pass 1 - 2026-11-05 - initial

### Implemented

User-management Slice 01, "Production seed creates the three roles". The new idempotent `ProductionSeed` creates `Administrator`, `Operator`, and `Viewer` when they are missing. It looks each one up by name through `RoleManager`, never changes or removes an existing role, and runs inside the SQLite busy retry policy as one transaction. It runs:

- on a normal server start, after the migrate-with-backup step and before the server takes requests;
- in `--bootstrap-admin`, after migrations and before the command;
- in `--recover-admin`, after migrations and before the account list.

A seed failure is logged at Error and stops the start or the command with exit code 1, before any account is read or written. `AdministratorBootstrapService` no longer creates the `Administrator` role.

### Decisions

None. No material decision came up. At approval, the user added one condition: apply the repeated-runs rule, with the full suite run at least 10 times on one build and output captured per run. That was done (see Verification).

Ordinary decisions, all inside the approved preview:

- The seed lives in `Infrastructure/ProductionSeed.cs`, with the retry operation name `ProductionSeedTransaction`.
- The seed logs no error itself. The caller logs the exception once.
- New recover stderr text: "Upis osnovnih podataka u bazu podataka nije uspeo. Oporavak nije izvršen." This was shown in the preview, and the user did not ask for different wording.

### Changed files

Production:

- `TransportManager-be/TransportManager.Api/Infrastructure/ProductionSeed.cs` (new): the seed class (criteria 1–3 and 8; SQLite busy rules).
- `TransportManager-be/TransportManager.Api/Startup/ServiceCollectionExtensions.cs`: registers `ProductionSeed` and adds the `SeedProductionDataAsync` extension.
- `TransportManager-be/TransportManager.Api/Program.cs`: `TryMigrateDatabaseAsync` is now `TryPrepareDatabaseAsync`. It migrates, then seeds, and logs "Production seed failed; {Consequence}" at Error. It is used by the normal start and by `--bootstrap-admin` (criteria 1, 4, 7).
- `TransportManager-be/TransportManager.Api/LocalCommands/ILocalDatabase.cs`: new `ApplyProductionSeedAsync` (criterion 6).
- `TransportManager-be/TransportManager.Api/Infrastructure/LocalSqliteDatabase.cs`: implements `ApplyProductionSeedAsync` (criterion 6).
- `TransportManager-be/TransportManager.Api/LocalCommands/RecoverAdminCommand.cs`: seeds after migrations. On failure it logs at Error with reason `SeedFailed`, writes the Serbian stderr message, and exits with 1 (criteria 6 and 7).
- `TransportManager-be/TransportManager.Api/Services/AdministratorBootstrapService.cs`: the `RoleManager` dependency and the role creation are removed (criterion 5).

Tests:

- `Tests/TransportManager.Api.Tests/Infrastructure/ProductionSeedTests.cs` (new)
- `Tests/TransportManager.Api.Tests/Infrastructure/StartupProductionSeedTests.cs` (new)
- `Tests/TransportManager.Api.Tests/Infrastructure/MigrationTestDatabase.cs`: new helpers `CreateAtCurrentSchemaAsync`, `BlockRoleInsertsAsync` (an abort trigger), `InsertRoleAsync`, `RolesAsync`, and `RoleNamesAsync`.
- `Tests/TransportManager.Api.Tests/Infrastructure/SqliteContentionTests.cs`: the bootstrap tests seed first and expect 3 roles; two new seed retry tests.
- `Tests/TransportManager.Api.Tests/LocalCommands/LocalCommandProcessTests.cs`: process tests for seed failure and for the bootstrap seed.
- `Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs`: `SpyLocalDatabase` gets the seed, `failSeed`, and a call order; the not-elevated test also asserts that no seed ran; three new tests.
- `Tests/TransportManager.Api.Tests/LocalCommands/BootstrapAdminCommandTests.cs`: a new end-to-end bootstrap test.
- `Tests/TransportManager.Api.Tests/Services/AdministratorBootstrapServiceTests.cs`: environments are seeded before bootstrap; role assertions now expect 3; the "rolls back the role" test is replaced; two new tests.
- `Tests/TransportManager.Api.Tests/Controllers/ApiExceptionHandlingTests.cs`, `MandatoryPasswordChangeTests.cs`, `PasswordChangeTests.cs`, `SignOutTests.cs`: role creation in the user helper is guarded with `RoleExistsAsync`. The host start now seeds the role, so creating it unconditionally failed as a duplicate. The guard is the pattern the other helpers already use. This is a required supporting change.

Record:

- `docs/features/user-management/slices/01-seed-production-roles.implementation.md` (this file).

No generated files. No migration, schema, controller, DTO, or frontend change.

### Tests added or changed

- `ProductionSeedTests`:
  - an empty migrated DB gets exactly the 3 roles, with an Information log;
  - seeding twice leaves the role rows byte-identical;
  - an `Administrator` role with a random Guid Id keeps its Id, name, normalized name, and stamp, and is not duplicated;
  - an existing `Operator` (custom Id and stamp) and an extra `Legacy` role stay unchanged and are not removed.
- `StartupProductionSeedTests`, through the real host (`factory.Server`):
  - exactly 3 roles before the first request;
  - a second host start on the same DB (`WithWebHostBuilder`) leaves the role rows unchanged;
  - a random-Id `Administrator` is kept.
- `SqliteContentionTests`:
  - the seed retries the whole transaction after the lock is released and then creates 3 roles;
  - the seed stops after two retries and persists no role;
  - the bootstrap tests are adjusted to a seeded DB.
- `LocalCommandProcessTests`:
  - a seed failure (abort trigger) on a normal start and on `--bootstrap-admin` gives exit 1, an Error entry "Production seed failed; <consequence>" with the exception, the application entry once, no prompt or "Administrator već postoji", 0 users, and 0 roles;
  - `--bootstrap-admin` on a missing DB file logs the seed before the first prompt and leaves 3 roles and 0 users.
- `RecoverAdminCommandTests`:
  - order Locate → Migrate → Seed is checked before the first line is read, and the DB ends with 3 roles;
  - an injected seed failure gives exit 1, the exact stderr message, no reads, no account list, an unchanged account, no audit, and one Error with the exception and reason `SeedFailed`;
  - a real seed failure (trigger) gives exit 1, no list, roles unchanged, and an Error with `SeedFailed`.
- `BootstrapAdminCommandTests`: on an empty DB, migrate → seed → command gives 3 roles, and the administrator's roles are `[Administrator]`.
- `AdministratorBootstrapServiceTests`:
  - without the seed, bootstrap throws and creates no role, user, or user-role, and leaves no transaction open;
  - bootstrap leaves the seeded role rows unchanged;
  - password rejection leaves no user or role assignment, and the roles are unchanged.

### Verification performed

All runs were in the repository working tree on branch `claude/user-management-seed-production-roles`.

- `dotnet build TransportManager.sln` (final build, before the repeated runs): **PASS**, 0 warnings, 0 errors.
- First full run, before fixes: **FAIL**, 2 of 297. In both seed-failure process tests, my assertion that the exception text appears once was wrong. EF Core's own Error entries for the failed `SaveChanges` ("Failed executing DbCommand", "An exception occurred in the database while saving changes…") also print the inner `SqliteException`. The application logs the failure once. The assertion now counts the application entry, "Production seed failed", which must appear exactly once. No production code changed for this.
- Focused rerun (`LocalCommandProcessTests`, `ProductionSeed*`, `RecoverAdminCommandTests`): **PASS**, 51 of 51.
- Repeated runs, the user's condition: the full suite 10 times with `dotnet test TransportManager.sln --no-build` on the single final build, with a trx and console file captured per run in the session scratchpad (`runs/run-NN.trx`, `runs/run-NN.console.txt`).
  - **PASS**, 10 of 10 runs, each 297 passed, 0 failed, 0 skipped.
  - No trx contains a failed outcome.
- `dotnet format TransportManager.sln --verify-no-changes`: **PASS**, exit 0. It ran after the last code change and again after the repeated runs.
- Mutations. Each was applied, the test project rebuilt, the targeted tests run, then the file restored and verified by SHA-256:
  1. The seed creates without the name lookup: 4 tests failed (random-Id seed and startup tests, never-changes, seeding twice). Restored, hash ok.
  2. `Program` continues after a seed failure: both seed-failure process tests failed. In the normal-start case, the server started and the test timed out after 60 s and killed it. Restored, hash ok.
  3. Recover swallows a seed failure: both recover seed-failure tests failed. Restored, hash ok.
  4. The retry wrapper is removed from the seed: both seed contention tests failed. Restored, hash ok.
  5. Bootstrap creates the `Administrator` role again (`RoleManager` re-injected): `Bootstrap_creates_no_role_and_no_account_when_the_seed_has_not_run` failed. Restored, hash ok.
     - A first attempt at this mutation did not compile (build exit 1). Its test run used stale binaries and is **not** evidence. It was restored, checked by `cmp`, and replaced by the valid mutation above.
- Artifacts:
  - Builds write to ignored `bin/` and `obj/`.
  - Tests and mutations appended to ignored log files under `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/`. All 31 files were searched in full: none contains the test passwords `Privremena1!`, `Tajna1!x`, or `Oporavak7#Lozinka`.
  - No temporary `tm-migration-*`, `tm-process-*`, or test `.db` files were left in the temp folder.
  - Trx, console, and mutation files are in the session scratchpad only.

### Acceptance criteria status

1. After a normal start, exactly the 3 roles: **PASS** (`StartupProductionSeedTests.Normal_start_creates_exactly_the_three_roles_before_the_first_request`).
2. Starting twice leaves exactly 3: **PASS** (`Starting_twice_leaves_exactly_the_three_roles_unchanged`, `ProductionSeedTests.Seeding_twice…`; mutation 1).
3. A random-Id `Administrator` is kept and not duplicated: **PASS** (`Normal_start_keeps_an_existing_administrator_role_with_a_random_id`, `ProductionSeedTests.Existing_administrator_role…`; mutation 1).
4. Bootstrap on an empty DB creates the 3 roles and the administrator with the `Administrator` role: **PASS** (`BootstrapAdminCommandTests.Bootstrap_on_an_empty_database…` in-process; `LocalCommandProcessTests.Bootstrap_command_on_an_empty_database_seeds_the_three_roles_before_prompting` for the real `Program` path).
   - The real process cannot finish the interactive password prompt with redirected stdin, so the full real-console bootstrap is covered by the manual script below.
5. `AdministratorBootstrapService` does not create roles: **PASS** (`Bootstrap_creates_no_role_and_no_account_when_the_seed_has_not_run`, `Bootstrap_keeps_the_seeded_roles_unchanged`; mutation 5).
6. `--recover-admin` runs the seed after migrations and before the account list: **PASS** (`RecoverAdminCommandTests.Production_seed_runs_after_the_migrations_and_before_the_account_list`).
7. A seed failure stops a normal start at Error, and ends each local command non-zero at Error, before any account is read or written: **PASS** (the process theory for normal start and `--bootstrap-admin`; the two recover seed-failure tests; mutations 2 and 3).
8. The seed never renames, changes, or removes an existing role: **PASS** (`Seed_never_renames_changes_or_removes_an_existing_role`, the role-row snapshots in the twice and random-Id tests; mutation 1).

Optional manual check (real console bootstrap, criterion 4):

1. In an elevated or normal terminal at the repo root, set `ConnectionStrings__DefaultConnection=Data Source=<new empty folder>\tm.db;Default Timeout=5`.
2. Run `dotnet run --project TransportManager-be/TransportManager.Api -- --bootstrap-admin`.
3. Observe the log line "Production seed created roles [Administrator, Operator, Viewer]" before the "Korisničko ime:" prompt.
4. Enter a username, first name, last name, and a valid temporary password twice.
5. Expect exit 0, and in `tm.db`, `AspNetRoles` holds exactly the 3 roles and the new user holds only `Administrator`.

### Scope check

The change stayed inside the approved slice. Intentionally left out:

- VAT rates, vehicle statuses, expense categories, and countries;
- the demonstration seed;
- repairing accounts with zero or several roles;
- any user-management API or UI.

The four controller-test helper guards are the only change outside the files named in the slice. They are a direct consequence of the seed running on every host start and were listed in the approved preview.

### Remaining issues

- EF Core logs its own Error entries for a failed `SaveChanges` (the command and the "exception occurred … while saving changes" entry), with the inner exception. So a seed failure caused by the database shows the cause in EF's entries as well as in the application's single entry. This is existing framework behavior for every database save failure in the app. It is not something this slice introduced or should change, and it is noted here for the reviewer.
- If the seed has not run, `--bootstrap-admin` ends with an unhandled exception (`AddToRoleAsync` throws, the attempt is discarded, and no account remains). By design this cannot happen through `Program`, because the seed runs before the command and a seed failure stops it.

### Git state

- Working branch: `claude/user-management-seed-production-roles`.
- Base branch: `master` at `6ac3f6bde379693ef4f5d2028dc8c246610deab1`.
- HEAD: `6ac3f6bde379693ef4f5d2028dc8c246610deab1` (no commits on the branch).
- The working tree contains only the slice changes listed above (16 modified files, 3 new source files, and this record). There are no preserved unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice.

## Pass 2 - 2026-11-05 - correction

Correction contract: `01-seed-production-roles.review.md`, Review 1 (CHANGES REQUIRED), required finding F1.

### Implemented

This pass corrects the tests for user-management Slice 01, "Production seed creates the three roles". Production behavior is unchanged from Pass 1. The `--recover-admin` seed tests can now observe account reads through `IAdministratorRecoveryService`. They prove that a seed failure ends the command before any account is read, and that on success the seed runs before `GetCandidatesAsync`.

Before the first edit, the working tree matched Pass 1's changed-file list. The only file no pass recorded is the review record `docs/features/user-management/slices/01-seed-production-roles.review.md`, written by `review-slice`. It was left untouched. The review also notes that the user's manual start changed the ignored dev database `TransportManager-be/TransportManager.Api/transport-manager.db`, which was not touched.

### Decisions

None.

### Changed files

- `Tests/TransportManager.Api.Tests/LocalCommands/RecoverAdminCommandTests.cs`:
  - new private `SpyRecoveryService`, which wraps the real service and records `GetCandidatesAsync`, `IsEligibleAsync`, and `RecoverAsync` in an ordered list;
  - `SpyLocalDatabase` takes an optional shared call list;
  - `CreateCommand` takes an optional `recoveryService`;
  - the three seed tests assert the combined call order, or that no recovery-service call happened.
- `docs/features/user-management/slices/01-seed-production-roles.implementation.md`: this Pass 2 entry.

No production file changed in this pass. The production diff is the same as in Pass 1 (6 files, +55/−21).

### Tests added or changed

- `Production_seed_runs_after_the_migrations_and_before_the_account_list` asserts this exact sequence:
  - before the first console read: Locate → ApplyPendingMigrations → ApplyProductionSeed → GetCandidates;
  - at the end: … → IsEligible → Recover.
- `Production_seed_failure_ends_the_command_at_error_before_any_account_is_read_or_changed` asserts the sequence is exactly Locate → ApplyPendingMigrations → ApplyProductionSeed, with no recovery-service call. The test name is now backed by an assertion.
- `Real_seed_failure_ends_the_command_at_error_without_listing_accounts` asserts that the recovery service received no call.

### Verification performed

Everything ran in the repository working tree on `claude/user-management-seed-production-roles`.

- `dotnet build Tests/TransportManager.Api.Tests` after the edit: **PASS**, 0 warnings, 0 errors.
- `dotnet test … --filter RecoverAdminCommandTests`: **PASS**, 29 of 29.
- Mutation D (the reviewer's) moves the seed to after `GetCandidatesAsync` in `RecoverAdminCommand.cs`. The build passed and the test run was valid. **Caught**: all 3 seed tests failed (26 passed). The file was restored and the SHA-256 matched.
- Pass 1 mutation 3 (recover swallows a seed failure), re-run against the changed tests: **caught**, 2 tests failed. Restored, hash ok.
- `dotnet build TransportManager.sln` (final, single build): **PASS**, 0 warnings, 0 errors.
- Repeated runs (the user's condition from Pass 1): the full suite 10 times on that build, with a trx and console file captured per run in the session scratchpad `runs2/`. **PASS**, 10 of 10, each 297 passed, 0 failed, 0 skipped. No trx contains a failed outcome.
- `dotnet format TransportManager.sln --verify-no-changes`, after the last change: **PASS**, exit 0.
- Not repeated individually: Pass 1 mutations 1, 2, 4, and 5, and the focused startup, process, and seed runs. The code under those tests did not change, and all their tests passed in each of the 10 full runs.
- Artifacts: builds wrote to ignored `bin/` and `obj/`; tests appended to ignored log files under `Tests/TransportManager.Api.Tests/bin/Debug/net10.0/Logs/`; run, mutation, and edit-script files are in the session scratchpad only.

### Acceptance criteria status

1. After a normal start, exactly the 3 roles: **PASS** (unchanged from Pass 1; the full runs pass).
2. Starting twice leaves exactly 3: **PASS** (unchanged).
3. A random-Id `Administrator` is kept and not duplicated: **PASS** (unchanged).
4. Bootstrap on an empty DB creates the 3 roles and the administrator with the `Administrator` role: **PASS** (unchanged). Review 1 records the user's manual check of the real-console bootstrap.
5. `AdministratorBootstrapService` does not create roles: **PASS** (unchanged).
6. `--recover-admin` runs the seed after migrations and before the account list: **PASS**. The order against the account read is now asserted, and mutation D is caught.
7. A seed failure stops a normal start at Error, and ends each local command non-zero at Error, before any account is read or written: **PASS**. For `--recover-admin`, "no account read" is now asserted through the recovery-service spy, and mutation D is caught. Normal start and `--bootstrap-admin` are unchanged from Pass 1.
8. The seed never renames, changes, or removes an existing role: **PASS** (unchanged).

### Findings status

- F1: **fixed**. The recover seed tests observe recovery-service reads, and they fail under mutation D.

### Scope check

The pass touched only F1, in one test file. No optional improvements were made and no production code changed.

### Remaining issues

As in Pass 1: EF Core's own Error entries for a failed save also show the cause. This is framework behavior and is disclosed here, not changed.

### Git state

- Working branch: `claude/user-management-seed-production-roles`.
- Base: `master` at `6ac3f6bde379693ef4f5d2028dc8c246610deab1`.
- HEAD: `6ac3f6bde379693ef4f5d2028dc8c246610deab1` (no commits).
- The working tree holds only the slice changes (Pass 1's files, the review record from `review-slice`, and this record). There are no unrelated changes.
- No commit, push, or merge was performed.

### Handoff

Ready for review-slice. A new review is required after this correction pass.
