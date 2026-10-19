// Time sources for the session lifecycle. Deadlines use the monotonic clock so that a
// changed system time cannot move them; the wall clock is used only to notice that the
// computer slept while the monotonic clock may have stood still.
export interface SessionClock {
  monotonicNow(): number;
  wallNow(): number;
}

const systemClock: SessionClock = {
  monotonicNow: () => performance.now(),
  wallNow: () => Date.now(),
};

let currentClock: SessionClock = systemClock;

export const sessionClock: SessionClock = {
  monotonicNow: () => currentClock.monotonicNow(),
  wallNow: () => currentClock.wallNow(),
};

/** Replaces the time sources; intended for tests only. */
export function setSessionClock(clock: SessionClock | null) {
  currentClock = clock ?? systemClock;
}
