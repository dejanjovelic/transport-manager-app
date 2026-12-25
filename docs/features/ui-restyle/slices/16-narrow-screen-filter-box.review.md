# Slice 16 — Filter box on narrow screens: review record

## Review 1 - 2026-12-25 - ACCEPT

- Base commit: `e41a6e12d888c9b0864456e22bbaa3d941b9cba4` (`master`); HEAD: the same commit. The slice is uncommitted in the working tree on `claude/ui-restyle-narrow-screen-filter-box`.
- Implementation-record passes reviewed: Pass 1 (initial) and Pass 2 (correction, the pale blue colours).
- Manual test: the user reported that all 20 steps of Pass 1 and all 11 steps of Pass 2 matched, and approved the look of the pale blue box.

### Verdict

**ACCEPT.** Every acceptance criterion is met. The automated tests pass in my own run and fail when the behavior they protect is broken. The simulated browser of the tests has no layout, so I also checked the final build in real headless Edge. Not checked: a physical touch device and an actual screen reader. For these the verdict relies on emulated touch and on Edge's accessibility tree (the information that Edge gives to screen readers). They do not block the commit.

### Findings

Required findings: None.

Open decisions: None.

Optional improvements: None.

### Acceptance criteria

"Real browser" below means my own Edge check, on all three lists unless noted.

1. **Opens closed, filters not visible, reachable, or read — PASS.** `FilterBox.tsx` sets `hidden` on the form, and `.filter-bar[hidden]` in `_lists.scss` makes it effective. Page tests on each list; real browser at 360 px: `display: none`, and 12 Tab presses never entered the form.
2. **Title opens and closes with click, Enter, and Space, announced with its state — PASS.** `FilterBox.test.tsx` covers both keys. In the real browser, Enter opened the box and the accessibility tree had a button `Filteri`, expanded. No actual screen reader was used.
3. **Stays open after a filter, sort, or search — PASS.** Page tests on each list; closing on a search makes a test fail.
4. **Title and line match the examples; status counted only when changed — PASS.** Page tests on each list. Always counting the status, or leaving out the role or the warning filter, makes tests fail.
5. **Sort neither counted nor shown — PASS.** Page tests on each list.
6. **Only applied search text is counted and shown — PASS.** Page tests cover `Pretraži`, Enter, another filter, the sort, and an emptied search.
7. **No request and nothing lost when it opens, closes, or crosses 860 px — PASS.** Page tests on each list. Real browser: no request on opening or on the change from 860 to 861 px, and the typed text stayed.
8. **Long line wraps, no sideways scrolling — PASS.** Style test. Real browser with one word of 200 letters at 320, 360, and 860 px: nothing cut off, no page overflow.
9. **Title 44 px on touch, 34 px with a mouse — PASS.** Style test; real browser: 34 px, and 44 px with emulated touch. A physical touch device was not used.
10. **Pale blue box, border, no inner line, decided colours, 4.5:1 contrast — PASS.** Style tests. Real browser: the decided background and border, with no gap or line between the title part and the form. The user approved the look.
11. **Clear hover and focus; hover colour only with real hover — PASS.** Style tests. Real browser: the title, an unselected status button, and `Pretraži` turn `#bfdbfe` under a mouse, and every control has a solid 2 px blue ring. After an emulated tap, Edge kept the title in the hover state, but its colours did not change. The tap on the other two controls is covered by the style test.
12. **Wide filter bars unchanged, including colours — PASS.** The existing wide-screen tests are unchanged and pass; a style test covers the colours. Real browser at 861 px: no box, the previous background and border.
13. **Printing from a narrow window prints the wide layout with the table — PASS.** Page tests on each list. Real browser: during a print to PDF from 360 px, the page had the table and the visible filters, without the box. The user's manual test covered the preview.
14. **`Aktivni nalozi` outside the box — PASS.** User-list test and the user's manual test.

### Tests and verification

What the tests prove: the behavior of the box on each of the three lists, the exact title and line, which search text counts, that no request is sent, and which style rule wins for the box in each kind of screen. The existing narrow-screen tests only open the box first; no earlier check was removed or weakened. The changed style helper keeps its previous behavior for the older tests, and its corrected handling of nested brackets is right.

What they do not prove: real layout, touch, and printing (covered by the real browser and the manual test).

Independently reproduced, in an isolated temporary copy of the final code:

| Check | Result |
|---|---|
| `npm run lint` | PASS |
| `npm run build` (API check, type check, Vite build) | PASS |
| Full `npx vitest run` | PASS, 57 files, 1104 tests, 95 s |
| The five changed or new test files, 10 runs in a row | PASS every time, 237 tests each |
| 9 mutations | Each made the intended tests fail |
| Headless Edge on the production build, local server with sample data | PASS |

- The mutations: form removed from the page while closed; box closes on a search; box also on a wide screen; user role left out of the line; vehicle warning filter left out; vehicle status always counted; hover colour also on touch; `hidden` rule removed; wrapping rule removed.
- The role mutation did not apply on the first attempt, because its text occurred twice; it was repeated with an exact match.
- The full suite ran once. The slice adds one small test helper but does not change the shared test setup, concurrency, or timing, so only the affected files were repeated.
- The main script and style files of my build are identical to those in `wwwroot/`, so the user's Pass 2 manual test ran on the final code.
- The API check used the existing generated OpenAPI document; the backend was not rebuilt. Backend tests: not run; no backend file changed.
- Implementer-reported, not repeated: the mutations of the label colours, the inner line, and the focus ring.
- Required checks not run: none.
- Artifacts: all output went to the temporary copy, which was deleted afterwards. In the project, this review record is the only file written; checksums of the frontend source and `docs/DESIGN.md` were equal before and after.

### Scope assessment

The change stayed within the slice. Moving the status texts to `statusSwitchLabels.ts` is necessary support: the switch and the line use one source. The colours were added by the user and are recorded in the slice and in `docs/DESIGN.md`. The API, filter options, search rules, and wide layout are unchanged.

### Completion-report assessment

- Accurate: the changed files, the tests, the test count, the scope check, and the Git state match the working tree and my runs.
- Its open items, the two manual scripts and the look of the box, are now covered by the user.
- The varying duration of the full test run is not a finding, as the user explained.
- Unsupported or contradicted claims: none.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 16, Review 1

Paths:

```text
TransportManager-fe/src/components/FilterBox.test.tsx
TransportManager-fe/src/components/FilterBox.tsx
TransportManager-fe/src/components/StatusSwitch.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.tsx
TransportManager-fe/src/test/filterBox.ts
TransportManager-fe/src/utils/statusSwitchLabels.ts
docs/DESIGN.md
docs/features/ui-restyle/slices/16-narrow-screen-filter-box.implementation.md
docs/features/ui-restyle/slices/16-narrow-screen-filter-box.md
docs/features/ui-restyle/slices/16-narrow-screen-filter-box.review.md
```

Not to include: only ignored files, such as the rebuilt `wwwroot/`, the local database, and build output. Git leaves them out by itself. Nothing unexpected is in the working tree.

Suggested message:

```text
feat(ui-restyle): put the list filters in a box on narrow screens

At 860 px or less, the user, driver, and vehicle lists now open with
their filters closed in one pale blue box, so the records are visible
without scrolling. Its title shows how many filters are active, and
the line under it always shows what limits the list, including the
applied search.

Opening, closing, and resizing send no request and keep the choices
and the typed text. The wide layout and printing are unchanged.

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
```
