# Slice 02 — Restyle the screens without the side menu, the session warnings, and the centred dialogs: implementation record

## Pass 1 - 2026-11-22 - initial

### Implemented

Slice 02, "Restyle the screens without the side menu, the session warnings, and the centred dialogs".

- Sign-in (`/login`), the mandatory password change (`/promena-lozinke`), and both start-up session screens (`Provera sesije...`, and `Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.` with `Pokušaj ponovo`) show one centred card in the mockup's style. The brand is on top: the blue square with the `truck` icon and `TransportManager`. None of them shows the side menu. On a screen of 860 px or less, the card spans the width.
- The idle and absolute session warnings and the `Provera sesije` screen that hides the content have the mockup's confirmation-dialog card look, with a decorative icon circle above the title:
  - idle warning: `clock`;
  - absolute warning: `hourglass`;
  - `Provera sesije`: `shield-check`.

  The warnings stay at the top of the screen.
- The connection notice is a notice strip: a pale red strip with a thin red border, a decorative `wifi-off` icon, the unchanged text, and `Pokušaj ponovo`. The start-up connection failure uses the same strip inside the card.
- The shared `Dialog` component takes an optional icon and colour, drawn as a circle above the title and hidden from screen readers. It has the mockup's card, shadow, dimmed backdrop, and right-aligned buttons. The icons:

  | Dialog | Icon | Colour |
  |---|---|---|
  | `Deaktiviraj` | `user-minus` | amber |
  | `Ponovo aktiviraj` | `user-check` | green |
  | `Promeni ulogu` | `shield` | blue |
  | `Resetuj lozinku` | `key-round` | amber |
  | `Otključaj` | `lock-open` | blue |
  | one-time password dialog | `key-round` | green |
  | `Novi korisnik` | `user-plus` | blue |
  | `Izmeni podatke` | `user-pen` | blue |

  The confirm button of `Deaktiviraj` is red.

No text, field, button, role, focus rule, Tab order, or Escape behavior changed.

### Decisions

No material decision was open. The user approved the preview on 2026-11-22, together with three look choices, which are now recorded in `docs/DESIGN.md` under "Application look and navigation":

1. **Notice strip.** The mockup has no element of that name. The strip is built from mockup parts (described above) and stays at the top. Recorded under "Screens without the side menu".
2. **Position of the session warnings.** They keep the top position, above every centred dialog and the side panel, and are never centred, where they would cover an open centred dialog. Recorded under "Screens without the side menu".
3. **Icons of the dialogs the design did not name.** The one-time password dialog gets `key-round` in green, `Novi korisnik` gets `user-plus`, and `Izmeni podatke` gets `user-pen`. Recorded under "Centred dialogs".

Additions the user made at approval, and how each was handled:

1. **Brand name in tests.**
   - No existing test looks for the name `TransportManager` or for the text `TM`. A search for `TransportManager`, `TM`, and `brand` in every `*.test.ts` and `*.test.tsx` file under `TransportManager-fe/src` found no match.
   - The side menu has rendered the name split (`Transport<span>Manager</span>`) since Slice 01, without any test reading it.
   - The existing sign-in and side-menu tests pass unchanged: 438 of 438 existing tests pass on the branch.
   - The new tests read the name with `toHaveTextContent("TransportManager")` on the brand element. That check joins the text of the child elements, so the split name matches.
2. **Start-up screen attributes.** Checked against `master` (`TransportManager-fe/src/routes/AuthRoutes.tsx`):
   - the `Provera sesije...` element had no `role`, `aria-live`, or `aria-busy`, and still has none;
   - the connection-failure element had `role="alert"` and no `aria-live` or `aria-busy`, and still has exactly that.

   The new tests in `ScreensWithoutMenu.test.tsx` assert both states.
3. **Timing.** See "Verification performed". Note: the Operator redirect test is in `TransportManager-fe/src/pages/UsersPage.test.tsx` ("sends a normal Operator session to the home page without a message"), not in `App.test.tsx`. No test in `App.test.tsx` is about an Operator redirect, so the `UsersPage` test was measured. No test failed in any run.
4. **The look choices in `docs/DESIGN.md`.** Done, as listed above.
5. **Accessible description.** No dialog sets `aria-describedby` on the dialog element. `Dialog` never set it, and no caller passes one; the two `aria-describedby` attributes in the dialogs are on form fields. The new `Dialog` test therefore checks two things:
   - the `aria-describedby` attribute is the same with and without an icon (absent);
   - the accessible description is empty.

   It also checks that the accessible name is the title only, and that the first control still receives focus.

