# Slice 05 — Open a blocked button's reason on a tap: review record

## Review 1 - 2026-11-26 - CHANGES REQUIRED

- Base commit: `7002abf3a3c7835700bd64a93a86419e4bb3377f` (`master`); HEAD: the same commit (nothing committed). Reviewed: the uncommitted working tree on `claude/ui-restyle-tap-opened-reason-bubble`.
- Implementation record reviewed: Pass 2 (correction, record only), which covers the Pass 1 code.
- User-supplied manual evidence: steps 15a–15l (the replacement for Pass 1 step 15) all passed, backup restored. In 15f the `Novi korisnik` bubble opened on the right. In 15i, in the narrower window, it opened on the left, fully visible; one click kept it open and a second click closed it. The user noted that step 15h (setting the window width) was hard to follow: there were several ways to set the width and no exact target. No change is needed for this slice.

### Verdict

**CHANGES REQUIRED.** The slice works on every acceptance criterion, and lint, build and the full test suite pass on the final code. One confirmed defect contradicts the mouse rule the user decided for this slice. After a click keeps bubble A open and the mouse then hovers button B (whose bubble replaces A's), A's "kept open by a click" state is never cleared. From then on, a plain hover on A keeps A's bubble open after the mouse leaves, and a click on A closes it instead of keeping it. The fix is small: clear that state whenever the bubble closes, and add a test for this order of events.

Real-browser behaviour is verified only through the user's manual runs: the Pass 1 script and steps 15a–15l. jsdom (the simulated browser the tests run in) does no layout and only approximates `:focus-visible`, the browser rule that marks focus as coming from the keyboard.

### Findings

#### Required

1. **P3 — Defect: a bubble reopened by hover stays open after the mouse leaves, once another bubble has taken over from a clicked one.**
   - Requirement: `docs/DESIGN.md`, "Application look and navigation", "Row actions in lists", "Mouse and keyboard" (decided for this slice): hover shows the bubble, a mouse click keeps it open after the pointer leaves, a second click closes it, and hover ends after about 0.15 s.
   - Where: `TransportManager-fe/src/utils/useReasonBubble.ts`. The `pinned` ref (meaning "opened by a click") is cleared only in `hide()`. When another bubble opens, the shared store changes the open bubble directly (`setOpenBubble`), so the replaced bubble's `pinned` stays `true`.
   - Scenario, with the mouse on the user list:
     1. Click `Promeni ulogu` on your own row. Its bubble opens and stays after the mouse leaves.
     2. Hover `Deaktiviraj`. Its bubble opens and the first one closes.
     3. Move away. The `Deaktiviraj` bubble closes.
     4. Hover `Promeni ulogu` again, then move away.
   - Expected: the bubble closes about 0.15 s after the mouse leaves, because it was opened by hover only. Actual: it stays open until a click elsewhere, Escape, or a scroll. Clicking `Promeni ulogu` at that point closes the bubble instead of keeping it open.
   - Evidence: I ran a temporary test in an isolated copy (click A, leave, hover B, leave, hover A, leave), and A's bubble was still visible after 250 ms. A control test (hover B, leave, without the earlier click) passed. Adding one line to the copy that clears `pinned` whenever the bubble is not open made the probe pass, together with all 13 existing `RuleBlockedButton` tests. The temporary test and the change were removed. Touch is not affected, because a tap on another button first fires a press outside the first one, which calls `hide()`.
   - Smallest correction: the bubble must forget that a click kept it open whenever it closes for any reason, including being replaced by another bubble. Add a permanent test for the sequence above that fails without the fix.

2. **P3 — Verification gap: no test fails if focus from a mouse or touch input opens the bubble.** The implementer disclosed this.
   - Requirement: "Mouse and keyboard": focus opens the bubble only when it comes from the keyboard.
   - Evidence: a deliberate break that makes any focus open the bubble left every test passing (Pass 1 mutation results). In this design a tap or click ends with the bubble open either way, so the rule matters only when a script moves focus onto a blocked button after mouse or touch input. jsdom treats script focus as keyboard focus, so it cannot reproduce that faithfully.
   - Covered so far by: the user's manual taps (Pass 1 steps 11–14 in DevTools touch emulation: one tap opens, a second tap closes). This is non-blocking for this slice. If a later slice moves focus onto a blocked button by script (for example when a dialog closes), check that case manually there.

#### Open decisions

None.

#### Optional improvements

- The effect that registers the closing listeners (press elsewhere, Escape, scroll, resize) has no dependency list. It removes and re-adds all four listeners on every render while a bubble is open. This is correct but slightly wasteful. Not required.
- The manual script's window-width step (15h) offered several ways to set the width without one exact target. Future scripts could give one concrete method, as the user noted.

### Acceptance criteria

1. **Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — PASS.** Implementation: `RuleBlockedButton` sends a blocked click to `toggle` and never to `onClick`. Tests: the touch-pointer tap tests in `RuleBlockedButton.test.tsx` and the user-list tap test in `UsersPage.test.tsx`, which also checks that no dialog opens and no request is sent. Manual: Pass 1 steps 11–14 and 15j passed.
2. **Opening a second bubble closes the first — PASS.** Implementation: one shared store holds the single open bubble. Tests: the one-at-a-time test (by tap and by hover) and the user-list tap test. Manual: Pass 1 step 8. Limitation: the defect above concerns what the replaced bubble does when it is opened again, not this criterion.
3. **A tap elsewhere, Escape, and moving focus away close the bubble — PASS.** Tests: separate tests for a tap elsewhere (including a press that does not move focus, as on iOS), Escape, and focus leaving. Pass 1 mutation runs showed each of these tests fails when its rule is broken. Manual: Pass 1 steps 9, 10 and 14.
4. **Hover and keyboard focus still show the reason as before — PASS.** Tests: the hover test, the keyboard test and the updated user-list Escape test. Manual: Pass 1 steps 3–5 and 10. Limitation: the hover-after-takeover defect above.
5. **A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — PASS.** Implementation: the bubble uses `position: fixed` and is placed by `placeReasonBubble`: preferred side, then the other side, then below, then above. A search of the styles found no `transform`, `filter`, `will-change`, `contain` or `perspective` on any ancestor of the table that would trap a fixed element; only the narrow-screen side menu uses `transform`. Tests: the placement unit tests (including the exact 8 px margin) and the component placement test. Manual: Pass 1 step 12 (not clipped at the table's right edge), and the user's steps 15f (right side when there is room) and 15i (left side in a narrow window, fully visible).
6. **A button waiting for the server still uses `disabled` and shows no bubble — PASS.** Implementation: `blocked = blockedReason !== null && !disabled`. Tests: the component's disabled test and the existing user-list test for a disabled button. Manual: Pass 1 step 19.

### Tests and verification

- **What the tests prove:** the tap toggle with a real touch pointer type, one bubble at a time, the four ways to close, Enter and Space keeping the bubble open, the hover delay, scroll and resize closing it, the exact placement rules, and that a disabled button has no bubble. Assertions are on what a user would see or what reaches the server, not on internal state.
- **What they do not prove:** a bubble's behaviour when it is opened again after another bubble took over (finding 1); the keyboard-only focus rule (finding 2); real layout and clipping, which are covered only manually.
- **Independently reproduced** (isolated copy in the session scratchpad, `node_modules` linked from the repository, run from an upper-case `C:` path):
  - `npm run lint`: PASS.
  - `npm run build`: PASS, including the API type check and the TypeScript check.
  - `npx vitest run`: PASS, 28 files and 525 tests, 72 s, no timeouts.
  - Two temporary probe test files and one temporary code change, all removed afterwards.
- **Implementer-reported, not independently confirmed:** the 11 Pass 1 mutation runs, and the 182 s test run with one timeout in `SessionLifetimeMonitor.test.tsx`, a file this slice does not touch. It did not repeat in my run.
- **Manual checks:** Pass 1 steps 1–14 and 16–20 were reported passed by the user in Pass 2. Steps 15a–15l were reported passed by the user in this review request. I did not run either myself.
- **Artifacts:** the build in the copy wrote its output under the copy, not to the repository's `wwwroot`. Vitest may have updated its ignored cache inside the shared `node_modules`. The copy was deleted after removing the dependency link first. `git status --untracked-files=all` is unchanged from the start of the review, apart from this record.

### Scope assessment

The change stayed within the slice. It replaces the shared blocked-button component's tooltip with the new hook, adds the placement function, styles and tests, and records the user's three decisions for this slice in `docs/DESIGN.md`. `UsersPage.tsx` is unchanged. The `Još` menu, the `Neaktivno` and `Neaktivan` labels, and the narrow-screen cards were not touched. No scope creep.

### Completion-report assessment

- Accurate: the changed-file list matches `git status`; the test descriptions match the test files; lint, build and tests pass on the final code; the scope check and Git state are correct.
- Disclosed honestly: the untested keyboard-only focus rule and the slow, once-failing full run.
- Corrected in Pass 2: Pass 1 manual step 15 could not be carried out. The Pass 2 replacement is now confirmed by the user.
- Not caught: the defect in finding 1. No test or manual step clicks one bubble, hovers another, and then hovers the first again.

### Handoff

Return to implementation (correction pass) with exactly this correction:

- In `TransportManager-fe/src/utils/useReasonBubble.ts`, make a bubble forget that a click kept it open whenever it closes for any reason, including when another bubble replaces it.
- Add a permanent test, in `RuleBlockedButton.test.tsx`, for: click A, leave, hover B, leave, hover A, leave. A must close, and the test must fail without the fix.
- Rerun lint, build and the full frontend tests.

No manual retest is needed beyond optionally repeating the four-step scenario in finding 1 with the mouse.

## Review 2 - 2026-11-26 - CHANGES REQUIRED

- Base commit: `7002abf3a3c7835700bd64a93a86419e4bb3377f` (`master`); HEAD: the same commit (nothing committed). Reviewed: the uncommitted working tree on `claude/ui-restyle-tap-opened-reason-bubble`.
- Implementation record reviewed: Pass 3 (correction after Review 1).
- User-supplied manual evidence: all 16 steps of the Pass 3 manual script passed (mouse hover and clicks, the Review 1 sequence, and the touch taps in DevTools touch emulation). The build in `wwwroot` (22:32) is newer than the last code change (22:31), so the user tested the final code.

### Verdict

**CHANGES REQUIRED.** The Review 1 defect is fixed, every acceptance criterion passes, and lint, build and all 527 tests pass on the final code. One small gap remains: the rule the user confirmed in Pass 3, "a pen tap behaves like a finger tap", has no test. When I changed the code so a pen tap is ignored like a mouse click, every test still passed. A test for it is easy to write (I confirmed one works), so it is a required finding under the review rules. The code itself is correct.

Real-browser behaviour (layout, real touch and mouse events) is verified only through the user's manual runs. No manual step used a pen.

### Findings

#### Required

1. **P3 — Verification gap: no test fails if a pen tap is treated like a mouse click.**
   - Requirement: `docs/DESIGN.md`, "Application look and navigation", "Row actions in lists", "Mouse and keyboard" (confirmed by the user in Pass 3): "a pen tap behaves like a finger tap", so a pen tap opens and closes the bubble.
   - Where: `TransportManager-fe/src/utils/useReasonBubble.ts`, in `toggle`: only a click after a `mouse` press is ignored. `TransportManager-fe/src/components/RuleBlockedButton.test.tsx` has tests for a finger and a mouse, none for a pen.
   - Evidence: in an isolated copy I changed the check to ignore clicks after a `pen` press as well. All 92 tests in `RuleBlockedButton.test.tsx` and `UsersPage.test.tsx` still passed. user-event cannot simulate a pen (`Trying to access pointer "pen" which does not exist`), but a temporary test that sends a pointer press with `pointerType: "pen"` followed by a click (`fireEvent.pointerDown`, then `fireEvent.click` with `detail: 1`), twice, passed on the current code and failed on the changed code. The probe and the change were removed.
   - Smallest correction: add one permanent test in `RuleBlockedButton.test.tsx`: a pen tap opens the bubble, a second pen tap closes it, and the action never runs. It must fail when pen presses are ignored like mouse presses.

#### Open decisions

None.

#### Optional improvements

- The implementation record says a click with no pointer press before it (as some screen readers send) "behaves as before", that is, it toggles the bubble. No test covers this; when I made such a click be ignored like a mouse click, all tests passed. The design record does not set this rule, so a test is not required, but one would protect screen-reader users.
- Still open from Review 1: the effect that registers the closing listeners has no dependency list, so it re-registers them on every render while a bubble is open. Correct, not required.

### Acceptance criteria

1. **Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — PASS.** Implementation: `toggle` toggles on a click after a touch press and never calls the action. Tests: the tap tests and the user-list tap test (no dialog, no request), rerun and passed. Manual: Pass 3 steps 12–14. Limitation: pen taps are not tested (finding 1).
2. **Opening a second bubble closes the first — PASS.** Tests: the one-at-a-time test and the user-list tap test. Manual: Pass 3 steps 8 and 15.
3. **A tap elsewhere, Escape, and moving focus away close the bubble — PASS.** Code unchanged since Review 1; tests rerun and passed.
4. **Hover and keyboard focus still show the reason as before — PASS.** Tests: hover, keyboard, and the two new mouse tests. My checks: making a mouse click act like a tap is caught by "changes nothing on a mouse click"; not clearing the "kept open" mark when another bubble takes over is caught by "forgets a tap that kept it open…". Manual: Pass 3 steps 3–11, including the Review 1 sequence (steps 7–11).
5. **A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — PASS.** Placement code and styles unchanged since Review 1 (file times are before Review 1); Pass 1 step 12, steps 15a–15l, and Pass 3 step 13.
6. **A button waiting for the server still uses `disabled` and shows no bubble — PASS.** Unchanged; the disabled test reran and passed.

### Tests and verification

- **What the tests prove:** everything listed in Review 1, plus that a mouse click neither keeps nor closes a bubble, and that a bubble replaced by another forgets that a click or tap kept it open (both the Review 1 sequence and the touch-laptop variant).
- **What they do not prove:** pen taps (finding 1); clicks without a pointer press (optional improvement); the keyboard-only focus rule (accepted gap from Review 1); real layout and real browser events, covered only manually.
- **Independently reproduced** (isolated copy in the session scratchpad, `node_modules` linked from the repository, run from an upper-case `C:` path):
  - `npm run lint`, `tsc -b`, `check:api`: PASS.
  - `vite build`: PASS.
  - `npx vitest run`: PASS, 28 files and 527 tests, 120 s, no timeouts.
  - Four code-break checks on `useReasonBubble.ts`, each running `RuleBlockedButton.test.tsx` and `UsersPage.test.tsx` (92 tests), with the file restored and compared after each: mouse click acts like a tap (caught, 1 test failed); "kept open" mark never cleared on replacement (caught, 1 test failed); pen treated like a mouse (not caught); click without a press treated like a mouse click (not caught).
  - Two temporary pen probe tests; the second worked as described in finding 1. Both removed.
- **Implementer-reported, not independently confirmed:** the M3 and M4 mutation runs (my checks reproduce M1 and M2), and the 151 s run.
- **Manual checks:** the Pass 3 script, all 16 steps, reported passed by the user. I did not run it.
- **Artifacts:** the build in the copy wrote under the copy, not to the repository's `wwwroot`. Vitest may have updated its ignored cache inside the shared `node_modules`. The copy was deleted after removing the dependency link first. `git status --untracked-files=all` is unchanged from the start of the review, apart from this record.

### Scope assessment

Pass 3 stayed within the correction: the mouse rule, the cleared "kept open" mark, their tests, and the design record of the user's decisions (mouse click, pen). No scope creep.

### Completion-report assessment

- Accurate: the changed files (only the hook, its test and `docs/DESIGN.md` changed after Review 1), the test descriptions, the passing checks, the Git state, and the statement that the manual script was not yet run.
- Incomplete: the mutation set had no pen check, so the record does not say that the pen rule is untested.
- Unsupported: "a click with no preceding pointer press … behaves as before" is true in the code but has no test.

### Handoff

Return to implementation (correction pass) with exactly this correction:

- In `TransportManager-fe/src/components/RuleBlockedButton.test.tsx`, add a test: a pen tap (`fireEvent.pointerDown` with `pointerType: "pen"`, then `fireEvent.click` with `detail: 1`) opens the bubble, a second pen tap closes it, and the action never runs. Show that it fails when pen presses are ignored like mouse presses.
- Rerun lint, build and the full frontend tests.

No code change and no manual retest are needed.

## Review 3 - 2026-11-26 - ACCEPT

- Base commit: `7002abf3a3c7835700bd64a93a86419e4bb3377f` (`master`); HEAD: the same commit (nothing committed). Reviewed: the uncommitted working tree on `claude/ui-restyle-tap-opened-reason-bubble`.
- Implementation record reviewed: Pass 4 (correction after Review 2, tests only).
- User-supplied manual evidence: none new. Pass 4 changes no application code, so the earlier manual results (Pass 1 script, steps 15a–15l, Pass 3 script) still describe the code.

### Verdict

**ACCEPT.** The one required finding from Review 2 is fixed: a new test fails when a pen tap is treated like a mouse click. The optional test the user asked for (a click with no pointer press before it, as some screen readers send) is also there and also fails when that rule is broken. No application code changed. Lint, build and all 529 tests pass on the final code in my own run.

Limits that remain, none blocking: real layout and real browser events are verified only through the user's manual runs; no one has tried a pen on a real device; and no test fails if focus from a mouse or touch opens the bubble (accepted in Review 1, because jsdom, the simulated browser the tests use, treats focus set by a script as keyboard focus).

### Findings

#### Required

None.

#### Open decisions

None.

#### Optional improvements

- Still open from Reviews 1 and 2, and skipped by the user in Pass 4: the effect that registers the closing listeners (press elsewhere, Escape, scroll, resize) has no dependency list, so it re-registers them on every render while a bubble is open. Correct; not required.

### Acceptance criteria

1. **Tapping a blocked button shows its reason; tapping it again hides it; the action never runs — PASS.** Implementation: `toggle` in `TransportManager-fe/src/utils/useReasonBubble.ts` ignores only a click that follows a mouse press; a finger tap, a pen tap and a click with no press toggle the bubble; `RuleBlockedButton` never calls the action while blocked. Tests: finger tap tests, the new pen test, the new no-press test, and the user-list tap test (no dialog, no request). My break checks: ignoring pen taps fails the pen test; ignoring clicks with no press fails the no-press test. Manual: Pass 3 steps 12–14. Limitation: no pen on a real device.
2. **Opening a second bubble closes the first — PASS.** Unchanged since Review 2; tests rerun and passed. Manual: Pass 3 steps 8 and 15.
3. **A tap elsewhere, Escape, and moving focus away close the bubble — PASS.** Unchanged; tests rerun and passed. Manual: Pass 1 steps 9, 10 and 14.
4. **Hover and keyboard focus still show the reason as before — PASS.** Unchanged; tests rerun and passed. Manual: Pass 3 steps 3–11. Limitation: the accepted focus-source gap above.
5. **A bubble near the edge of the scrolling table is fully visible and opens on the other side when there is no room — PASS.** Placement code and styles unchanged since Review 1 (file times 13:25–13:29). Manual: Pass 1 step 12, steps 15a–15l, Pass 3 step 13.
6. **A button waiting for the server still uses `disabled` and shows no bubble — PASS.** Unchanged; the disabled test reran and passed. Manual: Pass 1 step 19.

### Tests and verification

- **What the new tests prove:** a pen press followed by a click opens the bubble, a second one closes it, and the action never runs; the same for a click with no press. Both send the events directly (`fireEvent`), because user-event cannot simulate a pen; this is the event order a browser sends for a tap.
- **What they do not prove:** a real pen or a real screen reader; real layout; the focus-source rule (accepted gap).
- **Independently reproduced** (isolated copy in the session scratchpad, `node_modules` linked from the repository, run from an upper-case `C:` path):
  - `npm run lint`: PASS.
  - `npm run build` (API type check, TypeScript check, Vite build): PASS. The bundle names (`index-BA2c2Rq1.js`, `index-CTdZYvO4.css`) are the same as in the repository's `wwwroot` (built 23:11), so that build matches the current code.
  - `npx vitest run`: PASS, 28 files and 529 tests, 129 s, no timeouts.
  - Two code-break checks on `useReasonBubble.ts`, each running `RuleBlockedButton.test.tsx` and `UsersPage.test.tsx` (94 tests), file restored and checked by hash after each: pen tap ignored like a mouse click (caught, only the pen test failed); click with no press ignored (caught, only the no-press test failed). These reproduce the implementer's M5 and M6.
- **Hook file time:** `useReasonBubble.ts` was saved at 23:10, after Review 2 (22:59), although Pass 4 changed no application code. Pass 4 restored the file from a copy after its break checks, which explains the time. The content matches the code Review 2 described, and the copy I tested was byte-identical to the repository file.
- **Implementer-reported, not independently confirmed:** the 143 s full run in Pass 4.
- **Manual checks:** none needed for this pass.
- **Artifacts:** the build in the copy wrote under the copy, not to the repository's `wwwroot`. Vitest may have updated its ignored cache inside the shared `node_modules`. The copy and the saved hook copy were deleted, the dependency link first. `git status --untracked-files=all` is unchanged from the start of the review, apart from this record.

### Scope assessment

Pass 4 added two tests only: the required pen test and the optional no-press test the user approved. No scope creep. The whole slice stays within its scope as assessed in Reviews 1 and 2.

### Completion-report assessment

- Accurate: only `RuleBlockedButton.test.tsx` and the record changed in content; 17 tests in that file; the break checks M5 and M6 (reproduced); lint, build and the full run pass; Git state.
- Disclosed honestly: a first break-check attempt from a lower-case `c:` path printed no test results and was not counted; a pen has not been tried on a real device.
- Not mentioned: the hook file's newer save time from the restore (harmless, content unchanged).

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 05, Review 3

Include:

```
TransportManager-fe/src/components/RuleBlockedButton.tsx
TransportManager-fe/src/components/RuleBlockedButton.test.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/utils/reasonBubblePlacement.ts
TransportManager-fe/src/utils/reasonBubblePlacement.test.ts
TransportManager-fe/src/utils/useReasonBubble.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.implementation.md
docs/features/ui-restyle/slices/05-tap-opened-reason-bubble.review.md
```

Do not include: the ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` (overwritten by `npm run build`). Nothing unexpected is in the working tree.

Suggested commit message:

```
feat(ui-restyle): open a blocked button's reason on a tap

- a tap (finger or pen) toggles the reason bubble and runs nothing;
  a mouse click changes nothing, the mouse shows it on hover; Enter
  or Space keeps it open; one bubble is open at a time
- a tap elsewhere, Escape, focus leaving, a scroll that moves the
  button, and a resize close it; keyboard focus still opens it
- the bubble is fixed to the window, so the table's scroll area
  cannot clip it; it flips side, else opens below or above
- reusable hook for the later Neaktivno and Neaktivan labels
```
