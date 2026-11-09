import { createContext, useContext } from "react";

/** A temporary password the server returned once, with the username it belongs to. */
export interface IssuedTemporaryPassword {
  username: string;
  temporaryPassword: string;
}

export interface TemporaryPasswordContextValue {
  /**
   * Opens the one-time password dialog. The password lives only in React state: never in web
   * storage, the URL, or the query cache. A confirmed session loss discards it.
   */
  show: (issued: IssuedTemporaryPassword) => void;
}

export const TemporaryPasswordContext = createContext<TemporaryPasswordContextValue | null>(null);

export function useTemporaryPassword(): TemporaryPasswordContextValue {
  const value = useContext(TemporaryPasswordContext);
  if (!value) {
    throw new Error("useTemporaryPassword must be used inside TemporaryPasswordProvider.");
  }
  return value;
}
