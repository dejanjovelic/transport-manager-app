import { Clock, Hourglass, ShieldCheck } from "lucide-react";
import { useCallback, useEffect, useRef, useState, type PropsWithChildren } from "react";
import { useAuth } from "../context/AuthContextDefinition";
import { PopUpProvider } from "../context/PopUpContext";
import { sessionClock } from "../utils/sessionClock";
import {
  formatCountdown,
  nextPhaseChangeIn,
  sessionPhase,
  type SessionDeadlines,
  type SessionPhase,
} from "../utils/sessionDeadlines";
import { ConnectionNotice } from "./ConnectionNotice";
import { DialogUnderlay } from "./DialogLayer";
import { useDialogLayer } from "./DialogLayerDefinition";

/** At most one activity renewal per window; the first interaction after it renews at once. */
export const heartbeatThrottleMs = 60_000;
const wakeCheckIntervalMs = 5_000;
/** A larger gap between wall-clock and monotonic progress means the computer slept. */
const wakeJumpThresholdMs = 5_000;
/** The longest the check before a warning may hold it back; then it shows from the local deadline. */
export const warningCheckCapMs = 5_000;
/**
 * At local zero the server may still answer 200 with 0 seconds, because it rounds down.
 * Such an answer is checked again no sooner than this after it was received...
 */
const expiryRecheckSpacingMs = 1_000;
/** ...and local zero gets at most this many automatic checks: the first and three follow-ups. */
const maxExpiryChecks = 4;

type WarningKind = "idle-warning" | "absolute-warning";

interface ContinuationFailure {
  deadlines: SessionDeadlines | null;
  outcome: "unreachable" | "server-error";
}

/**
 * Enforces the client side of the session lifecycle for private routes: warnings before
 * idle and absolute expiry, renewal after genuine user activity, and hiding private
 * content (without unmounting it) when the local deadline passes until the server answers.
 */
