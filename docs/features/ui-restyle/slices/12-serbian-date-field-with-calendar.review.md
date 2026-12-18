# Slice 12 — Enter dates in Serbian format with a calendar: review record

## Review 1 - 2026-12-18 - CHANGES REQUIRED

- Base commit: `1a2aa4c8ae3e3e58cb5b17d19dc68d5bc90d95e6` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Reviewed: implementation record Passes 1–3 (Pass 3 is the latest).
- Deferred by Dejan before the review, so not findings here: the 500 kB bundle-size warning (planned as route-level code splitting) and the time-zone conversion test that only fails a UTC mutation on a machine east of UTC.

### Verdict

**CHANGES REQUIRED.** The field, parsing, conversions, calendar, and placement work as the slice requires, and lint, build, and all 964 frontend tests pass when run independently. One defect remains. With the calendar open, if focus moves to the field's own text box (by clicking it or with Shift+Tab), Escape leaves the calendar open. Instead the side panel closes, and everything typed into the form is lost. The slice requires Escape to close the calendar without a change.

The real-browser parts (placement, clipping, 44 px touch sizes, browser focus) rest on Dejan's manual test results recorded in Passes 2 and 3, not on automated tests. That is the expected limit for layout behaviour.

### Findings

#### Required

**1. P2 Defect — Escape closes the side panel instead of the open calendar when focus is in the field's own text box**

- Requirement: "Escape or a press outside closes it without a change, and focus returns to the calendar button" (slice, "Calendar behaviour"; `docs/DESIGN.md`, "Date field", "Calendar placement").
- Scenario:
  1. In `Novo vozilo`, fill some fields.
  2. Click the calendar button of `Registracija ističe`.
  3. Click into the `Registracija ističe` text box to type instead. The calendar stays open, because a press inside the date field does not count as outside.
  4. Press Escape.
  - Expected: the calendar closes and the panel stays open with the typed data.
  - Actual: the calendar is not closed. Escape reaches the document, where the panel's Escape handler closes the whole panel and discards the typed data.
  - The same happens when Shift+Tab moves focus from the calendar back to the text box.
- Evidence:
  - `TransportManager-fe/src/components/DateField.tsx`: Escape is handled only in the calendar's `onKeyDown` (`onCalendarKeyDown`) and in the calendar button's `onKeyDown`. The `<input>` has no Escape handling. The wrapper's `onBlur` keeps the calendar open while focus stays inside the wrapper, which includes the text box.
  - `TransportManager-fe/src/components/Dialog.tsx`, lines 127–131: any Escape that reaches `document` calls the panel's `onEscape`, which is `onClose` in `CreateVehicleDialog` and `EditVehicleDialog`.
  - Confirmed with a temporary probe in an isolated copy, since removed. It rendered the field with a document `keydown` listener in place of the panel, opened the calendar, and moved focus to the text box (both by click and by Shift+Tab). After Escape the calendar was still open, and Escape reached the document, in both cases.
- Smallest correction boundary: inside `DateField`, while the calendar is open, Escape anywhere in the date field (text box included) closes the calendar and does not reach the panel. Or the calendar closes when focus moves to its own text box, so there is no open calendar left for Escape to miss. Either outcome meets the rule. Add a permanent test for the text-box case.

#### Open decisions

**P3 — A year below 0001 is accepted by the field but not by the API (NOT VERIFIED against the server)**

- Observed: `parseDateText` accepts any four-digit year, including `0000` (`01.01.0000` gives a valid local date for year 0). `dateTextToIso` then sends `0000-01-01`.
- Consequence: the backend's date type starts at year 1, so the request presumably fails as a malformed request. The user would then see the general form error instead of the field message. Not reproduced against the server.
- Decision needed: whether year `0000` should get the field's invalid-date message. The slice and `docs/DESIGN.md` only say "a four-digit year". Very low likelihood.

#### Optional improvements

None.

### Acceptance criteria

