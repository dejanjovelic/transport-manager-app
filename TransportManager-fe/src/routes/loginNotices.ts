// Notices the login page shows when the session ends with `state: { notice: <key> }`.
// New session-ended reasons add a key here.
export const loginNotices = {
  passwordChanged: "Lozinka je uspešno promenjena. Prijavite se novom lozinkom.",
  sessionEndedPasswordUnchanged: "Sesija više nije važeća. Lozinka nije promenjena. Prijavite se ponovo.",
  sessionEndedPasswordMaybeChanged:
    "Sesija više nije važeća. Lozinka je možda promenjena — prvo pokušajte da se prijavite novom lozinkom, a ako to ne uspe, dosadašnjom.",
  sessionExpired:
    "Sesija je istekla ili više nije važeća. Izmene koje niste sačuvali su izgubljene. Prijavite se ponovo.",
} as const;

export type LoginNotice = keyof typeof loginNotices;

export type LoginNoticeState = { notice: LoginNotice };

export function readLoginNotice(state: unknown): string | null {
  const notice = (state as Partial<LoginNoticeState> | null)?.notice;
  return notice !== undefined && Object.hasOwn(loginNotices, notice)
    ? loginNotices[notice]
    : null;
}
