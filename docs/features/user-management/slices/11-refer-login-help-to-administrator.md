# Slice 11 — Login page refers users to an administrator

## Goal

A user who cannot sign in learns from the login page that an administrator can help, now that administrators can reset passwords and unlock accounts.

## What to build

Change the permanent lockout explanation on the login page to the full confirmed text:

`Nakon 5 neuspešnih pokušaja nalog se privremeno zaključava na 15 minuta. Ako ne možete da se prijavite, sačekajte 15 minuta i pokušajte ponovo ili se obratite administratoru.`

The text is the same for everyone and does not depend on any sign-in result, so the uniform `SIGN_IN_FAILED` response is not affected.

## Acceptance criteria

- The login page always shows the full text above, including `ili se obratite administratoru`.
- The text is the same before and after a failed sign-in, and the failed-sign-in message and response are unchanged.

## Affected boundaries

- Frontend (login page)

This is not an implementation checklist.

## Blocked by

- Slice 09 — Reset a user's password
- Slice 10 — Unlock a user

## Out of scope

- Any backend change
- Any other login-page text or behavior

## Verification

- Update the existing login text assertion in the frontend tests to the new text and run `npm test`.
- Run `npm run build` and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — the login-page text must ship together with or after the administrator unlock and reset actions