1. **Both vehicle date fields in create and edit are the shared field; no `<input type="date">` remains:** PASS. `VehicleFormFields.tsx` uses `DateField` for both. A search of `TransportManager-fe/src` outside tests finds no `type="date"`. The create-panel test checks `inputmode="decimal"` on both.
2. **A stored date shows as `dd.MM.yyyy.`; saving sends `yyyy-MM-dd`; an emptied field sends no date:** PASS. `toVehicleForm` and `toCreateVehicleRequest` in `vehicleForm.ts` use `isoToDateText` and `dateTextToIso`. Edit-panel tests check `20.12.2099.`, `null` for an emptied date, and `2099-07-01` for `1,7,2099`. The create-panel test sends Serbian-typed dates.
3. **The five accepted forms mean 5 March 2027 and are rewritten as `05.03.2027.` on leaving:** PASS. Parser tests and `DateField` tests type each form, press Tab, and check the rewrite and the saved value.
4. **The four invalid forms show the single message on `Sačuvaj`; text kept; no request; live clearing:** PASS. `DateField` tests check each form; the create-panel test checks 0 POST requests. Live clearing is tested for a valid date and for emptying. My mutation removing the validation rule failed 8 tests.
5. **Empty field is valid, with placeholder and accessible description `npr. 20.12.2026.`:** PASS. Field test (placeholder, `toHaveAccessibleDescription`, saves empty). The style test computes contrast from the compiled CSS. Real rendering: Dejan's manual step 8 (reported pass).
6. **`inputmode="decimal"`:** PASS (attribute). The real phone keyboard was optional and skipped.
7. **Calendar button names `Izaberi datum: {label}`, hover text `Izaberi datum`:** PASS. Field and panel tests.
8. **Latin Serbian names, Monday first:** PASS. The field test checks `decembar 2026` and `pon` … `ned`. The bundle contains `decembar` and no Cyrillic month name.
9. **Opens on the field's month with its day chosen, otherwise on the current month, without changing the text:** PASS. Field tests, with the device date fixed for the current-month case.
10. **Choosing a day fills and closes; Escape and a press outside close without change and return focus to the button:** FAIL. Choosing, a press outside (including on the panel container after the Pass 2 fix), and Escape from inside the calendar work and are tested; my mutation of the panel-container rule failed 3 tests. But Escape while the calendar is open and focus is in the field's own text box does not close the calendar and closes the panel instead (finding 1).
11. **Opens above when there is no room below, not clipped by the panel, stays on screen:** PASS. The placement unit tests cover below, above, the exact 1 px boundary, the right edge, the left margin, centring on 320 px, and a too-short window. The style test checks `position: fixed`. The panel's `transform` applies only during its slide-in animation, so it cannot re-base the fixed calendar once it is open. Real rendering rests on Dejan's manual results (Pass 2 and 3), not independently reproduced.
12. **Exact versions, bundled into the build:** PASS. `package.json` pins `date-fns` `4.4.0` and `react-day-picker` `10.0.3`. The lock file adds only those and `@date-fns/tz`. My build's output contains `Idite na sledeći mesec` and `rdp-day_button`, and its CSS has no external URL.
13. **Existing vehicle form tests pass, adjusted only for the new field:** PASS. The diff against the base changes only the two `type="date"` checks, the typed date format, and the two expected stored values. All other changes are added tests.

### Tests and verification

- What the tests prove: parsing and rejection rules, the normal form, both conversions, every field behaviour from the slice in jsdom, the placement math at exact boundaries, the compiled CSS rules (fixed position, placeholder contrast, 44 px on coarse pointers only), and the narrowed `takesFocusOnPress` rule for the date field and the `Još` menu.
- What they do not prove:
  - real layout, clipping, and the 44 px sizes in a browser;
  - real browser focus after a mouse press;
  - the phone keyboard;
  - Escape from the field's own text box while the calendar is open (finding 1).
