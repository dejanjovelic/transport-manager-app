# Slice 07 — Open the user create and edit forms as a side panel: review record

## Review 1 - 2026-12-09 - ACCEPT

- Base commit: `b7ca1bd51dae3892349ba214cd237cb64a4cc147` (`master`). HEAD reviewed: the same commit; every slice change is uncommitted in the working tree of `claude/ui-restyle-side-panel-user-forms`.
- Implementation record reviewed: Pass 1 (initial) and Pass 2 (correction), both 2026-12-09.
- Manual results supplied by the user with the review request: Pass 1 script steps 1–4, 6, 8, 9 and 11–13 matched; Pass 2 script steps 1–8 matched (Chrome, development server, focus checked with a `document.activeElement` live expression). In the production build from Pass 1, focus returned correctly; the focus loss was only in development (StrictMode). The Pass 1 steps that did not match (5: white strip under the buttons, 7: focus after closing, 10: ✕ width on touch) are the three defects fixed in Pass 2 and re-checked by Pass 2 steps 2–7.
- Reported by the user as known, pre-existing, and out of scope: while any dialog is open, scrolling scrolls the page behind it. Not assessed in this review; the user handles it as a separate change.

### Verdict

`ACCEPT`. Every acceptance criterion has adequate evidence. My own mutation tests confirm that the tests catch a broken focus rule, ✕ behaviour, disabled state, outside-click rule, and the StrictMode focus-return fix. The real-browser parts (slide-in, sticky buttons, phone width, 44 px tap area, focus return in a real browser) depend on the user's manual runs, which the user reports as matching. I did not reproduce them.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements:

- P3, Optional improvement: no dedicated test for the panel's fallback focus when a session warning closes before any panel control had focus. `TransportManager-fe/src/components/Dialog.tsx`, the `lastFocused` callback passed to `registerDialog`. The record says that this fallback uses the panel's initial-focus rule, so the ✕ never gets focus. That is an implementer choice, not a requirement from the slice or `docs/DESIGN.md`. With the fallback changed to "first control of the panel" (the ✕), only the StrictMode focus-return test failed, and only by coincidence. No session-warning test failed. Realistic case: the idle warning appears while `Izmeni podatke` is still loading, the user clicks `Nastavi sesiju`, and focus lands on the panel. If wanted, add one test in `DialogSessionInteraction.test.tsx` for the edit panel in its loading state.

### Acceptance criteria

1. `Novi korisnik` and `Izmeni podatke` open the panel from the right; on a narrow screen it fills the screen: PASS. Implementation: `variant="panel"` in both forms; `.dialog-backdrop--panel` (`justify-content: flex-end`), `.dialog--panel` (`width: min(100%, 440px)`, `height: 100%`), full width in the shared `narrow` mixin (860 px). Tests: the form tests check the panel class; `panelStyles.test.ts` checks the compiled CSS rules. Real rendering: the user's manual runs (Pass 1 steps 3, 8, 10, 11; Pass 2 steps 2–3), not reproduced by me.
2. Focus moves into the panel, Tab stays within the panel and a visible session warning, and the page behind is inert: PASS. Implementation: the shared focus trap and inert underlay are unchanged; `initialFocusTarget` puts the first focus on the first body control, or on the panel itself while the body has none. Tests: the `Dialog.test.tsx` "side panel" tests (initial focus, Tab wrapping through the ✕, inert underlay); `DialogSessionInteraction.test.tsx` for the create and edit kinds. Mutations: initial focus on the ✕ makes 5 tests fail; removing `preventScroll` makes the matching test fail (both in `Dialog` and in `EditUserProfileDialog`).
3. ✕ (`Zatvori`), `Otkaži`, and Escape close the panel and discard input; during a pending save all three do nothing and ✕ and `Otkaži` are `disabled`: PASS. Implementation: the ✕ calls `onEscape` and is `disabled={!onEscape}`; both forms pass `undefined` while `isSubmitting`. Tests: the `Dialog.test.tsx` close and disabled tests; in both form tests, "closes on ✕ (Zatvori) and discards the typed input" and "cannot be closed while a save is in flight". Mutations: a ✕ that is never disabled fails 3 tests; a ✕ that does nothing fails 5.
4. A click on the dimmed area does not close the panel: PASS. Implementation: the backdrop has no click handler. Test: "does not close on a click on the dimmed area…". Mutation: adding a backdrop click that closes fails that test. Manual: Pass 1 step 6 matched (user report).
5. The panel is hidden during `Provera sesije` and the session warnings work above it: PASS. Implementation: the shared dialog layer is unchanged. Tests: `DialogSessionInteraction.test.tsx`, run for both the `create` and the `edit` kind ("hides the open dialog with the content behind the session check", "handles no keys while the session check hides the dialog…", plus the warning tests).
6. The ✕ tap area is at least 44 × 44 px on touch screens: PASS. Implementation: `@media (any-pointer: coarse) { button.dialog__close { width: 44px; height: 44px } }`, which is as specific as `button.icon-button` and comes after it. Test: `panelStyles.test.ts` checks the values, the specificity, and the order. Real browser: Pass 2 step 3 matched (Computed 44 × 44 px; user report).
7. All existing create and edit dialog tests pass, adjusted only for the panel's structure: PASS. I compared every changed test with the base. Two icon-circle tests were replaced, because the panel has no icon circle by design. The "save in flight" tests were extended with ✕ checks. Two session-interaction tests were adapted because the ✕ is now the panel's first control. No assertion was weakened. The full suite passes.

