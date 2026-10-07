import { createContext, useContext } from "react";
import type { CurrentSession, SignInRequest } from "../api/authentication";

export type AuthStatus = "loading" | "anonymous" | "authenticated";

export interface AuthContextValue {
  status: AuthStatus;
  session: CurrentSession | null;
  signIn: (request: SignInRequest) => Promise<CurrentSession>;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error("useAuth must be used inside AuthProvider");
  }
  return context;
}
