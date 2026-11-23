import { WifiOff } from "lucide-react";
import { useCallback, useSyncExternalStore } from "react";
import { useQueryClient, type Query } from "@tanstack/react-query";
import { isConnectivityFailure } from "../api/requestFailure";
import { useAuth } from "../context/AuthContextDefinition";

function failedOnConnectivity(query: Query) {
  return query.state.status === "error" && isConnectivityFailure(query.state.error);
}

/**
 * Reports a temporary connection problem without touching the authenticated state or
 * unsaved input. Retry repeats only failed reads and the session check; it never resends
 * a state-changing request.
 */
export function ConnectionNotice() {
  const queryClient = useQueryClient();
  const { connectionProblem, recheckSession } = useAuth();
  const queryCache = queryClient.getQueryCache();
  const subscribe = useCallback(
    (onChange: () => void) => queryCache.subscribe(onChange),
    [queryCache],
  );
  const queriesFailed = useSyncExternalStore(
    subscribe,
    () => queryCache.getAll().some(failedOnConnectivity),
  );

  if (!connectionProblem && !queriesFailed) {
    return null;
  }

  const retry = () => {
    if (connectionProblem) {
      void recheckSession();
    }
    void queryClient.refetchQueries({ predicate: failedOnConnectivity });
  };

  return (
    <div className="connection-notice notice-strip" role="alert">
      <span className="notice-strip__icon" aria-hidden="true">
        <WifiOff />
      </span>
      <p>Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.</p>
      <button type="button" className="secondary" onClick={retry}>Pokušaj ponovo</button>
    </div>
  );
}
