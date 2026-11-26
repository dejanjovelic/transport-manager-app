# Slice 04 — Show the active-accounts card on the user list: implementation record

## Pass 1 - 2026-11-26 - initial

### Implemented

Slice ui-restyle 04, "Show the active-accounts card on the user list". On `/korisnici`, the line `Aktivnih naloga: N` and the separate over-limit warning paragraph are replaced by the `Aktivni nalozi` card:

- It shows `N / 6`, where `N` is the list reply's `activeAccountCount`. It also shows a decorative `user-check` icon and a decorative bar that fills to at most 100 %.
- Note below 6: `Slobodnih mesta: {6 − N}.`
- Note at 6: `Dostignut je najveći dozvoljeni broj aktivnih naloga.`, with the card in its amber state.
- Note above 6: the existing over-limit text, announced as an alert (`role="alert"`), with the card in its red state.
- On a narrow screen (860 px or less) the bar is hidden.
- The reasons shown on the blocked `Novi korisnik` and `Ponovo aktiviraj` buttons are unchanged.

### Decisions

1. **Card colours at 6 and above 6.**
   - Question: the design says "the mockup's amber state at six, its red state above six", but the mockup has no red card. At 6 the mockup only turns the bar amber; above 6 it tints the whole card amber and makes the bar red.
   - Alternatives offered:
     - (a) an amber card at 6 and a red card above 6;
     - (b) copy the mockup exactly;
     - (c) the mockup's look at 6 and a red card above 6.
   - Recommendation: (a). The user chose (a) on 2026-11-26: "the mockup has no red card; the design text wins, so the card is amber at 6 and red above 6."
   - Recorded in `docs/DESIGN.md`, "Application look and navigation", "Active-accounts card".
2. **Card while a new filtered list loads.**
   - Question: what the card shows while a new filtered list loads. The preview proposed an empty space that keeps the card's height, to keep slice 03's rule that the page does not move while a list loads.
   - The user decided on 2026-11-26: while a new filtered list loads, the card keeps showing the last known count instead of an empty placeholder, because the count does not depend on the filters.
   - A failed read still removes the card.
   - The slight shift on the very first load, before any count is known, is accepted.
   - Recorded here, as the user asked, and in a code comment in `UsersPage.tsx`.

### Changed files