### Changed files

Frontend source:

- `TransportManager-fe/src/components/Brand.tsx` (new): the brand (logo square with `Truck`, name). It is shared by the side menu and the centred cards, so the brand markup exists once.
- `TransportManager-fe/src/layouts/AppLayout.tsx`: uses `Brand` instead of its inline copy. The markup is identical.
- `TransportManager-fe/src/pages/LoginPage.tsx`: `Brand` replaces the old `TM` square and the `TransportManager` eyebrow line.
- `TransportManager-fe/src/pages/PasswordChangeRequiredPage.tsx`: `Brand` above the existing name line.
- `TransportManager-fe/src/routes/AuthRoutes.tsx`: the start-up screens render inside `main.auth-page > section.auth-card` with `Brand`. The connection failure is a notice strip with a decorative `WifiOff` icon. The roles and texts are unchanged.
- `TransportManager-fe/src/components/ConnectionNotice.tsx`: notice-strip class and a decorative `WifiOff` icon.
- `TransportManager-fe/src/components/SessionLifetimeMonitor.tsx`: decorative icon circles in both warnings and on `Provera sesije`. The content of `Provera sesije` is wrapped in a `div.session-check__card`, so the opaque full-screen section can centre the card. The section keeps its role and name.
- `TransportManager-fe/src/components/Dialog.tsx`: optional `icon` and `tone` props, rendered as an `aria-hidden` circle before the title.
- `TransportManager-fe/src/components/ChangeUserRoleDialog.tsx`, `CreateUserDialog.tsx`, `DeactivateUserDialog.tsx`, `EditUserProfileDialog.tsx`, `ReactivateUserDialog.tsx`, `ResetUserPasswordDialog.tsx`, `TemporaryPasswordDialog.tsx`, `UnlockUserDialog.tsx` (all under `TransportManager-fe/src/components/`): pass their icon and colour. `DeactivateUserDialog.tsx` also gives its confirm button the existing `danger` class.
- `TransportManager-fe/src/styles/main.scss`:
  - the auth card gets the mockup's border, radius, and shadow, and a full-width narrow rule;
  - a shared confirmation-card placeholder (`%confirmation-card`) is used by `.dialog`, `.session-warning`, and `.session-check__card`;
  - new `.dialog__icon` colours and `.notice-strip`;
  - the dialog backdrop uses the mockup colour;
  - the unused `.brand-mark` and `.route-status` rules are removed.

  `.eyebrow` is unchanged, because the home, drivers, and users pages still use it.

Tests:

- `TransportManager-fe/src/test/dialogIcon.ts` (new): the shared check `expectDialogIcon`.
- `TransportManager-fe/src/routes/ScreensWithoutMenu.test.tsx` (new).
- `TransportManager-fe/src/styles/authCardStyles.test.ts` (new).
- `TransportManager-fe/src/components/Dialog.test.tsx` and the seven dialog test files, plus `TransportManager-fe/src/context/TemporaryPasswordContext.test.tsx`: one icon test each.

Design record: `docs/DESIGN.md` (the three look decisions).

Implementation record: this file.

### Tests added or changed

No existing assertion was changed. New tests:

- `ScreensWithoutMenu.test.tsx`, four tests. `/login`, `/promena-lozinke`, the pending start-up check, and the start-up connection failure each show the brand as the first element of the card, with:
  - the `TransportManager` name;
  - the truck logo hidden from screen readers;
  - no `Meni` navigation and no shared layout.

  The start-up check has no `role`, `aria-live`, or `aria-busy`. The failure is a `role="alert"` with the unchanged text, no `aria-live` or `aria-busy`, a hidden icon, and `Pokušaj ponovo`.
