import { createContext, useContext } from "react";
import type { CurrentSession, SignInRequest } from "../api/authentication";

export type AuthStatus = "loading" | "anonymous" | "authenticated";

export interface AuthContextValue {
  status: AuthStatus;
  session: CurrentSession | null;
  signIn: (request: SignInRequest) => Promise<CurrentSession>;
  /** Forgets a session the server has already revoked and clears private query data. */
  clearRevokedSession: () => void;
  /**
   * Ends the session on the server and, only once the server confirms it (or reports that
   * no session exists), clears the local session. Other failures are rethrown unchanged.
   */
  signOut: () => Promise<void>;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error("useAuth must be used inside AuthProvider");
  }
  return context;
}
