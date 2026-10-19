import type { components } from "../api/generated/api-schema";

type SessionLifetime = components["schemas"]["SessionLifetimeDto"];

/** Session deadlines on the monotonic clock (see `sessionClock`), in milliseconds. */
export interface SessionDeadlines {
  idleExpiresAt: number;
  absoluteExpiresAt: number;
  warningLeadMs: number;
  /** When the response these deadlines come from was received. */
  receivedAt: number;
}

export type SessionPhase =
  | { kind: "active" }
  | { kind: "idle-warning"; remainingMs: number }
  | { kind: "absolute-warning"; remainingMs: number }
  | { kind: "expired" };

/**
 * Converts the server's remaining seconds into local deadlines. Called exactly once per
 * response, with the monotonic time at which that response was received.
 */
export function toSessionDeadlines(lifetime: SessionLifetime, receivedAt: number): SessionDeadlines {
  const absoluteExpiresAt = receivedAt + Number(lifetime.absoluteExpiresInSeconds) * 1000;
  return {
    idleExpiresAt: Math.min(
      receivedAt + Number(lifetime.idleExpiresInSeconds) * 1000,
      absoluteExpiresAt,
    ),
    absoluteExpiresAt,
    warningLeadMs: Number(lifetime.warningLeadSeconds) * 1000,
    receivedAt,
  };
}

export function sessionPhase(deadlines: SessionDeadlines, now: number): SessionPhase {
  const { idleExpiresAt, absoluteExpiresAt, warningLeadMs } = deadlines;
  const expiresAt = Math.min(idleExpiresAt, absoluteExpiresAt);
  if (now >= expiresAt) {
    return { kind: "expired" };
  }
  if (expiresAt - now > warningLeadMs) {
    return { kind: "active" };
  }
  // The warning starts a lead before the earlier deadline. When the absolute deadline is
  // less than a lead after the idle one, continuing gains less than the lead, so the
  // absolute warning applies from the start and the dialog never switches.
  return {
    kind: absoluteExpiresAt - idleExpiresAt < warningLeadMs ? "absolute-warning" : "idle-warning",
    remainingMs: expiresAt - now,
  };
}

/** Milliseconds until the session phase can next change, or 0 when it already expired. */
export function nextPhaseChangeIn(deadlines: SessionDeadlines, now: number): number {
  const { idleExpiresAt, absoluteExpiresAt, warningLeadMs } = deadlines;
  const moments = [
    idleExpiresAt - warningLeadMs,
    absoluteExpiresAt - warningLeadMs,
    Math.min(idleExpiresAt, absoluteExpiresAt),
  ].filter((moment) => moment > now);
  return moments.length === 0 ? 0 : Math.min(...moments) - now;
}

export function formatCountdown(remainingMs: number): string {
  const totalSeconds = Math.max(0, Math.ceil(remainingMs / 1000));
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return `${String(minutes).padStart(2, "0")}:${String(seconds).padStart(2, "0")}`;
}