- `authCardStyles.test.ts`: the compiled CSS gives `.auth-card` `width: 100%` inside the 860 px media query. jsdom, the browser simulation the tests run in, applies no CSS, so the test reads the compiled stylesheet. This follows the existing `sideMenuStyles.test.ts`.
- `Dialog.test.tsx`, "dialog icon" group:
  - the circle is above the title, hidden from screen readers, and has the requested icon and colour;
  - with an icon, the accessible name (title only), `aria-describedby`, the accessible description (empty), and first focus are the same as without one.
- One test per dialog: `ChangeUserRoleDialog.test.tsx` (`shield`), `CreateUserDialog.test.tsx` (`user-plus`), `DeactivateUserDialog.test.tsx` (`user-minus`), `EditUserProfileDialog.test.tsx` (`user-pen`), `ReactivateUserDialog.test.tsx` (`user-check`), `ResetUserPasswordDialog.test.tsx` (`key-round`), `UnlockUserDialog.test.tsx` (`lock-open`), and `TemporaryPasswordContext.test.tsx` (`key-round`, green). Each opens the real dialog in the app and checks its icon circle. The deactivation test also checks that `Deaktiviraj` has the red `danger` style and `Otkaži` does not.

### Verification performed

All checks below ran on the final code, in the working tree, unless marked otherwise.

| Check | Result |
|---|---|
| `npm run build` (includes `check:api` and `tsc -b`) | PASS. An earlier run failed type checking in the new `ScreensWithoutMenu.test.tsx` (the mocked restricted session lacked computed deadlines). It was fixed with the existing `withDeadlines` fixture, and every check below was rerun after that fix. |
| `npm run lint` | PASS |
| `npm test`, full suite, run 1 | PASS, 453/453 (438 existing and 15 new) |
| `npm test`, full suite, run 2 | PASS, 453/453 |
| Baseline on `master`, full suite, two runs | PASS, 438/438 both times |
| Timing comparison, three files alone (`UsersPage.test.tsx`, `DialogSessionInteraction.test.tsx`, `App.test.tsx`), alternating master and branch three times | PASS, 99/99 in each of the six runs |

The master side of the timing comparison ran in a copy of `master`'s frontend extracted with `git archive` into the scratchpad, linked to the repository's `node_modules`. The link was removed afterwards, and the repository was not changed.

**Timing.** All times are in milliseconds.

*Full-suite runs.* These are not comparable, because the machine load differed: the second master run was 2.6 times slower than the first.

| Test | master 1 | master 2 | branch 1 | branch 2 |
|---|---|---|---|---|
| `UsersPage` "sends a normal Operator session to the home page without a message" | 422 | 3344 | 1149 | 1308 |
| `UsersPage` "requests the list with each changed control and returns to the first page" | 1106 | 2983 | 2082 | 2054 |
| `DialogSessionInteraction`, sum of all 32 tests | 12866 | 33736 | 27671 | 28137 |

*Controlled comparison.* Only the three files, master and branch alternating:

| Test | master 1 | branch 1 | master 2 | branch 2 | master 3 | branch 3 |
|---|---|---|---|---|---|---|
| Operator redirect | 159 | 399 | 355 | 396 | 333 | 399 |
| "requests the list with each changed control..." | 899 | 1104 | 1051 | 1011 | 1032 | 989 |
| `DialogSessionInteraction`, sum of 32 | 10619 | 11941 | 11256 | 11280 | 11327 | 11585 |
| `DialogSessionInteraction`, slowest single test | 511 | 852 | 755 | 767 | 764 | 791 |

Reading:

- The Operator redirect is about 50–60 ms slower on the branch: about 400 ms against about 340 ms, not counting master's first run at 159 ms.
- The list-controls test shows no difference.
- The `DialogSessionInteraction` sum is about 0–3 % slower.
- The slowest single test stays under 0.9 s, far from the 3-second Testing Library wait limit.
- No test failed in any of the ten runs.

Artifacts created or overwritten:

- `npm run build` overwrote the backend's `TransportManager-be/TransportManager.Api/wwwroot/`, which Git ignores.
- The Vitest cache and `node_modules/.tmp/*.tsbuildinfo` were updated (ignored).
- The logs, JSON reports, and the master copy are in the session scratchpad only.

Manual check in a real browser: NOT VERIFIED. The script is below.

### Acceptance criteria status

