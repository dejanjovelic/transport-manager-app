import { useEffect, useMemo, useState, type ReactNode } from "react";
import { TemporaryPasswordDialog } from "../components/TemporaryPasswordDialog";
import { useAuth } from "./AuthContextDefinition";
import {
  TemporaryPasswordContext,
  type IssuedTemporaryPassword,
  type TemporaryPasswordContextValue,
} from "./TemporaryPasswordContextDefinition";

/**
 * Holds the one-time password dialog's state above the routes, so in-app navigation
 * (including browser Back) cannot close it. The dialog renders into the current screen's
 * dialog layer, which makes the page underneath inert but leaves the session UI usable. While
 * it is open, a `beforeunload` warning covers reload and tab close.
 */
export function TemporaryPasswordProvider({ children }: { children: ReactNode }) {
  const { status } = useAuth();
  const [issued, setIssued] = useState<IssuedTemporaryPassword | null>(null);
  const [observedStatus, setObservedStatus] = useState(status);

  // A confirmed session loss (or sign-out) clears the password with the other private data.
  if (status !== observedStatus) {
    setObservedStatus(status);
    if (status !== "authenticated") {
      setIssued(null);
    }
  }

  const open = issued !== null;

  useEffect(() => {
    if (!open) {
      return undefined;
    }
    const warn = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      // Older browsers show the prompt only when returnValue is set.
      event.returnValue = true;
    };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [open]);

  const value = useMemo<TemporaryPasswordContextValue>(() => ({ show: setIssued }), []);

  return (
    <TemporaryPasswordContext.Provider value={value}>
      {children}
      {issued !== null && (
        <TemporaryPasswordDialog issued={issued} onClose={() => setIssued(null)} />
      )}
    </TemporaryPasswordContext.Provider>
  );
}
