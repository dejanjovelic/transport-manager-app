// Notices the login page shows when a page sends the user there with
// `state: { notice: <key> }`. New session-ended reasons add a key here.
export const loginNotices = {
  sessionEndedPasswordUnchanged: "Sesija više nije važeća. Lozinka nije promenjena. Prijavite se ponovo.",
} as const;

export type LoginNotice = keyof typeof loginNotices;

export type LoginNoticeState = { notice: LoginNotice };

export function readLoginNotice(state: unknown): string | null {
  const notice = (state as Partial<LoginNoticeState> | null)?.notice;
  return notice !== undefined && Object.hasOwn(loginNotices, notice)
    ? loginNotices[notice]
    : null;
}
