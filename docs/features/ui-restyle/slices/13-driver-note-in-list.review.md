# Slice 13 — Show the driver's note from the driver list: review record

## Review 1 - 2026-12-22 - ACCEPT

- Base commit: `dc21c9f6cf686af536fc0b072fffc91f0fc345bc` (`master`). HEAD reviewed: the same commit; the slice is uncommitted in the working tree.
- Implementation record reviewed: Pass 1 (2026-12-18, initial) and Pass 2 (2026-12-22, correction), including the appended "Manual test results of Pass 2".

### Verdict

**ACCEPT.** Every acceptance criterion is implemented. Lint, type check, build and the full frontend suite pass on the final code in an isolated copy. My own mutations of the rules this slice adds are caught by its tests, except one rule that cannot happen in practice. Nothing blocking was found.

Limitation: the parts that depend on real layout and a real browser were checked by the user's manual runs, as reported in the implementation record. I did not repeat them. These parts are the bubble's size limits, scrolling inside the bubble, not being clipped, staying inside the screen, the keys scrolling the bubble, and the reset to the start after reopening. jsdom (the simulated browser the tests run in) does not compute layout, so the tests fake the scroll sizes.

### Findings

**Required findings:** None.

**Open decisions:** None from this slice. The implementation record notes that the server sends `index.html` without `Cache-Control`, so Chrome can show an older cached copy of the app. That affects the whole app, not this slice, and the user has already planned it as separate work.

**Optional improvements:**

- P3, optional improvement: the shared card-list styles name a driver-specific class. `_lists.scss`, inside `.record-card__heading-line`, contains `.driver-note { flex-shrink: 0; }`. Any other control placed after a card heading would need its own rule there. A generic rule on the slot (for example `> :not(.record-card__heading)`), or moving the rule next to the other `.driver-note` styles in `main.scss`, would keep `CardList` independent of `DriverNote`. There is no effect on behaviour today.

### Acceptance criteria

1. **Icon after the name in the table and right after the card heading, only for a driver with a note; no new column: PASS.**
   - Implementation: `DriversPage.tsx` renders `DriverNote` in the name cell and through the new `headingAfter` slot of `CardList`. `DriverNote` returns nothing unless the note has non-blank text.
   - Tests: for each role, the table test checks that only the drivers with a note get a button (an absent note and an empty note get none), that it sits in the name cell, and that there is no `Napomena` column. The narrow-screen test checks that the button is outside the `<h2>` and right after it. The `CardList` test covers the slot.
   - Note: a note made only of spaces would show no icon. My mutation that removed the trim survived because no test covers it, but the backend stores a blank note as empty (`UserFieldNormalization.TrimToNull` in `DriverService`, on create and update), so the list can never contain one.
2. **Accessible name `Napomena: {Prezime Ime}` and description = note text: PASS.**
   - Implementation: `aria-label` on the button, and `aria-describedby` pointing to the bubble.
   - Tests: the name is checked, and `toHaveAccessibleDescription` in both the table and card tests.
3. **Hover, focus and tap open; second tap, press elsewhere, Escape and focus leaving close; one at a time: PASS.**
   - Implementation: the unchanged `useReasonBubble` hook. Its trigger props contain no `onClick` or `onKeyDown`, so the component's own `onClick={bubble.toggle}` and `onKeyDown` replace nothing. Escape is handled by a listener on the document, which the component does not block.
   - Tests: separate tests for each way of opening and closing, and for one bubble at a time.
   - Real-browser behaviour: reported by the user as passed (Pass 1 manual steps 8–24; the expected result of step 24 was corrected in Pass 2).
4. **Line breaks kept, limited width and height, scrolls inside, not clipped, inside the screen: PASS.**
   - Implementation: `white-space: pre-line`, a maximum width of `min(22rem, 100vw - 16px)`, a maximum height of `min(15rem, 50vh - 3rem)` on an inner scrolling box with `overscroll-behavior: contain`, and placement against the window (`position: fixed`) by the existing hook.
   - Tests: line breaks kept (text content) and the scrolling box is not a Tab stop.
   - Size, clipping and staying on screen depend on real layout. The user reported Pass 1 manual steps 8–10 and 20–25 as passed. I did not repeat them.
5. **Keys scroll an overflowing open bubble, focus stays: PASS.**
   - Tests: with the layout faked (a 20 px line, 100 px visible, 500 px total), each key gives the expected position, clamped at both ends. The test also checks that the key's default action is prevented and that focus and the bubble stay. My mutations (no `preventDefault`; a page step without the one-line overlap) each failed this test.
   - Real browser: reported by the user as passed (Pass 1 manual steps 12–14; the expected result of step 13 was corrected in Pass 2).
6. **Keys not intercepted when the bubble is closed or its text fits: PASS.**
   - Tests: two tests check that all six keys keep their default action. My mutations that removed the "open" check and the "overflows" check each failed the matching test.
   - Real browser: Pass 1 manual steps 17–18, user-reported.
