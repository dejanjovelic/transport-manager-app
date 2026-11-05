import { Navigate, Outlet, useLocation } from "react-router-dom";
import { SessionLifetimeMonitor } from "../components/SessionLifetimeMonitor";
import { useAuth } from "../context/AuthContextDefinition";

function SessionStatus() {
  const { status, retryBootstrap } = useAuth();

  if (status === "unreachable") {
    return (
      <div className="route-status connection-notice" role="alert">
        <p>Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.</p>
        <button type="button" className="secondary" onClick={retryBootstrap}>Pokušaj ponovo</button>
      </div>
    );
  }
  return <div className="route-status">Provera sesije...</div>;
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
