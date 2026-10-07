import { Navigate, Outlet, useLocation } from "react-router-dom";
import { useAuth } from "../context/AuthContextDefinition";

export function NormalSessionRoute() {
  const { status, session } = useAuth();
  const location = useLocation();

  if (status === "loading") {
    return <div className="route-status">Provera sesije...</div>;
  }
  if (status === "anonymous") {
    return <Navigate to="/login" replace state={{ from: location }} />;
  }
  if (session?.requiresPasswordChange) {
    return <Navigate to="/promena-lozinke" replace />;
  }
  return <Outlet />;
}

export function RestrictedSessionRoute() {
  const { status, session } = useAuth();

  if (status === "loading") {
    return <div className="route-status">Provera sesije...</div>;
  }
  if (status === "anonymous") {
    return <Navigate to="/login" replace />;
  }
  if (!session?.requiresPasswordChange) {
    return <Navigate to="/" replace />;
  }
  return <Outlet />;
}
