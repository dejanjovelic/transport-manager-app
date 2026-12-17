# Slice 11 — Show empty values as muted text instead of `—`: review record

## Review 1 - 2026-12-17 - ACCEPT

Base commit: `080afe2a6dc1e650fdebd221317938238aab204f` (`master`). HEAD reviewed: `080afe2a6dc1e650fdebd221317938238aab204f`; the slice changes are uncommitted in the working tree. Reviewed: the implementation record's pass 1, pass 2 (the correction), and the user's manual check results for both passes.

### Verdict

ACCEPT. Every empty value the slice lists now shows the text that `docs/DESIGN.md` ("Empty values") assigns to it, in muted italic, in both the table and the card. Lint, the type check, the API contract check, and the full frontend suite (891 tests) pass on the final code in this review. Two mutation probes showed that the key tests fail when a rule is broken. The real look in a browser (italic, colour, one-line deadlines at 1536 px and 1280 px) can only be checked by hand. That check is the user's own manual result, reported after pass 2, and this review did not repeat it.

### Findings

Required findings: None.

Open decisions: None new. The vehicle table does not fit a 1280 px window with the side menu open. That overflow existed before this slice, and the user decided on 2026-12-17 (pass 2, option A) to handle it in a separate design decision and a later slice.

Optional improvements:

- P3, Optional improvement: `EmptyValue` is a shared component kept in `TransportManager-fe/src/components/ExpiryDate.tsx`. It is now imported by `VehiclesPage.tsx`, `DriversPage.tsx`, `UsersPage.tsx`, `AssignVehicleDriverDialog.tsx`, and `ChangeVehicleStatusDialog.tsx`. The user list and the dialogs therefore import a date component's file to show `nije uneto` or `nema`. A file of its own (for example `components/EmptyValue.tsx`) would make it easier to find. This has no effect on behaviour.

### Acceptance criteria

1. No listed list, card, or dialog shows `—` for an empty value, and each shows its text in muted italic: PASS. Evidence: `EmptyValue` now requires its text (`ExpiryDate.tsx`), and every former `<EmptyValue />` passes the text the design document gives it. A search of the non-test frontend sources finds `—` only in the picker option, comments, and an unrelated login notice. The page and dialog tests check the texts, the `.empty-value` class, and that no `—` is shown. `listStyles.test.tsx` checks italic and a 4.5:1 contrast. The italic test failed under mutation. Real look: the user's manual check (pass 1 steps 6–16, pass 2 steps 6, 9, 10).
2. `Bez vozača` (vehicle) and `Bez vozila` (driver) in the table and on the card: PASS. `CurrentDriver` and `CurrentVehicle` are shared by the row and the card. The tests cover the table and narrow cards on both pages.
3. `nije uneto` for a missing consumption norm in the table and on the card: PASS (`ConsumptionNorm`, shared). The tests check the table row, the third card's labelled line, and the ordered list of empty values.
4. `Reg. nije uneto` / `Teh. nije uneto` in `Rokovi` and `nije uneto` on the card's date lines: PASS. `ExpiryDate` shows `nije uneto` for an absent date. In the table it keeps the `Reg.` / `Teh.` prefix; the card renders it without one. Pass 2 adds `white-space: nowrap` inside `.deadlines`, and `listStyles.test.tsx` checks it. One deadline per line in a real browser: user's manual result.
5. `Nepoznat status` in the table and on the card, and `Trenutni status: nepoznat` in the dialog: PASS. Evidence: `OperationalStatus`, the new card test, and the new status dialog test with the code `LEGACY`. `nowrap` comes from `.vehicle-status` (table only).
6. `Trenutni vozač: nema` in `Dodeli vozača`: PASS. The assign dialog test checks the exact text and the muted class.
7. Driver table shows `nije uneto` for a missing phone, and the card has no phone line: PASS. The `DriverRow` cell is changed, and the card condition `driver.phoneNumber &&` is unchanged. Tests cover both.
8. User contact: email only, phone only, one `nije uneto` for neither; no contact block on the card for neither: PASS. `UserContact` renders only existing lines, and the card condition is unchanged. A new test group checks the table and the card. The card test failed under mutation (contact block always rendered).
9. `— Bez vozača —`, not italic, in `Dodeli vozača` and `Novo vozilo`: PASS. Both option texts are changed. The assign test checks that the option has no `.empty-value` class or child, and the create test checks the option text.
10. The empty-value texts are in their cells' accessible text: PASS. `EmptyValue` is a plain `span` with no `aria-hidden` and no label. `toHaveAccessibleName` checks it on vehicle, driver, and user cells.
11. Existing tests pass, adjusted only for the new texts: PASS. The diff of existing tests changes only expected texts, the `—`-count checks rewritten as checks of the exact empty texts, and the selector `.contact > div` → `.contact > *` so that the `nije uneto` span is included. The full suite passed in this review.