- Independently reproduced, in an isolated copy of `TransportManager-fe` in the session scratchpad (with a copy of the backend's OpenAPI document next to it):
  - `npm run lint`: PASS.
  - `npm run build`: PASS. Main JS 584.66 kB (deferred warning). The build wrote only into the copy's own `TransportManager-be/TransportManager.Api/wwwroot/`.
  - `npx vitest run`: PASS, 52 files, 964 tests, 193 s reported (197 s wall time). A file-size scan I started was still reading `node_modules` during part of this run, which may explain the longer time.
  - Two mutations, each run on the targeted test files, with files restored and checked by hash:
    - `takesFocusOnPress` counting negative `tabindex` again: 3 tests failed (helper, date field, `Još` menu).
    - The date validation rule removed: 8 tests failed.
  - One temporary probe for finding 1, deleted afterwards.
- Implementer-reported, not independently confirmed: the manual browser script (Pass 1 steps and Pass 2 retest, results recorded in Passes 2 and 3) and the implementer's own mutations.
- Required checks not run: the optional real-phone step (skipped by Dejan, allowed by the slice).
- Artifacts: everything was created in the scratchpad copy and deleted afterwards. The repository's working tree, its ignored `wwwroot/`, and `node_modules` were not touched; `git status` is unchanged.

### Scope assessment

The work stayed within the slice. Necessary supporting work:

- `takesFocusOnPress` was moved into `focusables.ts` so that the date field reuses it.
- The Pass 2 fix to that helper and to the `Još` menu's focus hold. This was needed because both shared the same defect with the side panel. It changed the `Još` menu's behaviour only for presses on containers that only code can focus, and a test covers it.
- The one-sentence `docs/DESIGN.md` update records the press-outside decision that Dejan approved.

No API, trip, expense, or expiry-warning change.

### Completion-report assessment

- Accurate:
  - the changed-file list, matching `git status`;
  - the dependency versions;
  - the description of the tests;
  - the pre-existing test changes;
  - the lint, build, and test results, reproduced with the same counts;
  - the mutation claims I repeated in similar form;
  - the deferred limitations;
  - the Git state.
- The step-17 arithmetic in the Pass 2 script is correct: 1000 − 600 = 400 px below the field, less the 6 px gap and 8 px margin = 386 px, more than the 330 px calendar.
- Overstated: criterion 10 is reported as PASS in Pass 3. Escape is covered only when focus is inside the calendar or on its button, not in the field's own text box (finding 1).

### Handoff

Return to implementation with one correction: while the calendar is open, Escape with focus in the field's own text box must close the calendar without reaching the side panel. Alternatively, the calendar closes when focus moves to its text box. Add a permanent test that fails on the current code. Then run lint, the date-field and vehicle-panel tests, and the full suite, and repeat manual retest step 3 (Escape) with focus first moved into the text box.

## Review 2 - 2026-12-18 - CHANGES REQUIRED

- Base commit: `1a2aa4c8ae3e3e58cb5b17d19dc68d5bc90d95e6` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Reviewed: implementation record Passes 4 and 5 (Pass 5 is the latest), with the whole slice re-checked by the full test suite. Parts that Passes 4 and 5 did not change rest on Review 1's inspection.
- Deferred by Dejan before the review, so not findings here: the 500 kB bundle-size warning (planned as route-level code splitting) and the time-zone conversion test that only fails a UTC mutation on a machine east of UTC.

### Verdict

**CHANGES REQUIRED**, for one missing test only. Review 1's defect is fixed: with the calendar open, Escape anywhere in the date field, the text box included, now closes only the calendar, and permanent tests cover it. The year `0000` decision is implemented and tested. Lint, the build, and all 968 frontend tests pass when run independently.

The missing test: with the calendar closed, Escape in a date field must still close the side panel, as everywhere else in the panel. The current code does this, and my temporary probe and Dejan's retest step 8 confirm it. But if the code's "only while the calendar is open" check were dropped, Escape in a date field would never close the panel, and no test would fail.

The real-browser parts (placement, clipping, 44 px touch sizes, browser focus) rest on Dejan's manual results recorded in Passes 2, 3, and 5, not on automated tests. That is the expected limit for layout behaviour.

### Findings

#### Required

**1. P3 Verification gap — no test that Escape in a date field with the calendar closed still closes the side panel**

- Requirement: Pass 4 moved Escape handling onto the whole date field. The new sentence in `docs/DESIGN.md` ("Date field", "Calendar placement") limits the field's handling of Escape to "while the calendar is open", so the panel's normal Escape rule must still apply otherwise. Pass 4 claims "With the calendar closed, Escape still reaches the panel, as before."
- Evidence:
  - `TransportManager-fe/src/components/DateField.tsx`, `onFieldKeyDown`: the only thing that lets Escape through to the panel is `|| !open` in its first `if`.
  - My mutation, which removed `|| !open`, made Escape in a date field always stop at the field. `DateField.test.tsx`, `dateText.test.ts`, `CreateVehicleDialog.test.tsx`, `EditVehicleDialog.test.tsx`, and `Dialog.test.tsx` all still passed (135 tests).
  - A temporary probe test in `CreateVehicleDialog.test.tsx` (open `Novo vozilo`, click into `Registracija ističe`, press Escape, expect the panel to close) passed on the current code and failed with the mutation. It was removed afterwards.
  - Manual coverage exists: Dejan's Pass 4 retest step 8, passed (Pass 5).
- Smallest correction boundary: add one permanent test, at the panel level or in `DateField.test.tsx` with a document listener, showing that with the calendar closed, Escape pressed with focus in the date field closes the panel (or reaches the document). It must fail when `|| !open` is removed. No production code change is needed.

#### Open decisions

None. Review 1's open decision on year `0000` was resolved by Dejan and is implemented (Pass 4).

#### Optional improvements

None.

### Acceptance criteria

1. **Both vehicle date fields in create and edit are the shared field; no `<input type="date">` remains:** PASS. Unchanged since Review 1. A search of `TransportManager-fe/src` outside tests again finds no `type="date"`.
2. **A stored date shows as `dd.MM.yyyy.`; saving sends `yyyy-MM-dd`; an emptied field sends no date:** PASS. Unchanged since Review 1; tests green.
3. **The five accepted forms mean 5 March 2027 and are rewritten as `05.03.2027.` on leaving:** PASS. Unchanged; tests green.
4. **The four invalid forms show the single message on `Sačuvaj`; text kept; no request; live clearing:** PASS. `01.01.0000` is now also rejected with the same message (`dateText.ts`: `year < 1`). My mutation allowing year 0 failed 2 tests (`dateText.test.ts` and `DateField.test.tsx`).
5. **Empty field is valid, with placeholder and accessible description `npr. 20.12.2026.`:** PASS. Unchanged.
6. **`inputmode="decimal"`:** PASS (attribute). The optional real-phone step was skipped by Dejan.
7. **Calendar button names `Izaberi datum: {label}`, hover text `Izaberi datum`:** PASS. Unchanged.
8. **Latin Serbian names, Monday first:** PASS. Unchanged.
9. **Opens on the field's month with its day chosen, otherwise the current month, text unchanged:** PASS. Unchanged.
10. **Choosing a day fills and closes; Escape and a press outside close without change and return focus to the button:** PASS. One Escape handler on the whole field (`onFieldKeyDown`) closes the open calendar and stops Escape. Focus goes to the button from inside the calendar, and stays in the text box when Escape is pressed there, as Dejan decided and `docs/DESIGN.md` now records. New tests cover the text box reached by a click and by Shift+Tab, each with a document listener standing in for the panel. My mutation removing `stopPropagation` failed 4 tests. My mutation leaving focus inside the calendar after Escape failed 2 tests. Real browser: Dejan's Pass 4 retest steps 5–7, passed (Pass 5). The related gap with the calendar closed is finding 1. It concerns the panel's Escape rule, not this criterion.
11. **Opens above when there is no room below, not clipped, stays on screen:** PASS. Unchanged since Review 1; real rendering rests on Dejan's manual results.
12. **Exact versions, bundled into the build:** PASS. `package.json` still pins `date-fns` `4.4.0` and `react-day-picker` `10.0.3`; my build succeeded.
13. **Existing vehicle form tests pass, adjusted only for the new field:** PASS. Passes 4 and 5 changed no pre-existing test; they only added cases. Full suite green.

### Tests and verification

- What the new tests prove: with the calendar open, Escape from inside the calendar, and from the text box reached by a click or by Shift+Tab, closes only the calendar, keeps the text, puts focus where the design says, and never reaches the document. Year `0000` is rejected with the field message and nothing is saved.
- What they do not prove:
  - that Escape still closes the panel when the calendar is closed (finding 1);
  - real layout, clipping, touch sizes, real browser focus, and the phone keyboard (manual only, as in Review 1).
- Independently reproduced, in an isolated copy of `TransportManager-fe` in the session scratchpad (with a copy of the backend's OpenAPI document next to it):
  - `npm run lint`: PASS.
  - `npm run build`: PASS. Main JS 584.66 kB (deferred warning). It wrote only into the copy's own `TransportManager-be/TransportManager.Api/wwwroot/`.
  - `npx vitest run`: PASS, 52 files, 968 tests, 176 s reported (182 s wall time).
  - Four mutations, each run on the five test files named in finding 1, with files restored and checked by hash:
    - Escape stopped even with the calendar closed: no test failed (finding 1).
    - `stopPropagation` removed: 4 tests failed.
    - Year 0 accepted: 2 tests failed.
    - Escape inside the calendar closes without moving focus to the button: 2 tests failed.
  - One temporary probe test for finding 1, removed afterwards.
  - Setup note: the first copy excluded every folder named `dist`, including those inside `node_modules`, and lint failed on missing modules. I copied `node_modules` again in full before the runs above. That failure was in my setup, not in the slice.
- Implementer-reported, not independently confirmed: Dejan's manual retest of Pass 4 (10 of 10 steps passed, recorded in Pass 5) and the implementer's runs of the new tests before the fix.
- Required checks not run: the optional real-phone step (skipped by Dejan, allowed by the slice).
- Artifacts: everything was created in the scratchpad copy and deleted afterwards. The repository's working tree, its ignored `wwwroot/`, and `node_modules` were not touched; `git status` shows the same 24 entries as before.

### Scope assessment

Passes 4 and 5 stayed within the review's required finding and Dejan's decision on year `0000`. The two `docs/DESIGN.md` sentences record decisions Dejan made in Pass 4. No other behaviour, style, or API change.

### Completion-report assessment

- Accurate:
  - the changed files;
  - the description of the fix and of the new tests;
  - the recorded decisions;
  - lint, build, and the 968-test result, which I reproduced with the same counts;
  - the Git state.
- Unsupported: "With the calendar closed, Escape still reaches the panel, as before." This is true, but no automated test checks it, only manual retest step 8 (finding 1).

### Handoff

Return to implementation with one correction: add a permanent test that, with the calendar closed, Escape pressed with focus in a date field closes the side panel (or reaches the document), and that fails when `|| !open` is removed from `onFieldKeyDown` in `DateField.tsx`. No production code change and no manual retest are needed. Run the new test with and without that mutation, then lint and the full frontend suite.

## Review 3 - 2026-12-18 - ACCEPT

- Base commit: `1a2aa4c8ae3e3e58cb5b17d19dc68d5bc90d95e6` (`master`). HEAD: the same commit; the slice is uncommitted in the working tree.
- Reviewed: implementation record Pass 6 (the latest), with the whole slice re-checked by lint, the build, and the full frontend suite. Parts that Pass 6 did not change rest on the inspection in Reviews 1 and 2.
- Deferred by Dejan before the reviews, so not findings here: the 500 kB bundle-size warning (planned as route-level code splitting) and the time-zone conversion test that only fails a UTC mutation on a machine east of UTC.

### Verdict

**ACCEPT.** Review 2's only finding is fixed. Two permanent tests now show that, with the calendar closed, Escape in a date field still reaches the side panel. One test uses the real `Novo vozilo` panel and checks that it closes. The other checks that a second Escape reaches the page after the first one closed the calendar. With the "only while the calendar is open" check removed from the field's Escape handler, exactly these two tests fail. Lint, the build, and all 970 frontend tests pass when run independently. No production code changed in Pass 6.

Limitation: real layout, clipping, 44 px touch sizes, and real browser focus are not covered by automated tests. They rest on Dejan's manual results recorded in Passes 2, 3, and 5. That is the expected limit for layout behaviour, and Pass 6 changed none of it, so no manual step remains before committing.

### Findings

#### Required

None.

#### Open decisions

None.

#### Optional improvements

None.

### Acceptance criteria

1. **Both vehicle date fields in create and edit are the shared field; no `<input type="date">` remains:** PASS. Unchanged since Review 1; tests green.
2. **A stored date shows as `dd.MM.yyyy.`; saving sends `yyyy-MM-dd`; an emptied field sends no date:** PASS. Unchanged since Review 1; tests green.
3. **The five accepted forms mean 5 March 2027 and are rewritten as `05.03.2027.` on leaving:** PASS. Unchanged; tests green.
4. **The four invalid forms show the single message on `Sačuvaj`; text kept; no request; live clearing:** PASS. Unchanged since Review 2 (including `01.01.0000`); tests green.
5. **Empty field is valid, with placeholder and accessible description `npr. 20.12.2026.`:** PASS. Unchanged.
6. **`inputmode="decimal"`:** PASS (attribute). The optional real-phone step was skipped by Dejan.
7. **Calendar button names `Izaberi datum: {label}`, hover text `Izaberi datum`:** PASS. Unchanged.
8. **Latin Serbian names, Monday first:** PASS. Unchanged.
9. **Opens on the field's month with its day chosen, otherwise the current month, text unchanged:** PASS. Unchanged.
10. **Choosing a day fills and closes; Escape and a press outside close without change and return focus to the button:** PASS. Unchanged since Review 2. The panel's Escape rule with the calendar closed is now covered by the two new tests (Review 2's finding).
11. **Opens above when there is no room below, not clipped, stays on screen:** PASS. Unchanged since Review 1; real rendering rests on Dejan's manual results.
12. **Exact versions, bundled into the build:** PASS. `package.json` still pins `date-fns` `4.4.0` and `react-day-picker` `10.0.3`; my build succeeded with the same 584.66 kB main file.
13. **Existing vehicle form tests pass, adjusted only for the new field:** PASS. Pass 6 only added tests; full suite green.

### Tests and verification

- What the new tests prove:
  - `CreateVehicleDialog.test.tsx`, "closes on Escape in a date's text box while its calendar is closed": with focus in `Registracija ističe` and the calendar never opened, Escape closes the real panel.
  - `DateField.test.tsx`, "lets a second Escape in its text box reach the page once the first has closed the calendar": the first Escape closes the calendar and does not reach the document; the second reaches a document listener exactly once; the text is unchanged.
- What they do not prove: real layout, clipping, touch sizes, real browser focus, and the phone keyboard (manual only, as in Reviews 1 and 2).
- Pass 6 contents: file times show that only `CreateVehicleDialog.test.tsx` and `DateField.test.tsx` changed after Review 2; `DateField.tsx` is unchanged since Pass 4.
- Independently reproduced, in an isolated copy of `TransportManager-fe` (with `node_modules`) in the session scratchpad, with a copy of the backend's OpenAPI document next to it:
  - The 6 Escape tests in the two files: PASS.
  - Mutation: `|| !open` removed from `onFieldKeyDown` in `DateField.tsx`. Exactly the 2 new tests failed: the panel stayed in the document, and the document listener was called 0 times. The file was restored, and its hash matches the original.
  - `npm run lint`: PASS.
  - `npm run build`: PASS, with the deferred 500 kB warning. It wrote only into the copy's own `TransportManager-be/TransportManager.Api/wwwroot/`.
  - `npx vitest run`: PASS, 52 files, 970 tests, 211 s reported (224 s wall time). No other run of this repository was active.
- Implementer-reported, not independently confirmed: the run-1 failure of 4 `UsersPage.test.tsx` tests on a slow run, which did not repeat in the implementer's second run nor in my run. That file is outside this slice and unchanged since `master`.
- Required checks not run: the optional real-phone step (skipped by Dejan, allowed by the slice).
- Artifacts: everything was created in the scratchpad copy and deleted afterwards. The repository's working tree, its ignored `wwwroot/`, and `node_modules` were not touched; `git status` shows the same 24 entries as before.

### Scope assessment

Pass 6 added two tests only. No production code, style, design, or API change. The whole slice stays within its scope, as assessed in Reviews 1 and 2.

### Completion-report assessment

- Accurate: the changed files, the description of both tests, the test-placement decision, the mutation result (reproduced exactly), lint, build, the 970-test result (reproduced with the same count), and the Git state.
- Disclosed honestly: the failed first full run in `UsersPage.test.tsx`, with both durations and the failing tests, as `AGENTS.md` requires.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 12, Review 3

Include:

```
TransportManager-fe/package-lock.json
TransportManager-fe/package.json
TransportManager-fe/src/components/CreateVehicleDialog.test.tsx
TransportManager-fe/src/components/CreateVehicleDialog.tsx
TransportManager-fe/src/components/DateField.test.tsx
TransportManager-fe/src/components/DateField.tsx
TransportManager-fe/src/components/EditVehicleDialog.test.tsx
TransportManager-fe/src/components/EditVehicleDialog.tsx
TransportManager-fe/src/components/MoreActionsMenu.test.tsx
TransportManager-fe/src/components/MoreActionsMenu.tsx
TransportManager-fe/src/components/VehicleFormFields.tsx
TransportManager-fe/src/main.tsx
TransportManager-fe/src/styles/dateFieldStyles.test.ts
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/utils/calendarPlacement.test.ts
TransportManager-fe/src/utils/calendarPlacement.ts
TransportManager-fe/src/utils/dateText.test.ts
TransportManager-fe/src/utils/dateText.ts
TransportManager-fe/src/utils/focusables.test.ts
TransportManager-fe/src/utils/focusables.ts
TransportManager-fe/src/utils/vehicleForm.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/12-serbian-date-field-with-calendar.implementation.md
docs/features/ui-restyle/slices/12-serbian-date-field-with-calendar.review.md
```

`docs/DESIGN.md` contains only the three Slice 12 decisions: press on another control, Escape while the calendar is open, and year `0000`.

Do not include: ignored build and runtime files, such as `TransportManager-be/TransportManager.Api/wwwroot/` (rewritten by `npm run build`), `openapi/`, the database file, `node_modules/`, and `bin/` and `obj/`. Nothing unexpected was found.

Suggested commit message:

```
feat(ui-restyle): enter dates in Serbian format with a calendar

Replace the native date inputs in the vehicle create and edit panels
with a shared DateField. It shows and accepts dd.MM.yyyy. (separators
. , -), rejects invalid dates with one field message, rewrites valid
input in the normal form, and opens a react-day-picker calendar in
Serbian Latin that is placed against the window so the side panel
cannot clip it. The API still uses yyyy-MM-dd.

While the calendar is open, Escape anywhere in the field closes only
the calendar. A press on a container that only code can focus now
returns focus to the calendar button or to the Još menu.
```
