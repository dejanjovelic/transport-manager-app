import type { AuthenticatedSession, CurrentSession } from "../api/authentication";
import { sessionClock } from "../utils/sessionClock";
import { toSessionDeadlines, type SessionDeadlines } from "../utils/sessionDeadlines";

/** The confirmed defaults: 30 minutes idle, 8 hours absolute, warning 5 minutes before. */
export const defaultLifetime = {
  idleExpiresInSeconds: 30 * 60,
  absoluteExpiresInSeconds: 8 * 60 * 60,
  warningLeadSeconds: 5 * 60,
} as const;

export function withDeadlines(session: CurrentSession): AuthenticatedSession {
  return { ...session, deadlines: toSessionDeadlines(session, sessionClock.monotonicNow()) };
}

export function freshDeadlines(): SessionDeadlines {
  return toSessionDeadlines(defaultLifetime, sessionClock.monotonicNow());
}