### Tests and verification

- What the tests prove: the exact empty texts and the muted class in every listed place (table, narrow card, both dialogs), the picker option text and that it is not muted, accessible names of the cells, the italic style with sufficient contrast, `nowrap` in deadlines and the status cell but not on cards, and the user and driver card rules for leaving lines out.
- Not proven by tests: real rendering (italic font, colour, line breaks at real widths). jsdom applies no layout. This is covered only by the user's manual checks reported in the implementation record.
- Reproduced by this review, in the working tree from `C:\Projekti\TransportManager\TransportManager-fe` (upper-case drive letter):
  - `npm run lint`: PASS.
  - `npx tsc -p tsconfig.app.json --noEmit` (the type-check part of `npm run build`, without output): PASS.
  - `npm run check:api`: PASS.
  - `npx vitest run` (full suite): PASS, 47 files, 891 tests, 119 s.
  - Mutation 1: the user card always renders the contact block. Test "leaves the contact block out of the card of a user with neither email nor phone" failed as expected.
  - Mutation 2: `font-style: italic` removed from `.empty-value`. Test "shows an empty value as muted italic text…" failed as expected.
  - Both mutated files were restored from scratchpad copies, and their hashes match the originals.
- Not reproduced: `npm run build` in full (`vite build`), because it would overwrite the ignored `TransportManager-be/TransportManager.Api/wwwroot/`. The implementer reports it passed in both passes. Its other two steps (`check:api` and the type check) were reproduced.
- Reported by the implementer or user, not confirmed independently: the real-browser manual checks (pass 1 steps 7, 9, 12–16; pass 2 steps 6, 9, 10, all PASS; pass 1 step 6 FAIL, fixed in pass 2), and the headless Edge width measurements.
- Artifacts: Vitest may have updated its ignored cache under `node_modules`. The scratchpad backups were deleted. `git status` is the same before and after the review.

### Scope assessment

Within scope. All changes are the listed empty-value texts, the shared muted italic style, and the two `nowrap` rules with the `vehicle-status` cell class that the user approved in pass 2. One side effect is necessary for the contact rule: a user card with only one contact value no longer holds an empty, invisible line. The 1280 px layout was correctly left out.

### Completion-report assessment

Accurate. The changed-file list matches the diff against the base commit (16 frontend files plus the record). The base SHA is correct, and the test count (891) and passing results were reproduced. The record discloses that real rendering depends on manual checks, the lower-case path rerun, and the remaining 1280 px issue. Pass 1's "890 tests" and pass 2's "891" agree with pass 2 adding one test.

### Handoff

Ready to accept and proceed.

#### Commit proposal — Slice 11, Review 1

Include:

```
TransportManager-fe/src/components/AssignVehicleDriverDialog.test.tsx
TransportManager-fe/src/components/AssignVehicleDriverDialog.tsx
TransportManager-fe/src/components/ChangeVehicleStatusDialog.test.tsx
TransportManager-fe/src/components/ChangeVehicleStatusDialog.tsx
TransportManager-fe/src/components/CreateVehicleDialog.test.tsx
TransportManager-fe/src/components/CreateVehicleDialog.tsx
TransportManager-fe/src/components/DeactivateVehicleDialog.test.tsx
TransportManager-fe/src/components/ExpiryDate.tsx
TransportManager-fe/src/pages/DriversPage.test.tsx
TransportManager-fe/src/pages/DriversPage.tsx
TransportManager-fe/src/pages/UsersPage.test.tsx
TransportManager-fe/src/pages/UsersPage.tsx
TransportManager-fe/src/pages/VehiclesPage.test.tsx
TransportManager-fe/src/pages/VehiclesPage.tsx
TransportManager-fe/src/styles/_lists.scss
TransportManager-fe/src/styles/listStyles.test.tsx
docs/features/ui-restyle/slices/11-muted-text-for-empty-values.implementation.md
docs/features/ui-restyle/slices/11-muted-text-for-empty-values.review.md
```

Do not include: ignored build output in `TransportManager-be/TransportManager.Api/wwwroot/` (rewritten by `npm run build`), `.claude/settings.local.json`, `.vs/`, `Tests/TransportManager.Api.Tests/bin/`. Nothing unexpected was found.

Suggested commit message:

```
feat(ui-restyle): show empty values as muted text instead of a dash

Lists, narrow-screen cards, and dialogs show a muted italic text for an
empty value: Bez vozača, Bez vozila, Nepoznat status, and nije uneto, and
nema / nepoznat in the Dodeli vozača and status change dialogs. The user
contact column shows only existing values, or one nije uneto. The driver
picker option reads — Bez vozača —. Deadlines and the unknown status stay
on one line in the vehicle table.
```
