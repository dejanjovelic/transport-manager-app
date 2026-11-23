import { WifiOff } from "lucide-react";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import { Brand } from "../components/Brand";
import { SessionLifetimeMonitor } from "../components/SessionLifetimeMonitor";
import { useAuth } from "../context/AuthContextDefinition";

/** The start-up session screens, in the same centred card as sign-in. */
function SessionStatus() {
  const { status, retryBootstrap } = useAuth();

  return (
    <main className="auth-page">
      <section className="auth-card">
        <Brand className="auth-card__brand" />
        {status === "unreachable" ? (
          <div className="notice-strip session-status" role="alert">
            <span className="notice-strip__icon" aria-hidden="true">
              <WifiOff />
            </span>
            <p>Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.</p>
            <button type="button" className="secondary" onClick={retryBootstrap}>Pokušaj ponovo</button>
          </div>
        ) : (
          <div className="session-status">Provera sesije...</div>
        )}
      </section>
    </main>
  );
}

export function NormalSessionRoute() {
  const { status, session } = useAuth();
  const location = useLocation();

  if (status === "loading" || status === "unreachable") {
    return <SessionStatus />;
  }
  if (status === "anonymous") {
    return <Navigate to="/login" replace state={{ from: location }} />;
  }
  if (session?.requiresPasswordChange) {
    return <Navigate to="/promena-lozinke" replace />;
  }
  return (
    <SessionLifetimeMonitor>
      <Outlet />
    </SessionLifetimeMonitor>
  );
}

/**
 * Nested inside `NormalSessionRoute`. A convenience only: the API enforces access. Anyone
 * other than an administrator goes to the home page without a message.
 */
export function AdministratorRoute() {
  const { session } = useAuth();

  if (session?.role !== "Administrator") {
    return <Navigate to="/" replace />;
  }
  return <Outlet />;
}

export function RestrictedSessionRoute() {
  const { status, session } = useAuth();

  if (status === "loading" || status === "unreachable") {
    return <SessionStatus />;
  }
  if (status === "anonymous") {
    return <Navigate to="/login" replace />;
  }
  if (!session?.requiresPasswordChange) {
    return <Navigate to="/" replace />;
  }
  return (
    <SessionLifetimeMonitor>
      <Outlet />
    </SessionLifetimeMonitor>
  );
}
