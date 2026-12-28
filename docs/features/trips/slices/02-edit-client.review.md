# Slice 02 — Edit a client: review record

## Review 1 - 2026-12-28 - ACCEPT

- Base commit: `08c02dc839cf5603c51ffcd7e38deebe381a8340` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/trips-edit-client`.
- Implementation-record pass reviewed: Pass 1 (initial).
- Manual test: the user reported that the whole script was run on 2026-12-28 and that every step passed. The development database supports parts B to D and contradicts part F (restore); see "Tests and verification".

### Verdict

**ACCEPT.** Every acceptance criterion is met, and the tests fail when the protected behavior is broken. No blocking finding remains. The automated frontend tests have no real browser or layout, so the look and behavior in a real browser rest on the user's manual test. One existing test outside the slice failed in one of ten full runs; it is reported below and does not block.

### Findings

**Required findings:** None.

**Open decisions:** None.

**Review-state limitations:**

1. **P3 — An existing test failed once in ten full backend runs.** `SqliteContentionTests.Bootstrap_retries_the_complete_transaction_and_succeeds_after_lock_release` failed in run 8 with `TaskCanceledException` in `WaitForLogAsync` (`SqliteContentionTests.cs`, line 260). The test waits at most 5 seconds for the log entry of the first retry, and the entry did not appear in that time. The slice changes neither this test, nor its helpers, nor the retry policy or the administrator creation it covers. The runs took about twice as long as the implementer's (292 to 390 s against 162 to 182 s), so a slow machine is a likely cause, but it is not proven. The class then passed 6 of 6 times alone. The implementer saw no failure in ten runs.
2. **P3 — The development database was not restored after the manual test.** See "Tests and verification".

**Optional improvements:**

1. `docs/DESIGN.md` lists the codes that add the hint about an earlier attempt, and the messages for a missing version, only for vehicles and drivers. The client's code `CLIENT_VERSION_CONFLICT` and the text `Verzija klijenta je obavezna.` were approved in the preview and are only in the code and the implementation record. Adding them would keep the design record complete.
2. The 5-second limit in `WaitForLogAsync` could be longer, so a slow machine does not fail the test. This is separate work, not part of this slice.

### Acceptance criteria

1. **Operator and administrator can edit; a viewer gets an empty `403` and sees no actions column — PASS.** `ClientsController.UpdateClient` has the `OperatorOrAdministrator` policy; `ClientsPage.tsx` shows the column and the button only to these roles. Tests cover both roles, the empty replies, and rows and cards. Removing the policy, and showing `Izmeni` to every role, each failed the matching tests.
2. **The comparison value changes with the name and tax number — PASS.** The `Client` properties set the comparison values. A test frees both old values for other clients and has both new values refused. Unique indexes also protect the values.
3. **Changing only the letter case of the own name — PASS.** The stored text is compared exactly, and the client is excluded from its own uniqueness check. Breaking either rule failed the tests.
4. **A stale version returns `409`, changes nothing, and the panel shows the message and the reloaded values — PASS.** Older and newer versions are refused, also when two edits arrive together. The panel test covers the message, values, title, row, and the version of the next save. Accepting an older version, keeping the old version in the panel, and not refilling the form each failed a test. Seen by the user in Edge (part C).
5. **An unchanged save returns `200` without a new version or audit entry — PASS.** Tested with the same text, extra spaces, and the other Unicode form of a letter. The version is still checked first. The development database also shows no entry for the unchanged save of the manual test.
6. **After a rename, `EntityKey` is the new name and the old name is in `Changes` — PASS.** The test checks that only the changed field is recorded. Using the old name as the key failed it.
7. **The row or card shows the new data — PASS.** `replaceClientRows` updates the loaded list from the reply. Removing the call failed the row and card tests. Seen by the user in Edge (parts B and D).

### Tests and verification

**What the tests prove.** The backend tests send real HTTP requests to a real SQLite file and read the stored client and the audit entries. They cover the check order, exact field limits, both uniqueness rules on edit, simultaneous edits, a busy database, and the rollback when the audit write fails after the client update. The test of the unique index makes the first check miss on purpose, because a normal request cannot reach that path.

**What they do not prove.** The frontend tests run in jsdom, so layout, real focus, and the side panel in a browser are covered only by the manual test.

**Independently reproduced**, all in an isolated copy of the final working tree in the session's temporary folder:

- `dotnet build`: PASS, 0 warnings. `dotnet format --verify-no-changes`: PASS. The generated API document is identical to the one in the project.
- Full backend suite, 10 runs, one after another: 9 runs passed 1295 of 1295; run 8 passed 1294, with the one failure described above.
- Backend mutations, 8 of 8 caught by the intended tests: policy removed, older version accepted, own tax number refused, own name refused, change of letter case ignored, unchanged save written, old name as the audit key, client committed before the audit entry. Each run executed 41 tests. After the files were restored, the 102 client tests passed.
- Frontend `npm run build` (with the check of the generated types) and `npm run lint`: PASS. `npm test`: PASS, 1178 of 1178 in 61 files, 247 s.
- Frontend mutations, 6 of 6 caught: hint code removed, old version kept, form not refilled, row not updated, name refusal not beside its field, `Izmeni` for a viewer.
- After the run, every slice file in the copy was byte-identical to the working tree.

**Manual test.** Reported by the user, with this support from a copy of the development database: on 2026-12-28 it recorded the change of letter case, the rename to `Avala Trans`, the new `Šabac Trans`, and three edits of `Sava`, and no entry for the unchanged save or the refused stale save. Parts A and E leave no trace there and rest on the user's report. Part F is contradicted: the database still holds `Avala Trans` (`200`), `Sava` (`Bor`, `ATU12345678`), and the new `Šabac Trans`. The backup folder `C:\Projekti\tm-backup-client-edit` does not exist. This is test data in a development database and does not affect the slice.

**Reported but not repeated:** the implementer's mutations of the anti-forgery check, of the check order, of the start of the transaction, of the unique index handling, and of the tax number refusal beside its field. The tests for these rules were read and assert the right behavior.

**Files.** The checks wrote only to the temporary copy, which was removed. Nothing in the project was changed except this record. The development database was read only through a copy, also removed.

### Scope assessment

The change stayed within the slice. The create operation now shares its normalization and "already taken" check with the edit; this is needed to avoid duplicate rules, and the existing create tests pass unchanged. An inactive client can still be edited through the API until Slice 04, which the slice states; the application cannot make a client inactive yet.

### Completion-report assessment

The report is accurate: the changed files match the working tree, the counts of tests match, and the mutations I repeated had the reported results. Its statement of ten runs without an intermittent failure could not be reproduced exactly, because of the one failure above. Its remaining issue, the manual script, is now done except for the restore.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 02, Review 1

```text
Tests/TransportManager.Api.Tests/Controllers/ClientUpdateTests.cs
Tests/TransportManager.Api.Tests/Services/ClientUpdateIndexTests.cs
TransportManager-be/TransportManager.Api/Controllers/ClientsController.cs
TransportManager-be/TransportManager.Api/Domain/AuditEntry.cs
TransportManager-be/TransportManager.Api/Domain/IRepositories/IClientRepository.cs
TransportManager-be/TransportManager.Api/Infrastructure/Repositories/ClientRepository.cs
TransportManager-be/TransportManager.Api/Services/ClientService.cs
TransportManager-be/TransportManager.Api/Services/Dtos/Clients/UpdateClientRequestDto.cs
TransportManager-be/TransportManager.Api/Services/IServices/IClientService.cs
TransportManager-be/TransportManager.Api/Services/Validation/ClientFieldRules.cs
TransportManager-fe/src/api/clients.ts
TransportManager-fe/src/api/generated/api-schema.d.ts
TransportManager-fe/src/components/EditClientDialog.test.tsx
TransportManager-fe/src/components/EditClientDialog.tsx
TransportManager-fe/src/pages/ClientsPage.test.tsx
TransportManager-fe/src/pages/ClientsPage.tsx
TransportManager-fe/src/utils/clientCache.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.test.ts
TransportManager-fe/src/utils/vehicleDriverWriteFailure.ts
docs/features/trips/slices/02-edit-client.implementation.md
docs/features/trips/slices/02-edit-client.review.md
```

Not to be included: nothing else is modified or untracked. The database, `pre-migration-backups/`, `openapi/`, `wwwroot/`, and build output are ignored by Git. No unexpected ignored file was found in the folders that were inspected.

Suggested message:

```text
feat(trips): edit a client

Operators and administrators can correct a client's name, city, and tax
number with Izmeni on the row or card. A repeated name or tax number is
refused beside its field. A save over someone else's newer change is
refused, and the panel then shows the current data. Each change gets an
audit entry with only the changed fields.
```
