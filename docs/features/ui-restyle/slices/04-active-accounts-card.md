# Slice 04 — Show the active-accounts card on the user list

## Goal

On `/korisnici`, the line `Aktivnih naloga: N` and the separate over-limit warning are replaced by the mockup's `Aktivni nalozi` card with `N / 6`, a progress bar, and a note that states how many places are free or that the limit is reached or exceeded.

## What to build

- The card is labelled `Aktivni nalozi` and shows `N / 6`, where `N` is the list reply's `activeAccountCount`, the same whatever filter is selected. As today, it appears only once the list has loaded.
- Note under the count:
  - fewer than six: `Slobodnih mesta: {6 − N}.` (for example `Slobodnih mesta: 2.`);
  - exactly six: `Dostignut je najveći dozvoljeni broj aktivnih naloga.`;
  - more than six: `Aktivno je {N} naloga, a dozvoljeno je najviše 6. Broj aktivnih naloga može se smanjiti samo deaktivacijom.`, announced as an alert (`role="alert"`). It replaces the separate warning paragraph.
- At six the card uses the mockup's amber state, above six its red state. The bar fills to at most 100 %, is decorative, and is hidden from screen readers. On a narrow screen the bar is hidden, as in the mockup.
- Text on the amber and red states has a contrast ratio of at least 4.5:1 against its background.
- The reason bubbles of the blocked `Novi korisnik` and `Ponovo aktiviraj` stay unchanged.

## Acceptance criteria

- With 4 active accounts the card shows `4 / 6` and `Slobodnih mesta: 2.`; with 6 it shows `Dostignut je najveći dozvoljeni broj aktivnih naloga.` in the amber state; with 7 it shows the over-limit text as an alert in the red state, and no separate warning paragraph exists.
- The count does not change when the status, role, or search filter changes.
- The card is absent until the list has loaded and absent when the list request fails.
- The bar is hidden from screen readers and never exceeds 100 %.
- The amber and red text colours reach 4.5:1 contrast (checked against the chosen SCSS values).

## Affected boundaries

- Frontend (user list page, styles)

This is not an implementation checklist.

## Blocked by

- Slice 03 — Show the user list in the new look

## Out of scope

- The mockup's texts `Može još …`, `Dostignut limit — …`, and `Upozorenje: više od 6 aktivnih naloga.` (not used)
- Any change to the limit rules or to the blocked buttons' reasons

## Verification

- Frontend tests for the three notes, the alert role above six, the filter-independent count, the absence before loading and on failure, and the bar hidden from screen readers.
- Contrast ratios of the amber and red text colours checked and stated in the implementation report.
- Run `npm run build`, `npm run lint`, and `npm test`.

## Source decisions

- `docs/DESIGN.md` — "Application look and navigation": "Active-accounts card"
- `docs/DESIGN.md` — "Authentication, sessions, and users" (active-account limit and over-limit warning)