### Tests and verification

- What the tests prove: the panel's structure, role, and name; the ✕'s accessible name and hidden icon; initial focus with `preventScroll`; the Tab cycle; close by ✕, `Otkaži`, and Escape; focus return to the opener, also under StrictMode; the disabled state during a save; no close on an outside click; the session-UI interaction for both forms; and the CSS rules for width, height, alignment, narrow width, touch size cascade, sticky footer, and no gap under the form.
- What they do not prove: real layout, the slide-in animation, sticky positioning, and the actual 44 px rendering. jsdom applies no layout, so only the user's manual runs cover these. Also not proven: the panel's fallback focus after a session warning (see the optional improvement).
- Independently reproduced, in an isolated copy of `TransportManager-fe` (in this session's scratchpad, with a directory link to the existing `node_modules`):
  - `npx vitest run` on `Dialog.test.tsx`, `panelStyles.test.ts`, `CreateUserDialog.test.tsx`, `EditUserProfileDialog.test.tsx`, and `DialogSessionInteraction.test.tsx`: PASS, 99 tests in 5 files.
  - `npm test`: PASS, 580 tests in 31 files, 70 s, matching Pass 2's count.
  - `npm run lint`: PASS. `npx tsc -b`: PASS.
  - `npx vite build`, with output to the scratchpad: PASS.
  - Eight mutations, each applied alone and restored: opener recorded on every effect run; ✕ never disabled; panel initial focus on the ✕; no `preventScroll` on the panel's initial focus; no `preventScroll` on the move to `Ime`; ✕ does nothing; a backdrop click closes; the fallback focus goes to the ✕. Every mutation made at least one test fail. Each run executed tests. The restored file was byte-identical to the working tree.
- Implementer-reported and not independently confirmed: the full `npm run build`, including `check:api` (no API change, so `check:api` is not at risk); the Pass 2 mutations of the CSS selectors; the 3 × `DialogSessionInteraction` runs.
- Manual checks: run by the user, not by me. Results as summarised at the top.
- Files created or overwritten by my checks: only inside the scratchpad copy (Vitest caches and `tsconfig` build info in the copy, the `dist-out` bundle). The copy, the link, and the helper scripts were removed afterwards; the real `node_modules` was checked intact. `git status` before and after the review shows the same set of files. Ignored files in the repository were not touched by my checks.

### Scope assessment

The changes stay within the slice: the panel variant of the shared `Dialog`, the two user forms, the panel styles, and tests. The StrictMode focus-return fix in `Dialog.tsx` also affects centred dialogs. The record says the user approved this scope change on 2026-12-09, and it fixes a defect the user found in the manual test. The removed icon circles follow `docs/DESIGN.md` ("Centred dialogs": the two forms keep their icons only until they become the side panel). Not built, as the slice requires: other dialogs, a confirmation before discarding input, and the vehicle and driver forms.

### Completion-report assessment

- Accurate: the changed-file lists, the test descriptions, the test counts (576 → 580), the description of the StrictMode cause and fix, the CSS cascade explanation, the Git state, and the scope statements. All of these match the diff and my runs.
- Superseded: "Manual script: NOT RUN yet" in both passes. The user has since reported the results.
- Disclosed limitation, correctly stated: the 20 px gap before the buttons uses `:has()`. Only that gap is missing in older browsers.
- No unsupported or contradicted claims found.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 07, Review 1

Include (from `git status --untracked-files=all`):

```
TransportManager-fe/src/components/CreateUserDialog.test.tsx
TransportManager-fe/src/components/CreateUserDialog.tsx
TransportManager-fe/src/components/Dialog.test.tsx
TransportManager-fe/src/components/Dialog.tsx
TransportManager-fe/src/components/DialogSessionInteraction.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.test.tsx
TransportManager-fe/src/components/EditUserProfileDialog.tsx
TransportManager-fe/src/styles/main.scss
TransportManager-fe/src/styles/panelStyles.test.ts
docs/features/ui-restyle/slices/07-side-panel-for-user-forms.implementation.md
docs/features/ui-restyle/slices/07-side-panel-for-user-forms.review.md
```

Do not include: `TransportManager-be/TransportManager.Api/wwwroot/`. It is ignored by Git, and the implementer's `npm run build` overwrote it. Nothing unexpected was found in the working tree.

Suggested commit message:

```
feat(ui-restyle): open the user create and edit forms as a side panel

Novi korisnik and Izmeni podatke open as a panel that slides in from
the right (about 440 px, full screen at 860 px or less), a variant of
the shared Dialog with a header ✕ (Zatvori) that behaves like Otkaži.
Focus starts in the first field without scrolling; the ✕ is 44 × 44 px
on touch screens; buttons stay at the bottom while the fields scroll.

Dialog now records its opener once, so focus returns to it after
closing also under StrictMode in development (all dialogs).

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```