7. **Viewer, Dispatcher (`Operator`) and Administrator see the icon and the note: PASS.** The table and card tests run for all three roles.
8. **Existing driver list tests pass: PASS.**
   - I reproduced the full suite: 52 files, 986 tests.
   - Two existing tests were adjusted, and I checked both against the base. The cell text is now compared without the closed bubble's text. "Note not in the page" became "note only in the closed bubble". On cards, "no button" became "no `Izmeni` or `Još` button". These changes follow directly from the new icon and do not weaken what the tests check for the old behaviour.

**Design rule added in Pass 2 (a note always opens at its start): PASS.** A layout effect in `DriverNote` sets the scroll position to the start whenever the bubble opens. The test reopens the bubble by a tap, by hover and by keyboard focus. My mutation that removed the reset failed it. Real browser: the user reports Pass 2 manual steps 1–9 as passed on the second run, after a hard reload.

### Tests and verification

- **What the tests prove:** where the icon appears and when; the accessible name and description; every way of opening and closing; one bubble at a time; line breaks kept; the scrolling box not being a Tab stop; the scroll arithmetic and when keys are taken or left alone; the reset to the start on reopening; all three roles.
- **What they do not prove:** real sizes, scrolling, clipping and placement on screen; the browser's own scrolling of the inner box (wheel, finger, scrollbar); `overscroll-behavior`; the 44 px touch area; that the real line height matches the step. These are covered only by the user-reported manual runs.
- **Independently reproduced** in an isolated copy of `TransportManager-fe` in the session scratchpad. Its `node_modules` was a junction to the real one, and a copy of the OpenAPI document was used for `check:api`:
  - `npm run check:api`: PASS.
  - `npx tsc -b`: PASS.
  - `npm run lint`: PASS.
  - `npx vitest run src/pages/DriversPage.test.tsx src/components/CardList.test.tsx`: PASS, 41 tests.
  - `npm run build`: PASS, with only the existing chunk-size warning.
  - `npx vitest run` (full suite): PASS, 52 files, 986 tests, 160 s. This is longer than the usual idle run of about a minute, with no failures or timeouts.
  - Seven mutations of `DriverNote.tsx`, each run against `DriversPage.test.tsx` (35 tests executed each time), with the file restored and compared byte for byte afterwards. Caught: no reset on opening; keys taken while closed; keys taken when the text fits; default action not prevented; the scrolling box as a Tab stop; a page step without overlap. Survived: no trim on the note (unreachable, see criterion 1).
- **Implementer-reported, not independently confirmed:** the manual runs of Pass 1 (27 steps) and Pass 2 (9 steps), reported by the user and recorded by the implementer.
- **Required checks not run by me:** the manual script.
- **Artifacts:** the copy, its tsbuildinfo files, its build output (`wwwroot` inside the copy) and the saved original of `DriverNote.tsx` were created only in the scratchpad. All were deleted, the junction first, and the real `node_modules` was confirmed intact. Nothing in the repository was created or changed, including ignored files. Afterwards, `git status` lists the same files as before the review.

### Scope assessment

The change stays within the slice.

- Necessary supporting work: the optional `headingAfter` slot in the shared `CardList`, which the user chose on 2026-12-18. Cards without it render exactly as before. Also the `DESIGN.md` updates recording the user's two decisions: the card placement, and "a note always opens at its start".
- No scope expansion: no API change, no note column, nothing on the vehicle list, and no deactivation work.

### Completion-report assessment

- **Accurate:** the changed-file list matches `git status`; the tests are described correctly; the test counts (41 targeted, 986 full) and the build and lint results match my runs; the Git state (base `dc21c9f`, no commits) is correct; the limits of the automated tests are disclosed.
- **Minor wording:** the record says "Operator" where the slice says "Dispatcher". This is the role's code versus its plain name, not a contradiction.
- **Manual results:** in Pass 2, the "all criteria PASS" status relies on manual results the user reported. The record says so openly and explains the cached first run (step 5 failed until a hard reload). That is presented honestly.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 13, Review 1

Paths that belong to the slice:

```
TransportManager-fe/src/components/CardList.test.tsx
TransportManager-fe/src/components/CardList.tsx
TransportManager-fe/src/components/DriverNote.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/main.scss
docs/DESIGN.md
docs/features/ui-restyle/slices/13-driver-note-in-list.md
docs/features/ui-restyle/slices/13-driver-note-in-list.implementation.md
docs/features/ui-restyle/slices/13-driver-note-in-list.review.md
```

Do not include: the ignored `TransportManager-be/TransportManager.Api/wwwroot/`, rebuilt by the implementer's `npm run build`. Git does not track it.

Nothing unexpected: there are no untracked or modified files outside the slice.

Suggested commit message:

```
feat(ui-restyle): show the driver's note from the driver list

A driver with a note gets a note icon button after the name in the
table and right after the card heading, for every role. It opens the
full note in the deactivation-bubble pattern (hover, keyboard focus,
tap; one at a time). Long notes keep their line breaks and scroll
inside a size-limited bubble. While an overflowing bubble is open, the
arrow, page, Home and End keys scroll it with focus kept on the icon.
A note always reopens at its start.

CardList gets an optional headingAfter slot for a control placed
outside the heading element.
```