1. `/login`, `/promena-lozinke`, and both start-up session screens show the centred card with the brand, and none shows the side menu: **PASS** (the four `ScreensWithoutMenu` tests). Visual look: NOT VERIFIED, manual script steps 5–9 and 27–30.
2. Every text, field, and button of these screens is unchanged, and the existing tests pass without changes to what they assert: **PASS**. All 438 existing tests pass, and no existing assertion was edited. The only text change is that the separate `TransportManager` line on sign-in became the brand, which shows the same name.
3. The session warnings and the hiding `Provera sesije` screen use the centred-dialog look, and their focus, Tab order, and Escape behavior are unchanged, also above an open dialog: **PASS** for behavior (the unchanged `SessionLifetimeMonitor`, `DialogSessionInteraction`, and `SessionLoss` tests). Look: NOT VERIFIED, manual part B.
4. The connection notice uses the notice-strip look and keeps its text and `Pokušaj ponovo`: **PASS** for text and retry (existing tests, and the start-up failure test). Look: NOT VERIFIED, manual steps 8 and 22–25.
5. Each listed centred dialog shows its icon circle, title, and right-aligned buttons; `Deaktiviraj`'s confirm button is red; the icons are hidden from screen readers: **PASS** (the eight per-dialog icon tests, the deactivation red-button test, the `Dialog` icon tests, and the existing right-aligned `.dialog-actions`). Look: NOT VERIFIED, manual part A.
6. On a narrow screen the sign-in card spans the width: **PASS** on the compiled CSS (`authCardStyles.test.ts`). Real rendering: NOT VERIFIED, manual step 6.

#### Manual test script (real browser, Edge or Chrome)

The script creates a test account and changes it, so it starts with a database backup and ends by restoring it. Part A uses the normal session profile. Part B uses the short session profile and starts with a fresh sign-in. Its sessions last at most 8 minutes, so part B is timed.

Before you start: you need your administrator account, and the user list must show `Aktivnih naloga:` with a number below 6, because step 11 creates one active account.

**Preparation**

1. Stop the backend if it is running (Ctrl+C in its terminal).
   Expected: the process ends.
2. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`, copy `transport-manager.db` and, if they exist, `transport-manager.db-wal` and `transport-manager.db-shm` into a new folder, for example `C:\Temp\tm-backup-restyle02`.
   Expected: the copies exist.
3. In `C:\Projekti\TransportManager\TransportManager-fe`, run `npm run build`.
   Expected: `✓ built`.
4. From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api`.
   Expected: the app listens on `https://localhost:7155`.

**Part A: screens and dialogs (normal profile)**

5. Open a new browser window at full width. Type `https://localhost:7155/login` and press Enter.
   Expected: the light grey page with one white card in the centre, with rounded corners and a soft shadow.
   - At the top of the card: a blue square with a white truck, and `TransportManager` with `Manager` in blue.
   - Below that: `Prijava`, the intro text, `Korisničko ime`, `Lozinka`, `Prijavi se`, and the lockout text.
   - There is no side menu, and no `TM` square.
6. Press F12, then Ctrl+Shift+M (device toolbar), and set the width to 375.
   Expected: the card spans the full width, with a small margin on both sides. There is no horizontal scrolling, and every text is the same.
7. Set the width back to a wide window (close the device toolbar with Ctrl+Shift+M).
   Expected: the card is centred again, about 450 px wide.
8. In DevTools, open the **Network** tab, open **Network request blocking** (⋮ › More tools › Network request blocking), tick **Enable network request blocking**, and add the pattern `*/api/auth/session`. Type `https://localhost:7155/` and press Enter.
   Expected: the same card with the brand, and inside it a pale red strip with a "no Wi-Fi" icon, `Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.`, and `Pokušaj ponovo`. There is no side menu.
9. Untick **Enable network request blocking**, then click `Pokušaj ponovo`.
   Expected: the `Prijava` card. While it checks, `Provera sesije...` may appear for a moment in the same card with the brand.
10. Sign in as your administrator (`Korisničko ime`, `Lozinka`, `Prijavi se`). In the side menu, click `Korisnici`.
    Expected: the user list. Note the number in `Aktivnih naloga: N`; it must be below 6.
