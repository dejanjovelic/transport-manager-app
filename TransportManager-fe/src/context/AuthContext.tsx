import {
  startTransition,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type PropsWithChildren,
} from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";
import { registerSessionHooks } from "../api/api";
import {
  getCurrentSession,
  renewSessionActivity,
  signIn as requestSignIn,
  signOut as requestSignOut,
  type AuthenticatedSession,
  type SignInRequest,
} from "../api/authentication";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import type { LoginNotice } from "../routes/loginNotices";
import { sessionClock } from "../utils/sessionClock";
import {
  AuthContext,
  type AuthStatus,
  type SessionRequestOutcome,
} from "./AuthContextDefinition";

export function AuthProvider({ children }: PropsWithChildren) {
  const [status, setStatus] = useState<AuthStatus>("loading");
  const [session, setSession] = useState<AuthenticatedSession | null>(null);
  const [connectionProblem, setConnectionProblem] = useState(false);
  const [checkingSession, setCheckingSession] = useState(false);
  const [sessionLossPending, setSessionLossPending] = useState(false);
  const [bootstrapAttempt, setBootstrapAttempt] = useState(0);
  // Incremented whenever the authenticated identity changes, so late answers to requests
  // from an earlier session are ignored.
  const authenticationVersion = useRef(0);
  const authenticated = useRef(false);
  const passwordUncertain = useRef(false);
  const passwordChangeInFlight = useRef(false);
  // The authentication version of a confirmed loss that waits for the password change.
  const deferredLoss = useRef<number | null>(null);
  const lastRenewalAttempt = useRef<number | null>(null);
  const recheckInFlight = useRef<Promise<SessionRequestOutcome> | null>(null);
  const renewalInFlight = useRef<Promise<SessionRequestOutcome> | null>(null);
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  const confirmLoss = useCallback((notice: LoginNotice | null) => {
    if (!authenticated.current) {
      return;
    }
    authenticated.current = false;
    authenticationVersion.current += 1;
    // A password change that may have been applied affects which password works next.
    const effectiveNotice =
      passwordUncertain.current && notice !== "passwordChanged"
        ? "sessionEndedPasswordMaybeChanged"
        : notice;
    passwordUncertain.current = false;
    lastRenewalAttempt.current = null;
    void queryClient.cancelQueries();
    queryClient.clear();
    // Router navigation runs as a transition, so the session is cleared in the same
    // transition; otherwise a route guard would redirect first and drop the notice.
    startTransition(() => {
      navigate("/login", {
        replace: true,
        state: effectiveNotice ? { notice: effectiveNotice } : null,
      });
      setSession(null);
      setStatus("anonymous");
      setConnectionProblem(false);
      setCheckingSession(false);
      setSessionLossPending(false);
    });
  }, [navigate, queryClient]);

  // Observers of the private pages that were still mounted during the transition can
  // re-create queries after the first clear; once the private tree is gone, clear again.
  useEffect(() => {
    if (status === "anonymous") {
      void queryClient.cancelQueries();
      queryClient.clear();
    }
  }, [queryClient, status]);

  const confirmLossFor = useCallback((version: number) => {
    if (version !== authenticationVersion.current) {
      return;
    }
    if (passwordChangeInFlight.current) {
      // The change itself may have ended the session; its outcome decides the notice, so
      // private content is only hidden until it settles.
      deferredLoss.current = version;
      setSessionLossPending(true);
      return;
    }
    confirmLoss("sessionExpired");
  }, [confirmLoss]);

  const beginPasswordChange = useCallback(() => {
    passwordChangeInFlight.current = true;
    return () => {
      passwordChangeInFlight.current = false;
      const deferred = deferredLoss.current;
      deferredLoss.current = null;
      // A no-op when the page already ended the session with the change's own notice.
      if (deferred !== null) {
        confirmLossFor(deferred);
      }
    };
  }, [confirmLossFor]);

  useEffect(() => registerSessionHooks({
    authenticatedVersion: () => (authenticated.current ? authenticationVersion.current : null),
    onConfirmedLoss: confirmLossFor,
  }), [confirmLossFor]);

  useEffect(() => {
    let active = true;
    const bootstrapVersion = authenticationVersion.current;

    getCurrentSession()
      .then((currentSession) => {
        if (active && authenticationVersion.current === bootstrapVersion) {
          authenticated.current = true;
          setSession(currentSession);
          setStatus("authenticated");
        }
      })
      .catch((error: unknown) => {
        if (!active || authenticationVersion.current !== bootstrapVersion) {
          return;
        }
        setSession(null);
        setStatus(isUnauthorized(error) ? "anonymous" : "unreachable");
      });

    return () => {
      active = false;
    };
  }, [bootstrapAttempt]);

  const retryBootstrap = useCallback(() => {
    setStatus("loading");
    setBootstrapAttempt((attempt) => attempt + 1);
  }, []);

  const signIn = useCallback(async (request: SignInRequest) => {
    const currentSession = await requestSignIn(request);
    authenticationVersion.current += 1;
    authenticated.current = true;
    passwordUncertain.current = false;
    lastRenewalAttempt.current = sessionClock.monotonicNow();
    setSession(currentSession);
    setStatus("authenticated");
    setConnectionProblem(false);
    return currentSession;
  }, []);

  const signOut = useCallback(async () => {
    try {
      await requestSignOut();
    } catch (error: unknown) {
      // 401 means the server no longer recognizes the session: already signed out.
      if (!isUnauthorized(error)) {
        throw error;
      }
    }
    confirmLoss(null);
  }, [confirmLoss]);

  const settleFailure = useCallback((error: unknown, version: number): SessionRequestOutcome => {
    if (isUnauthorized(error)) {
      confirmLossFor(version);
      return "lost";
    }
    if (version !== authenticationVersion.current) {
      return "lost";
    }
    if (isConnectivityFailure(error)) {
      setConnectionProblem(true);
      return "unreachable";
    }
    // The server answered, so the connection works; only this request failed.
    setConnectionProblem(false);
    return "server-error";
  }, [confirmLossFor]);

  const recheckSession = useCallback(() => {
    if (deferredLoss.current !== null) {
      return Promise.resolve<SessionRequestOutcome>("lost");
    }
    if (recheckInFlight.current) {
      return recheckInFlight.current;
    }
    const version = authenticationVersion.current;
    setCheckingSession(true);
    const check = getCurrentSession()
      .then((currentSession): SessionRequestOutcome => {
        if (version !== authenticationVersion.current) {
          return "lost";
        }
        setSession(currentSession);
        setConnectionProblem(false);
        return "valid";
      }, (error: unknown) => settleFailure(error, version))
      .finally(() => {
        recheckInFlight.current = null;
        setCheckingSession(false);
      });
    recheckInFlight.current = check;
    return check;
  }, [settleFailure]);

  const renewSession = useCallback(() => {
    if (deferredLoss.current !== null) {
      return Promise.resolve<SessionRequestOutcome>("lost");
    }
    if (renewalInFlight.current) {
      return renewalInFlight.current;
    }
    const version = authenticationVersion.current;
    lastRenewalAttempt.current = sessionClock.monotonicNow();
    const renewal = renewSessionActivity()
      .then((deadlines): SessionRequestOutcome => {
        if (version !== authenticationVersion.current) {
          return "lost";
        }
        setSession((current) => (current ? { ...current, deadlines } : current));
        setConnectionProblem(false);
        return "valid";
      }, (error: unknown) => settleFailure(error, version))
      .finally(() => {
        renewalInFlight.current = null;
      });
    renewalInFlight.current = renewal;
    return renewal;
  }, [settleFailure]);

  const lastRenewalAttemptAt = useCallback(() => lastRenewalAttempt.current, []);

  const markPasswordOutcomeUncertain = useCallback(() => {
    passwordUncertain.current = true;
  }, []);

  const passwordOutcomeUncertain = useCallback(() => passwordUncertain.current, []);

  const value = useMemo(
    () => ({
      status,
      session,
      connectionProblem,
      checkingSession,
      sessionLossPending,
      signIn,
      retryBootstrap,
      confirmLoss,
      signOut,
      recheckSession,
      renewSession,
      lastRenewalAttemptAt,
      beginPasswordChange,
      markPasswordOutcomeUncertain,
      passwordOutcomeUncertain,
    }),
    [
      beginPasswordChange,
      checkingSession,
      confirmLoss,
      connectionProblem,
      lastRenewalAttemptAt,
      markPasswordOutcomeUncertain,
      passwordOutcomeUncertain,
      recheckSession,
      renewSession,
      retryBootstrap,
      session,
      sessionLossPending,
      signIn,
      signOut,
      status,
    ],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