export function SessionLifetimeMonitor({ children }: PropsWithChildren) {
  const {
    session,
    checkingSession,
    connectionProblem,
    sessionLossPending,
    recheckSession,
    renewSession,
    lastRenewalAttemptAt,
  } = useAuth();
  const deadlines = session?.deadlines ?? null;
  // A visible warning joins the Tab cycle of an open dialog, which never covers it.
  const warningRef = useDialogLayer()?.companionRef;
  const [now, setNow] = useState(() => sessionClock.monotonicNow());
  // The warning whose check has answered, or outlasted its cap, since the session last left
  // the warnings. Only that warning is shown, so a warning never appears before its check.
  const [checkedWarning, setCheckedWarning] = useState<WarningKind | null>(null);
  const warningCheck = useRef<object | null>(null);
  // The failed continuation and the deadlines it was for; a later renewal or re-check hides it.
  const [continuationFailure, setContinuationFailure] = useState<ContinuationFailure | null>(null);
  const expiryChecks = useRef(0);
  const expiryCheckedFor = useRef<SessionDeadlines | null>(null);
  // Set once every automatic check at local zero answered that the session is still valid.
  const [expiryChecksUsedUp, setExpiryChecksUsedUp] = useState(false);
  // Set while the latest check at local zero got a server error.
  const [expiryCheckServerError, setExpiryCheckServerError] = useState(false);

  const phase: SessionPhase = deadlines ? sessionPhase(deadlines, now) : { kind: "active" };
  const phaseKind = useRef(phase.kind);
  useEffect(() => {
    phaseKind.current = phase.kind;
  }, [phase.kind]);
  const isWarning = phase.kind === "idle-warning" || phase.kind === "absolute-warning";
  const expired = phase.kind === "expired";
  // A loss that waits for a password change hides the content as at local zero.
  const hidden = expired || sessionLossPending;
  // Leaving the warnings ends this approach; the next warning is checked again.
  if (!isWarning && checkedWarning !== null) {
    setCheckedWarning(null);
  }
  if (!expired && expiryChecksUsedUp) {
    setExpiryChecksUsedUp(false);
  }
  if (!expired && expiryCheckServerError) {
    setExpiryCheckServerError(false);
  }
  const showWarning = isWarning && checkedWarning === phase.kind && !sessionLossPending;

  const check = useCallback((automatic: boolean) => {
    void recheckSession()
      .then((outcome) => {
        if (phaseKind.current === "expired") {
          setExpiryCheckServerError(outcome === "server-error");
        }
        // Like a connectivity failure, a server error waits for Retry, `online` or
        // visibility; it does not use up an automatic check meant for a 200 at zero.
        if (automatic && outcome === "server-error") {
          expiryChecks.current = Math.max(0, expiryChecks.current - 1);
        }
        // While at zero, a valid answer is followed up shortly (see below); once the
        // automatic checks are used up, the check screen offers Retry instead.
        if (
          outcome === "valid" &&
          phaseKind.current === "expired" &&
          expiryChecks.current >= maxExpiryChecks
        ) {
          setExpiryChecksUsedUp(true);
        }
      })
      .finally(() => setNow(sessionClock.monotonicNow()));
  }, [recheckSession]);
  const recheck = useCallback(() => check(false), [check]);

  // Re-evaluates exactly when the phase can next change.
  useEffect(() => {
    if (!deadlines) {
      return;
    }
    // With no later change, a zero delay refreshes a stale evaluation time once; an
    // evaluation that already shows expiry has nothing left to wait for.
    const delay = nextPhaseChangeIn(deadlines, sessionClock.monotonicNow());
    if (delay === 0 && sessionPhase(deadlines, now).kind === "expired") {
      return;
    }
    const timer = setTimeout(() => setNow(sessionClock.monotonicNow()), delay);
    return () => clearTimeout(timer);
  }, [deadlines, now]);

  // Countdown display while a warning is visible.
  useEffect(() => {
    if (!isWarning) {
      return;
    }
    const interval = setInterval(() => setNow(sessionClock.monotonicNow()), 1000);
    return () => clearInterval(interval);
  }, [isWarning]);

  // Before showing a warning, ask the server once: another tab may have renewed the session.
  // An answer that still places the session within the warning shows it; it is not checked
  // again, even though the rounded-down answer moves the warning point to its receipt. A
  // failed check, or one still running after the cap, shows it from the local deadline.
  useEffect(() => {
    if (!isWarning || checkedWarning === phase.kind || warningCheck.current) {
      return;
    }
    const kind = phase.kind;
    const check = {};
    warningCheck.current = check;
    const cap = setTimeout(() => {
      if (warningCheck.current === check) {
        setCheckedWarning(kind);
      }
    }, warningCheckCapMs);
    void recheckSession().finally(() => {
      clearTimeout(cap);
      warningCheck.current = null;
      setCheckedWarning(kind);
      setNow(sessionClock.monotonicNow());
    });
  }, [checkedWarning, isWarning, phase.kind, recheckSession]);

  // At local zero, only the server can confirm the loss; until it answers, private content
  // is hidden but kept. A 200 that still leaves the session at zero (rounded down) is checked
  // again, spaced and a bounded number of times; a connectivity failure or server error waits
  // for Retry, `online` or visibility.
  useEffect(() => {
    if (!deadlines || !expired) {
      expiryChecks.current = 0;
      expiryCheckedFor.current = null;
      return;
    }
    if (expiryCheckedFor.current === deadlines || expiryChecks.current >= maxExpiryChecks) {
      return;
    }
    expiryCheckedFor.current = deadlines;
    expiryChecks.current += 1;
    const delay = deadlines.receivedAt + expiryRecheckSpacingMs - sessionClock.monotonicNow();
    if (delay <= 0) {
      check(true);
      return;
    }
    let sent = false;
    const timer = setTimeout(() => {
      sent = true;
      check(true);
    }, delay);
    return () => {
      if (!sent) {
        // Not sent; the next run of this effect decides again.
        clearTimeout(timer);
        expiryCheckedFor.current = null;
        expiryChecks.current -= 1;
      }
    };
  }, [check, deadlines, expired]);

  // Genuine user activity renews the idle period. Programmatic navigation never fires
  // these events; browser back/forward does (popstate).
  useEffect(() => {
    const onActivity = () => {
      if (phaseKind.current !== "active") {
        // While a warning or the session check is visible, only an explicit action counts.
        return;
      }
      const lastAttempt = lastRenewalAttemptAt();
      if (lastAttempt === null || sessionClock.monotonicNow() - lastAttempt >= heartbeatThrottleMs) {
        void renewSession();
      }
    };
    document.addEventListener("pointerdown", onActivity, true);
    document.addEventListener("keydown", onActivity, true);
    window.addEventListener("popstate", onActivity);
    return () => {
      document.removeEventListener("pointerdown", onActivity, true);
      document.removeEventListener("keydown", onActivity, true);
      window.removeEventListener("popstate", onActivity);
    };
  }, [lastRenewalAttemptAt, renewSession]);

  // Passive re-checks when the tab becomes visible, the network returns, or the computer
  // woke from sleep (the monotonic clock may not have advanced while it slept).
  useEffect(() => {
    const onVisibilityChange = () => {
      if (document.visibilityState === "visible") {
        recheck();
      }
    };
    let lastMonotonic = sessionClock.monotonicNow();
    let lastWall = sessionClock.wallNow();
    const wakeCheck = setInterval(() => {
      const monotonic = sessionClock.monotonicNow();
      const wall = sessionClock.wallNow();
      const jump = Math.abs((wall - lastWall) - (monotonic - lastMonotonic));
      lastMonotonic = monotonic;
      lastWall = wall;
      if (jump > wakeJumpThresholdMs) {
        recheck();
      }
    }, wakeCheckIntervalMs);
    document.addEventListener("visibilitychange", onVisibilityChange);
    window.addEventListener("online", recheck);
    return () => {
      clearInterval(wakeCheck);
      document.removeEventListener("visibilitychange", onVisibilityChange);
      window.removeEventListener("online", recheck);
    };
  }, [recheck]);

  const continueSession = async () => {
    const continuedDeadlines = deadlines;
    setContinuationFailure(null);
    const outcome = await renewSession();
    if (outcome === "unreachable" || outcome === "server-error") {
      setContinuationFailure({ deadlines: continuedDeadlines, outcome });
    }
    setNow(sessionClock.monotonicNow());
  };

  return (
    <>
      {showWarning && phase.kind === "idle-warning" && (
        <section
          ref={warningRef}
          className="session-warning"
          role="alertdialog"
          aria-labelledby="session-warning-title"
        >
          <span className="dialog__icon dialog__icon--warn" aria-hidden="true">
            <Clock />
          </span>
          <h2 id="session-warning-title">Sesija uskoro ističe zbog neaktivnosti</h2>
          <p>
            Sesija će isteći za {formatCountdown(phase.remainingMs)}. Da biste nastavili rad,
            kliknite na dugme Nastavi sesiju.
          </p>
          {continuationFailure !== null && continuationFailure.deadlines === deadlines && (
            <p className="field-error">
              {continuationFailure.outcome === "server-error"
                ? "Sesija nije produžena zbog greške na serveru. Pokušajte ponovo."
                : "Sesija nije produžena jer server nije dostupan. Pokušajte ponovo."}
            </p>
          )}
          <button type="button" onClick={() => void continueSession()}>Nastavi sesiju</button>
        </section>
      )}
      {showWarning && phase.kind === "absolute-warning" && (
        <section
          ref={warningRef}
          className="session-warning"
          role="alertdialog"
          aria-labelledby="session-warning-title"
        >
          <span className="dialog__icon dialog__icon--warn" aria-hidden="true">
            <Hourglass />
          </span>
          <h2 id="session-warning-title">Sesija uskoro ističe</h2>
          <p>
            Najduže dozvoljeno trajanje sesije ističe za {formatCountdown(phase.remainingMs)}.
            Sačuvajte svoj rad. Sesiju nije moguće produžiti; nakon isteka biće potrebno da se
            ponovo prijavite.
          </p>
        </section>
      )}
      {!hidden && <ConnectionNotice />}
      {/* Dialogs and success pop-ups render inside the session content, so the session check
          hides them with it. */}
      <div className="session-content" inert={hidden} aria-hidden={hidden || undefined}>
        <PopUpProvider>
          <DialogUnderlay>{children}</DialogUnderlay>
        </PopUpProvider>
      </div>
      {hidden && (
        <section className="session-check" role="alertdialog" aria-labelledby="session-check-title">
          <div className="session-check__card">
            <span className="dialog__icon dialog__icon--info" aria-hidden="true">
              <ShieldCheck />
            </span>
            <h2 id="session-check-title">Provera sesije</h2>
            {/* Until an automatic check fails or they are used up, the screen is "checking",
                also on the commit before the first check at local zero starts. A loss that
                waits for a password change stays "checking" until the change settles. */}
            {sessionLossPending
              || checkingSession
              || !(connectionProblem || expiryCheckServerError || expiryChecksUsedUp) ? (
              <p>Provera sesije...</p>
            ) : (
              <>
                {connectionProblem && (
                  <p>
                    Veza sa serverom nije dostupna, pa nije moguće proveriti da li je sesija i dalje
                    važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.
                  </p>
                )}
                {expiryCheckServerError && (
                  <p>
                    Server trenutno ne može da potvrdi da li je sesija i dalje važeća. Sadržaj je
                    privremeno skriven, a nesačuvani podaci su zadržani.
                  </p>
                )}
                <button type="button" onClick={recheck}>Pokušaj ponovo</button>
              </>
            )}
          </div>
        </section>
      )}
    </>
  );
}