11. Click `Novi korisnik`.
    Expected: a centred white card over the darkened page.
    - Above the title: a round light-blue circle with a "user plus" icon.
    - The title `Novi korisnik`, the fields, and `Otkaži` and `Sačuvaj` on the right at the bottom.
12. Fill in `Korisničko ime` `test.restyle`, `Ime` `Test`, `Prezime` `Restyle`, choose `Uloga` `Operater`, and click `Sačuvaj`.
    Expected: the dialog `Privremena lozinka`, with a light-green circle and a key icon above the title, the username and the password, and `Kopiraj` and `Lozinka je kopirana, zatvori` on the right.
13. Write the temporary password down, then click `Lozinka je kopirana, zatvori`.
    Expected: the dialog closes, and `Test Restyle` is in the list.
14. On the `test.restyle` row, click `Izmeni podatke`.
    Expected: a centred card with a light-blue circle and a "user with pen" icon, then the title `Izmena podataka korisnika`. Press Escape: it closes.
15. On the same row, click `Promeni ulogu`.
    Expected: a light-blue circle with a shield icon, the title `Promena uloge korisnika`, and the buttons on the right. Click `Otkaži`.
16. On the same row, click `Resetuj lozinku`.
    Expected: an amber circle with a key icon, the title `Resetovanje lozinke`, and `Otkaži` and `Resetuj lozinku` on the right. Click `Otkaži`.
17. On the same row, click `Deaktiviraj`.
    Expected: an amber circle with a "user minus" icon, the title `Deaktivacija korisnika`, a white `Otkaži`, and a **red** `Deaktiviraj` on the right.
18. Set the width to 375 (Ctrl+Shift+M, width 375) while the dialog is open.
    Expected: the dialog fills the width with a small margin. The buttons stay on the right and wrap if needed. Then close the device toolbar.
19. Click the red `Deaktiviraj`.
    Expected: the dialog closes, and the row disappears from the `Aktivni` list.
20. Set `Status` to `Neaktivni`. On the `test.restyle` row, click `Ponovo aktiviraj`.
    Expected: a light-green circle with a "user check" icon, the title `Ponovna aktivacija korisnika`, and `Otkaži` and `Aktiviraj` on the right.
21. Click `Aktiviraj`.
    Expected: the `Privremena lozinka` dialog again, with the green key circle. Write down the new password and click `Lozinka je kopirana, zatvori`.
22. In **Network request blocking**, tick **Enable network request blocking**, remove the earlier pattern, and add `*/api/users*`. Set `Status` to `Svi`.
    Expected: at the top of the screen, a pale red strip with rounded corners and a thin red border, with the "no Wi-Fi" icon, `Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.`, and `Pokušaj ponovo` on the right.
23. Set the width to 375.
    Expected: the strip fits the width. The button moves below the text if there is no room. Then close the device toolbar.
24. Untick **Enable network request blocking**, then click `Pokušaj ponovo` in the strip.
    Expected: the strip disappears, and the list of all accounts appears.
25. Click `Odjavi se` in the side menu.
    Expected: the `Prijava` card.
26. Sign in as `test.restyle` with a **wrong** password five times.
    Expected: the generic failure each time. After the fifth attempt the account is locked.
27. Sign in as your administrator, open `Korisnici`, and on the `test.restyle` row click `Otključaj`.
    Expected: a light-blue circle with an open-lock icon, the title `Otključavanje korisnika`, and `Otkaži` and `Otključaj` on the right. Click `Otključaj`.
28. Click `Odjavi se`, then sign in as `test.restyle` with the password from step 21.
    Expected: the `/promena-lozinke` screen as one centred card with the brand on top.
    - Below the brand: `Test Restyle`, the title `Promena lozinke je obavezna`, the intro text, the two password fields, the policy text, `Promeni lozinku`, and `Odjavi se`.
    - There is no side menu.
29. Set the width to 375.
    Expected: the card spans the width. Then close the device toolbar.
30. Click `Odjavi se`. Do not change the password.
    Expected: the `Prijava` card.

**Part B: session warnings above a dialog (short profile, fresh sign-in, about 9 minutes)**

