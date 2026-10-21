import { createContext, useContext } from "react";
import type { AuthenticatedSession, SignInRequest } from "../api/authentication";
import type { LoginNotice } from "../routes/loginNotices";

/** `unreachable`: the initial session check could not reach the server. */
export type AuthStatus = "loading" | "anonymous" | "authenticated" | "unreachable";

/**
 * Outcome of a session re-check or renewal. `unreachable`: a connectivity failure;
 * `server-error`: the server answered with an error other than 401, which is neither a loss
 * nor a connection problem.
 */
export type SessionRequestOutcome = "valid" | "lost" | "unreachable" | "server-error";

export interface AuthContextValue {
  status: AuthStatus;
  session: AuthenticatedSession | null;
  /** True while the latest session re-check or renewal could not reach the server. */
  connectionProblem: boolean;
  /** True while a passive session re-check is in flight. */
  checkingSession: boolean;
  /**
   * True while a confirmed loss waits for a password change in flight to settle. Private
   * content is hidden meanwhile, and no session request is sent.
   */
  sessionLossPending: boolean;
  signIn: (request: SignInRequest) => Promise<AuthenticatedSession>;
  /** Repeats the initial session check after it could not reach the server. */
  retryBootstrap: () => void;
  /**
   * Ends the local session completely: hides private content, clears identity, all private
   * query data and unsaved forms, and shows the login page with the notice. Safe to call
   * repeatedly; only the first call for a session has an effect.
   */
  confirmLoss: (notice: LoginNotice | null) => void;
  /**
   * Ends the session on the server and, only once the server confirms it (or reports that
   * no session exists), clears the local session. Other failures are rethrown unchanged.
   */
  signOut: () => Promise<void>;
  /** Passive re-check of the session; never renews it. Only one runs at a time. */
  recheckSession: () => Promise<SessionRequestOutcome>;
  /** Renews the idle period after genuine activity or an explicit continuation. */
  renewSession: () => Promise<SessionRequestOutcome>;
  /** Monotonic time of the latest renewal attempt, including sign-in; null if none yet. */
  lastRenewalAttemptAt: () => number | null;
  /**
   * Marks a password change as in flight, so that a confirmed loss reported by another
   * request waits for its outcome. The returned function must be called once the change has
   * settled and the page has handled it; it then applies a loss that waited, unless the page
   * already ended the session.
   */
  beginPasswordChange: () => () => void;
  /** Records that a password change may have been applied although no answer arrived. */
  markPasswordOutcomeUncertain: () => void;
  passwordOutcomeUncertain: () => boolean;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error("useAuth must be used inside AuthProvider");
  }
  return context;
}