- `TransportManager-fe/src/components/ActiveAccountsCard.tsx` (new): the card. It shows the label, the count against the limit, the note for the three cases (with the alert role only above the limit), the decorative icon, and the bar capped at 100 %. The state class is `stat-card--full` at the limit and `stat-card--over` above it.
- `TransportManager-fe/src/pages/UsersPage.tsx`: replaces the count line and the warning paragraph with the card. It keeps the last count from the server, so the card stays while a new list loads. The card is shown only when a list exists, or while a read is pending after a count is known.
- `TransportManager-fe/src/styles/_lists.scss`: the card styles from the mockup. It adds the amber and red states, in which the label, `/ 6` and the note take the state's dark colour, and hides the bar on a narrow screen. It removes the old `.active-count` rule.
- `TransportManager-fe/src/styles/_tokens.scss`: a new token `$c-warn-strong: #f59e0b` for the amber bar (the mockup's value).
- `docs/DESIGN.md`: one sub-bullet recording decision 1.
- Design record update: decision 1 (see the line above).
- Implementation record: this file, `docs/features/ui-restyle/slices/04-active-accounts-card.implementation.md`.

### Tests added or changed

- `TransportManager-fe/src/test/activeAccounts.ts` (new helper):
  - finds the card;
  - reads its shown count (for example `4 / 6`);
  - waits until it shows a given count, which is the sign that the list has loaded.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`:
  - New group "active-accounts card":
    - at 0, 4 and 5 accounts: the free places, the normal state, no alert, and the bar width;
    - at 6: the reached-limit note, the amber state, no alert, and a bar at 100 %;
    - at 7 and 12: exactly one alert, which is the card's note with the exact over-limit text, the red state, a bar at 100 %, and no second warning;
    - at 0, 4, 6 and 7: the icon and the bar hidden from screen readers;
    - the count stays `4 / 6` after the status, role and search filters change (each reply has different rows);
    - no card while the first list loads;
    - no card after a first read that fails with 500 or 403.
  - Changed test "while a new status loads" (from slice 03), following decision 2:
    - the same card element stays with the last count while the new read is pending;
    - after a new list arrives, the card shows that list's count (2);
    - after a 500 or a 403, the card is gone;
    - the list area's held height is still checked as before.
  - The limit tests for `Novi korisnik` now wait for the card instead of the old line.
- `TransportManager-fe/src/styles/listStyles.test.ts`:
  - The test for the reserved count line is replaced. A new test checks that the bar is hidden on a narrow screen.
  - Another new test reads the colours from the compiled CSS and checks, for the amber and the red state, that the label, `/ 6`, the note and the number reach at least 4.5:1 against the card background.
- These tests now wait for or check the card's count instead of the text `Aktivnih naloga: N`; what each test checks is unchanged:
  - `ChangeUserRoleDialog.test.tsx`, `CreateUserDialog.test.tsx`, `DeactivateUserDialog.test.tsx`, `DialogSessionInteraction.test.tsx`, `EditUserProfileDialog.test.tsx`, `ReactivateUserDialog.test.tsx`, `ResetUserPasswordDialog.test.tsx` and `UnlockUserDialog.test.tsx`, all in `TransportManager-fe/src/components/`;
  - `TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx`.

Contrast ratios (WCAG 2), for the amber and red values of decision 1:

| State | Text | Colour on background | Ratio |
|---|---|---|---|
| Amber (6) | label, `/ 6`, note | `#b45309` on `#fffbeb` | 4.84:1 |
| Amber (6) | number | `#0f172a` on `#fffbeb` | 17.2:1 |
| Red (above 6) | label, `/ 6`, note | `#be123c` on `#fff1f2` | 5.72:1 |
| Red (above 6) | number | `#0f172a` on `#fff1f2` | 16.3:1 |

### Verification performed

All checks ran in the working tree, on the final code. Frontend commands ran from `C:\Projekti\TransportManager\TransportManager-fe`, with an upper-case drive letter.

| Check | Result |
|---|---|
| `npx vitest run src/styles/listStyles.test.ts src/pages/UsersPage.test.tsx` | PASS, 80 of 80 |
| `npm run lint` | PASS |
| `npm run build` (`check:api`, `tsc -b`, `vite build`) | PASS |
| `npm test` | PASS, 26 files and 504 tests; took 134 s (an idle run takes about 60 s; no other test or build was running) |

After the full run, only a test title was changed (a stray `%` was removed). The focused file was not run again after that, but `npm test` ran after it and passed.

Each deliberate mistake below was applied alone, only the targeted test file was run, and the file was restored. A byte comparison confirmed every restore.

| Mistake applied | Caught by |
|---|---|
| 6 treated as above the limit (`count >= limit`) | the amber-state test at 6 |
| no 100 % cap on the bar | the red-state tests at 7 and 12 |
| no `role="alert"` on the over-limit note | the red-state tests at 7 and 12 |
| grey note on the red card | the red-state contrast test |
| card removed while a new list loads | the loading test, for all three replies |
| card kept after a failed read | the loading test, for the 500 and 403 replies |

Files the checks created or overwrote:

- The ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` was overwritten.
- The manual-script helper was tested on a copy of `transport-manager.db` in the session scratchpad. The real database was not touched.

### Acceptance criteria status

| Criterion | Status | Evidence |
|---|---|---|
| With 4: `4 / 6` and `Slobodnih mesta: 2.`; with 6: the reached-limit text in amber; with 7: the over-limit alert in red, and no separate warning paragraph | PASS in tests; the real look is NOT VERIFIED | the "active-accounts card" tests in `UsersPage.test.tsx`; manual script steps 4 to 8 |
| The count ignores the status, role and search filters | PASS | "keeps the server's count whatever status, role, or search is selected" |
| No card until the list has loaded, and none when the list request fails | PASS | "is absent until the first list has loaded"; "is absent when the first list read fails"; the loading test for a failed read after a filter change |
| The bar is hidden from screen readers and never exceeds 100 % | PASS | the hidden-bar test at 0, 4, 6 and 7; the 100 % width at 6, 7 and 12 |
| The amber and red text colours reach 4.5:1 | PASS | the contrast test in `listStyles.test.ts`; the ratios in the table above |
| The bar is hidden on a narrow screen | PASS in the style test; the real look is NOT VERIFIED | `listStyles.test.ts`; manual script step 9 |

#### Manual test script

This script checks the real look in a browser, which jsdom (the simulated browser used by the tests) cannot show. It changes data, so it starts with a backup and ends with a restore.

- **Database:** `TransportManager-be/TransportManager.Api/transport-manager.db`.
- **When the application must be stopped:** for the backup (step 1) and the restore (step 11).
- **Session:** a normal administrator session. The whole script takes about 10 minutes.

1. Make sure the API and `npm run dev` are not running. In File Explorer, open `TransportManager-be\TransportManager.Api`. Copy `transport-manager.db`, and any `transport-manager.db-wal` and `transport-manager.db-shm` files next to it, into a new folder outside the repository, for example `C:\Temp\tm-backup-04`.

   Expected: the folder contains `transport-manager.db`, and any `-wal` and `-shm` files that existed.
2. Save this script as `C:\Temp\set_active_accounts.py`. It removes any test accounts it added earlier, then adds active test accounts until the number of active accounts equals the number you give it.

   ```python
   import sqlite3, sys, uuid
   db = sqlite3.connect(sys.argv[1])
   target = int(sys.argv[2])
   with db:
       db.execute("DELETE FROM AspNetUsers WHERE UserName LIKE 'test-aktivan-%'")
       others = db.execute("SELECT COUNT(*) FROM AspNetUsers WHERE IsActive = 1").fetchone()[0]
       if others > target:
           raise SystemExit(f"{others} other accounts are already active; {target} cannot be reached.")
       for i in range(1, target - others + 1):
           name = f"test-aktivan-{i:02d}"
           db.execute(
               "INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,"
               " FirstName, LastName, IsActive, MustChangePassword, PhoneNumberConfirmed, TwoFactorEnabled,"
               " LockoutEnabled, AccessFailedCount, SecurityStamp, ConcurrencyStamp)"
               " VALUES (?, ?, ?, ?, ?, 0, 'Test', ?, 1, 0, 0, 0, 1, 0, ?, ?)",
               (str(uuid.uuid4()), name, name.upper(), f"{name}@example.test", f"{name}@EXAMPLE.TEST",
                f"Aktivan {i:02d}", str(uuid.uuid4()), str(uuid.uuid4())))
   print(db.execute("SELECT COUNT(*) FROM AspNetUsers WHERE IsActive = 1").fetchone()[0], "active accounts")
   db.close()
   ```

   In a terminal at the repository root, run `python C:\Temp\set_active_accounts.py TransportManager-be\TransportManager.Api\transport-manager.db 4`.

   Expected: it prints `4 active accounts`.
   - If it prints that more than 4 other accounts are already active, start at the lowest number it allows. Step 4 then shows that number, and its free places, instead of 4.
   - The script was tested on a copy of the current database.
   - The test accounts have no role and no password, so the list shows them as `Neispravna uloga`.
   - The script commits and closes the database when it ends, so nothing stays locked.
3. In a terminal at the repository root, run `dotnet run --project TransportManager-be/TransportManager.Api`. In a second terminal in `TransportManager-fe`, run `npm run dev`. In a wide browser window (wider than 860 px), type `https://localhost:5173/login` in the address bar and sign in as an administrator. In the side menu, click `Korisnici`.

   Expected: the `Korisnici` page. Between the title and the filter bar there is a white card:
   - a green icon, the label `AKTIVNI NALOZI`, `4 / 6` (with `/ 6` smaller and grey), and `Slobodnih mesta: 2.`;
   - on the right, a green bar about two thirds full.
4. In the `Status` switch, click `Neaktivni`, then `Svi`. In `Uloga`, choose `Posmatrač`. Type `test` in `Pretraga` and press Enter.

   Expected: after each change the card still shows `4 / 6`, and it never disappears while the list loads.
5. Leave the browser open. In the terminal at the repository root (stop nothing), run `python C:\Temp\set_active_accounts.py TransportManager-be\TransportManager.Api\transport-manager.db 6`.

   Expected: it prints `6 active accounts`.
6. Reload the page (F5).

   Expected: the filters return to their defaults and the card shows `6 / 6`:
   - the whole card is pale amber with an amber border and icon;
   - the label, `/ 6` and the note `Dostignut je najveći dozvoljeni broj aktivnih naloga.` are dark amber;
   - the bar is full and amber.

   `Novi korisnik` is blocked and still shows its old reason.
7. Run `python C:\Temp\set_active_accounts.py TransportManager-be\TransportManager.Api\transport-manager.db 7`, then reload the page (F5).

   Expected: the card shows `7 / 6` and is pale red, with a red border and icon:
   - the label, `/ 6` and the note `Aktivno je 7 naloga, a dozvoljeno je najviše 6. Broj aktivnih naloga može se smanjiti samo deaktivacijom.` are dark red;
   - the bar is full and red;
   - there is no second warning paragraph on the page.
8. Optional, with a screen reader (NVDA or Narrator) on: reload the page (F5).

   Expected: the reader announces the over-limit note once. It says nothing for the icon or the bar.
9. Narrow the browser window to 860 px or less (or use the device toolbar of the developer tools with a phone size).

   Expected: the card shows the icon and the text, but no bar. The text wraps inside the card.
10. Sign out with `Odjavi se`. Stop the API and `npm run dev` with Ctrl+C in both terminals.

    Expected: both processes have ended, so nothing holds the database open.
11. In `TransportManager-be\TransportManager.Api`, delete `transport-manager.db`, and any `transport-manager.db-wal` and `transport-manager.db-shm` files. Copy the backed-up files from `C:\Temp\tm-backup-04` back into the folder.

    Expected:
    - the folder contains exactly the files that were backed up;
    - if the backup had no `-wal` or `-shm` file, none is left there;
    - after the next start, the list has no `test-aktivan-` accounts.

### Scope check

The change stayed inside the slice. Decision 2 is an approved deviation from the slice's preview, and it changes the slice 03 behaviour "the count line stays empty while a new list loads". Left out on purpose:

- the mockup's own note texts;
- any change to the limit rules or to the blocked buttons' reasons;
- the low contrast of the grey `/ 6` on the normal white card. It comes from the mockup, and the slice's contrast rule covers only the amber and red states.

### Remaining issues

- The real look on screen (manual script) is NOT VERIFIED until the user reports back.
- The full test run took 134 s, more than an idle run (about 60 s), but every test passed and nothing else was running.

### Git state

- Working branch: `claude/ui-restyle-active-accounts-card`.
- Base: `master` at `f0ef0ed3ee410fc6c8b37c59f369ec1d6851245f`. HEAD is the same commit, because nothing has been committed.
- The working tree contains only the slice changes listed above.
- No commit, push or merge was done.

### Handoff

Ready for review-slice. The real look on screen is still NOT VERIFIED and waits for the manual script.

Suggested commit message:

```
feat(ui-restyle): show the active-accounts card on the user list

- Aktivni nalozi card with N / 6, a note, and a decorative bar capped
  at 100 %; amber at six, red above six with the over-limit alert
- the card keeps the last count while a new filtered list loads
- amber and red text reaches 4.5:1, checked on the compiled styles
```

## Pass 2 - 2026-11-26 - correction (test duration check)

### Implemented

No code change. The user asked for this check because the full frontend run in Pass 1 took 134 s, while an idle run after infrastructure slice 05 took about 55 s (the user's figure; Pass 1 wrongly gave about 60 s). The user asked for:

- one more `npm test` run on an idle machine;
- if it again took more than about 90 s, a per-file comparison with `master` to find which files got slower;
- the durations and the result recorded here.

### Decisions

None.

### Changed files

- `docs/features/ui-restyle/slices/04-active-accounts-card.implementation.md`: this entry.

### Tests added or changed

None.

### Verification performed

Each run below was a full `npx vitest run` with the JSON reporter, so that each file's duration could be read. The branch ran in the working tree. `master` (`f0ef0ed`) ran in a temporary Git worktree in the session scratchpad, which used the same `node_modules` through a directory link. The worktree and the link were removed afterwards; the real `node_modules` and the working tree are unchanged. Every run passed: the branch has 504 of 504 tests, and `master` has 490 of 490 (the branch adds 12 tests in `UsersPage.test.tsx` and 2 in `listStyles.test.ts`).

| Pair | Order | `master` | Branch | Sum of file times, `master` / branch |
|---|---|---|---|---|
| 1 | branch first (the requested rerun) | 88 s | 107 s | 260 s / 247 s |
| 2 | branch first | 65 s | 123 s | 163 s / 318 s |
| 3 | `master` first | 79 s | 83 s | 202 s / 209 s |

The rerun took 107 s, above the 90 s threshold, so the comparison with `master` was done.

What the per-file durations show:

- **Pair 1:** the differences go both ways and cancel out. `AppLayout.test.tsx` (+11 s), `DeactivateUserDialog.test.tsx` (+10 s) and `UnlockUserDialog.test.tsx` (+8 s) were slower on the branch. `ChangeUserRoleDialog.test.tsx` (−14 s) and `SessionLifetimeMonitor.test.tsx` (−7 s) were faster. The branch's total file time was lower.
- **Pair 2:** every file that renders the application took about twice as long on the branch. That includes files this slice does not touch: `SessionLifetimeMonitor.test.tsx` (+16 s), `SessionLoss.test.tsx` (+13 s), `AppLayout.test.tsx` (+7 s) and `PasswordChangePage.test.tsx` (+3 s). A change in the slice cannot slow those files, so the machine was slower during that run.
- **Pair 3, with the order reversed:** every file is within 1.2 s of `master`, except `UsersPage.test.tsx` (+4.0 s, 22.1 s compared with 26.1 s). That file has 12 more tests on the branch (62 compared with 74: the new active-accounts card tests), which accounts for the difference.

Result: no test file is consistently slower on the branch. The only lasting difference is the 4 s added by the new `UsersPage.test.tsx` tests. The long runs come from the machine itself: `master` alone took between 65 s and 88 s today, compared with about 55 s after slice 05, so the machine was not as idle as it was then. VS Code and Chrome were running, as in earlier sessions. The background process `PSExpressCore` (Adobe Photoshop Express) used only about 5 s of CPU during pair 3, so it was not the cause.

### Acceptance criteria status

Unchanged from Pass 1.

### Scope check

No code changed.

### Remaining issues

- The real look on screen (the manual script in Pass 1) is still NOT VERIFIED.
- No full run on the branch reached about 55 s today, because `master` did not either (its fastest run was 65 s). A run on a machine as idle as after slice 05 was not possible in this session.

### Git state

- Branch: `claude/ui-restyle-active-accounts-card`, based on `master` at `f0ef0ed`.
- Working tree: only the slice changes listed in Pass 1 and this entry.
- No commit, push or merge was done.

### Handoff

Ready for review-slice. The real look on screen is still NOT VERIFIED and waits for the manual script.

### Manual verification result (2026-11-26)

The user ran the Pass 1 manual test script in a real browser and reported that every step passed ("All tests PASS"). The real look of the card is now PASS: the normal, amber and red states, the count staying while a filtered list loads, and the hidden bar on a narrow screen. Every acceptance criterion is PASS; nothing remains NOT VERIFIED. No code changed, so the checks of Pass 1 and Pass 2 still apply.

Ready for review-slice.

## Pass 3 - 2026-11-26 - correction (after Review 1)

### Implemented

Review 1 (`ACCEPT`) left one open decision: after a failed read removed the card, the next read showed it again with the old count while the new list loaded. The user decided on 2026-11-26 that a failed read must also forget the last known count, so after a failure the card stays hidden until a new list arrives. A filter change without a prior failure keeps the last count, as before.

### Decisions

1. **Card after a failed read.** Decided by the user on 2026-11-26: while a new list loads, the card keeps the last known count; a failed read removes the card and forgets the count, so it returns only with a new list. Recorded in `docs/DESIGN.md`, "Application look and navigation", "Active-accounts card".

### Changed files

- `TransportManager-fe/src/pages/UsersPage.tsx`: when a read fails and no list is shown, the remembered count is cleared. The comment states the rule.
- `TransportManager-fe/src/pages/UsersPage.test.tsx`: one new test (for a 500 and a 403).
- `TransportManager-fe/src/styles/listStyles.test.ts`: the missing blank line after the contrast test (Review 1, optional improvement).
- `docs/DESIGN.md`: one sub-bullet recording decision 1 of this pass.
- This file.

### Tests added or changed

- `UsersPage.test.tsx`, "active-accounts card", new: "stays absent after a 500 / a 403 while the next list loads, and returns only with the new list's count". The first list shows `4 / 6`; `Neaktivni` fails and the card disappears; `Svi` is held while loading, and the card stays absent; when that list arrives, the card shows its count `5 / 6`.
- The existing test "keeps the card with the last count … while a new status loads" is unchanged and still passes, so a filter change without a prior failure keeps the last count.

### Verification performed

Ran in the working tree, from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter), on the final code.

| Check | Result |
|---|---|
| `npx vitest run src/pages/UsersPage.test.tsx src/styles/listStyles.test.ts` | PASS, 82 of 82 |
| The new branch in `UsersPage.tsx` removed, `UsersPage.test.tsx` run | the new test failed for the 500 and the 403 (2 failed, 74 passed); the file was restored and its hash compared |
| `npm run lint` | PASS |
| `npm run build` | PASS |
| `npx vitest run` (full) | PASS, 26 files and 506 tests, 109 s |

The build overwrote the ignored output in `TransportManager-be/TransportManager.Api/wwwroot/`.

### Acceptance criteria status

Unchanged from Pass 1: every criterion PASS. "The card is absent when the list request fails" now also holds during the read that follows a failure.

### Scope check

Only the change the user asked for after Review 1, and the formatting fix. The real look in the browser is unaffected; the manual script was not rerun.

### Remaining issues

None.

### Git state

- Branch: `claude/ui-restyle-active-accounts-card`, based on `master` at `f0ef0ed`. Nothing committed.

### Handoff

Ready for review-slice (Review 2).

### Note on Pass 3 (added 2026-11-26, after Review 2)

Pass 3 was made by mistake in the Review 1 session, not in a separate implementation session with an implementation preview and approval. The user had decided the rule (a failed read forgets the last known count) before the change was made. Review 2 reviewed Pass 3 independently and accepted it. This note only completes the history; Pass 3 is unchanged.