31. Stop the backend (Ctrl+C). From `C:\Projekti\TransportManager`, run `dotnet run --project TransportManager-be/TransportManager.Api --launch-profile https-short-session`.
    Expected: the app listens on `https://localhost:7155`. In this profile, a session ends after 3 minutes without activity or 8 minutes after sign-in. A warning appears 1 minute before each.
32. Reload the browser tab (F5), sign in as your administrator, and note the time (T0). Open `Korisnici`. On the `test.restyle` row, click `Deaktiviraj`. Then do not touch the mouse or keyboard.
    Expected: the deactivation dialog with the amber circle is open.
33. Wait until about T0 + 2 minutes.
    Expected: at the top of the screen, above the dimmed page and the dialog, a white card with rounded corners and a shadow.
    - It has an amber circle with a clock, `Sesija uskoro ističe zbog neaktivnosti`, the countdown text, and `Nastavi sesiju` on the right at the bottom.
    - The dialog is still visible below it, not covered.
34. Press Tab several times.
    Expected: focus moves through `Otkaži`, `Deaktiviraj`, and `Nastavi sesiju`, then back to `Otkaži`.
35. Move focus to `Nastavi sesiju` with Tab and press Escape.
    Expected: nothing happens. The warning and the dialog stay.
36. Press Enter on `Nastavi sesiju`.
    Expected: the warning disappears, and focus returns to the dialog control it last left. The dialog stays open.
37. Wait until about T0 + 7 minutes. Each time the inactivity warning appears again, click `Nastavi sesiju`.
    Expected: at T0 + 7 minutes, a card at the top with an amber circle with an hourglass, `Sesija uskoro ističe`, and the text about the maximum duration. It has no button. The dialog is still visible below.
38. In **Network request blocking**, tick **Enable network request blocking** and add the pattern `*/api/auth/session`. Wait until T0 + 8 minutes.
    Expected: the whole screen turns light grey and the page and the dialog are hidden. In the centre is a white card with a light-blue circle with a shield-and-tick icon and `Provera sesije`, then the connection text `Veza sa serverom nije dostupna, pa nije moguće proveriti...`, and `Pokušaj ponovo` on the right.
39. Press Tab and Escape.
    Expected: focus can reach only `Pokušaj ponovo`. Escape does nothing, and the dialog does not return.
40. Untick **Enable network request blocking**, then click `Pokušaj ponovo`.
    Expected: the `Prijava` card with the notice that the session has expired.

**Restore**

41. Stop the backend (Ctrl+C).
    Expected: the process ends.
42. In `C:\Projekti\TransportManager\TransportManager-be\TransportManager.Api`:
    - delete `transport-manager.db`;
    - delete `transport-manager.db-wal` and `transport-manager.db-shm` if present;
    - copy the files from `C:\Temp\tm-backup-restyle02` back.

    If the backup had no `-wal` or `-shm` file, make sure none is left in the folder.
    Expected: the `test.restyle` account no longer exists on the next start.

Report the number of every step whose result differs from the expected one, with a short description or a screenshot.

### Scope check

The change stays inside the slice: frontend only, on the screens, warnings, notices, and dialogs named by the slice, and their styles.

The side menu's brand now comes from the shared `Brand` component. Its markup is identical to before; the change avoids a second copy of the brand that this slice would otherwise add.

The side panel (Slice 07) and every session rule, text, and dialog behavior are untouched. `.eyebrow` was left unchanged, because the home, drivers, and users pages use it.

### Remaining issues

- The manual browser check is NOT VERIFIED until the user reports back.
- Between 768 px and 860 px wide, the older rule `@media (min-width: 48rem) { .auth-card { padding: 2.75rem } }` still sets the auth card's padding, because it comes later in `main.scss` than the new narrow rule. The card still spans the width there; only its inner padding is larger than on a phone. This is cosmetic and left as found.

### Git state

- Branch: `claude/ui-restyle-screens-without-menu-and-dialogs`, created from `master` at `b5aa09bce2be54b6d0ad8745ece46a70d061567d`.
- HEAD: `b5aa09bce2be54b6d0ad8745ece46a70d061567d` (no commits on the branch).
- The working tree contains only the files listed under "Changed files", with no unrelated changes.
- No commit, push, merge, or stash was made.

### Handoff

Ready for review-slice. The manual browser script above is outstanding.
