# Review record — Slice 08: Confirm successful user-list writes with a pop-up

## Review 1 - 2026-12-10 - ACCEPT

Base commit: `366b3e20060d20b5317013e63aa2b53af456864d` (`master`). HEAD: the same commit; all slice changes are uncommitted in the working tree. Reviewed: implementation record Pass 1 (initial) and Pass 2 (correction: pop-up placement), as one working-tree state.

The review request named only the slice; the completion report was taken from the implementation record.

### Verdict

**ACCEPT.** All seven acceptance criteria are implemented and backed by tests that I reran and checked with my own mutations; type check, build, lint and the full frontend suite pass on the final code. One check cannot be done by the test setup and has not been reported: the visual placement introduced in Pass 2 (bottom centre on a wide screen; full width on a narrow screen, raised above an open side panel's buttons). The compiled CSS rules are tested, but how it looks in a real browser is NOT VERIFIED. Run the Pass 2 placement script before committing (see "Tests and verification").

### Findings

**Required findings:** None.

**Verification gaps (manual, not expressible in jsdom):**

- P3, Verification gap — **Pass 2 placement not checked in a browser.** The slice requires a placement (changed by the user on 2026-12-10, `docs/DESIGN.md`, "Success pop-ups", Placement). `popUpStyles.test.ts` checks which CSS values apply to the region with and without a side panel, but jsdom computes no layout, so whether the stack really sits centred, clears the panel's `Otkaži` and `Sačuvaj` on a wide screen, and sits above the panel's button row at 390 and 320 px wide is unproven. Pass 2's handoff made readiness depend on this script; no result is recorded. Smallest correction: run the Pass 2 "Manual test script (placement)" steps 4–9 and report whether each expectation matched.

**Open decisions:**

- **Connection notice can cover the pop-ups.** When a session warning is shown, the connection notice moves to the bottom of the screen and sits above the pop-ups (z-index 40 over 35), so it can hide a pop-up. Rare (needs a session warning and a lost connection at the same time); the design does not define the order. Decision needed: accept as is, or define the order in a later slice. (Reported by the implementer; I confirmed the z-index values in `main.scss`.)

**Optional improvements:**

- `UnlockUserDialog.test.tsx`, "keeps the dialog open on DATABASE_BUSY and confirms again only by hand": unlike the same test in the deactivate, edit and role dialogs, it does not assert that no pop-up appears after the busy reply or that the pop-up appears after the manual retry. The code path is the same `catch` as the other failures, and my mutation that shows the unlock pop-up before the request settles was caught by five other unlock tests, so there is no correctness impact.

### Acceptance criteria

1. **Each of the four writes shows its exact text once after success; create, reset, and reactivation show none — PASS.** Implementation: `EditUserProfileDialog.tsx`, `ChangeUserRoleDialog.tsx`, `DeactivateUserDialog.tsx`, `UnlockUserDialog.tsx` call `popUps.show(...)` after `onClose()` on success, with the username from the server reply. Create, reset and reactivate are unchanged and never call it. Tests assert `popUpTexts()` equals exactly one item (so "once" is proven), including after a `DATABASE_BUSY` manual retry; create, reset and reactivate assert `expectNoPopUp()` (create also after closing the one-time password dialog). Rerun: PASS.
2. **An unchanged `Izmeni podatke` save still shows its pop-up — PASS.** The edit dialog shows the text unconditionally on success. Test "confirms with the pop-up also a save that changed nothing" replies with the unchanged account and same stamp. Pass 1 manual step 4 reported matching by the user.
3. **A failed write shows no pop-up and its error stays — PASS.** `show` is called only after the awaited write succeeds; failure tests in the four dialog files assert the existing error text and `expectNoPopUp()`. My mutation (unlock pop-up shown before the request) failed five unlock tests.
4. **Disappears after 5 s, earlier on ✕, stays while hovered or ✕ focused — PASS.** `PopUpItem` runs one timeout per non-paused period and keeps the remaining time. Fake-time tests check 4 999 ms visible / 5 000 ms gone, ✕ closes at once, and hover and focus each pause for 60 s and then run exactly the remaining time. My mutation (focus no longer pauses) failed the focus test. Real pointer hover: Pass 1 manual step 5, reported matching.
5. **Two quick writes stack newest on top — PASS** for order (stacking test; the list is kept newest first and rendered in a column). Visual stack: Pass 1 manual step 6 matched; the stack at the new Pass 2 placement is NOT VERIFIED (see verification gap).
6. **Focus not moved; region has `role="status"` — PASS.** `show` only updates state; tests assert the trigger keeps focus after one and two pop-ups. The region is always present with `role="status"` (tests find it by that role). Screen-reader announcement itself: NOT VERIFIED (no screen-reader test in any script).
7. **During `Provera sesije` none visible; after sign-out none remains — PASS.** `PopUpProvider` sits inside `.session-content`, which becomes `inert` and `aria-hidden` during the check; the check screen is a full-screen opaque layer at z-index 50 (`main.scss`, `.session-check`), above the pop-ups at 35. The provider unmounts with the private route tree; every clearing of private data in `AuthContext.tsx` goes through the anonymous state, which unmounts it. App-level tests cover both; my mutation that portals the region outside the session content failed the session-check test.

### Tests and verification

**What the tests prove:** exact texts and counts per write, absence after create, reset, reactivation, failures and the unchanged role save; timer, pause and resume at exact millisecond limits; stacking order; focus kept on appearance; focus return after a mouse click on ✕ (to the page, into an open dialog, and to the dialog's first control when the earlier control is gone); inert and hidden during the session check; removal on sign-out; which CSS placement rules apply with and without a side panel.

**What they do not prove:** real layout and placement (Pass 2), real pointer hover across browsers, and screen-reader announcements.

**Independently reproduced (in an isolated copy under the session scratchpad, `node_modules` linked from the real frontend):**

- The 9 slice test files: 149/149 PASS.
- `npx tsc -b`: PASS. `npx vite build` (output to a scratch folder, not `wwwroot`): PASS. `npx eslint .`: PASS. `check:api` not run: the slice changes no API contract.
- Full `npx vitest run`: 34 files, 604/604 PASS, 114 s.
- My mutations, each restored and checked by MD5: focus no longer pauses the timer (caught by 1 test); region portalled outside the session content (caught by the session-check test); role pop-up always shown (caught by the unchanged-role test); unlock pop-up shown before the request settles (caught by 5 tests).
- Backend check by reading `UserManagementService.cs`: saving the same single role returns the account without writing, so the version is unchanged and the role dialog's "same version → no pop-up" test matches real server behavior.

**Reported by the implementer, not independently confirmed:** the Pass 1 manual script (the user reported all 12 steps matching), Pass 1 and Pass 2 mutation runs.

**Required checks not run:** the Pass 2 placement script.

**Artifacts:** the scratch copy and build output were deleted; the `node_modules` link was removed first and the real `node_modules` checked intact. Through that link, Vite touched the ignored folder `TransportManager-fe/node_modules/.vite-temp` (now empty). No tracked or untracked project file changed (`git status` has the same 23 entries).

### Scope assessment

Within the slice. Necessary supporting work: `initialFocus` on dialog registration and `topDialogInitialFocus()` in the dialog layer, needed for the user-approved focus fallback after ✕; `docs/DESIGN.md` updates for the two user decisions and the changed placement. No driver or vehicle texts, no error pop-ups.

### Completion-report assessment

- Accurate: changed-file list (matches the diff plus untracked files), test descriptions, the Pass 2 full-run result (reproduced), Git state.
- Accurate interpretation, not listed under Decisions: unlock shows its pop-up also when the account was no longer locked. This is consistent with the design's accuracy rule, which suppresses pop-ups only when a message saying something was *changed* would be untrue, and is tested.
- Pass 1's "Remaining issues" (suite timeouts under load) is resolved by Pass 2's run and mine.
- Incomplete: Pass 2's handoff required the placement script result before review; none is recorded.

### Handoff

Ready to accept and proceed, after the Pass 2 placement script (steps 4–9) is run and matches. If any step does not match, return to implementation for the placement only.

#### Commit proposal — Slice 08, Review 1

Include:

```
TransportManager-fe/src/components/ChangeUserRoleDialog.test.tsx
TransportManager-fe/src/components/ChangeUserRoleDialog.tsx
TransportManager-fe/src/components/CreateUserDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.test.tsx
TransportManager-fe/src/components/DeactivateUserDialog.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/components/DialogLayer.tsx
TransportManager-fe/src/components/DialogLayerDefinition.ts
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.tsx
TransportManager-fe/src/components/ReactivateUserDialog.test.tsx
TransportManager-fe/src/components/ResetUserPasswordDialog.test.tsx
TransportManager-fe/src/components/SessionLifetimeMonitor.tsx
TransportManager-fe/src/components/UnlockUserDialog.test.tsx
TransportManager-fe/src/components/UnlockUserDialog.tsx
TransportManager-fe/src/context/PopUpContext.test.tsx
TransportManager-fe/src/context/PopUpContext.tsx
TransportManager-fe/src/context/PopUpContextDefinition.ts
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/styles/popUpStyles.test.ts
TransportManager-fe/src/test/popUps.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/08-success-pop-ups-on-user-list.implementation.md
docs/features/ui-restyle/slices/08-success-pop-ups-on-user-list.review.md
```

Do not include: the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` (overwritten by the implementer's `npm run build`), any `backup-slice08` or `backup-slice08b` folder if still present. Nothing unexpected found.

Suggested message:

```
feat(ui-restyle): confirm successful user-list writes with a pop-up

Adds shared success pop-ups (bottom centre, full width on narrow screens,
newest on top, 5 s with pause on hover or focus, role="status") inside the
private session content, and shows them after editing a profile, changing
a role (not for the unchanged role), deactivating and unlocking an account.
```

## Review 1 addendum - 2026-12-10 - user's reports after Review 1

Added after Review 1; the entry above is unchanged. Base and HEAD unchanged (`366b3e20060d20b5317013e63aa2b53af456864d`), no code change since Review 1.

- **Verification gap "Pass 2 placement not checked in a browser": closed.** Dejan reported that all 11 steps of the Pass 2 placement script matched, including the sizes 1280, 861, 390 and 320 px wide. Placement (criterion 5's visual stack at the new placement included) now rests on that user-reported manual run; not independently reproduced by the reviewer.
- **Open decision "Connection notice can cover the pop-ups": decided.** Dejan accepts that, while a session warning is shown, the connection notice can cover the pop-ups. No change.
- **Optional improvement "unlock busy-database test without pop-up assertions": declined.** Dejan chose to skip it. Not to be raised again.

Remaining limitation: the screen-reader announcement through the `role="status"` region is still NOT VERIFIED (no screen-reader check in any script); this does not block.

Verdict stays **ACCEPT**. Handoff: ready to accept and proceed. The commit proposal of Review 1 stands unchanged (it already lists this review record).
