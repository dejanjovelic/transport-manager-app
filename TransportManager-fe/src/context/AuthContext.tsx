import axios from "axios";
import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type PropsWithChildren,
} from "react";
import { useQueryClient } from "@tanstack/react-query";
import {
  getCurrentSession,
  signIn as requestSignIn,
  type CurrentSession,
  type SignInRequest,
} from "../api/authentication";
import { AuthContext, type AuthStatus } from "./AuthContextDefinition";

export function AuthProvider({ children }: PropsWithChildren) {
  const [status, setStatus] = useState<AuthStatus>("loading");
  const [session, setSession] = useState<CurrentSession | null>(null);
  const authenticationVersion = useRef(0);
  const queryClient = useQueryClient();

  useEffect(() => {
    let active = true;
    const bootstrapVersion = authenticationVersion.current;

    getCurrentSession()
      .then((currentSession) => {
        if (active && authenticationVersion.current === bootstrapVersion) {
          setSession(currentSession);
          setStatus("authenticated");
        }
      })
      .catch((error: unknown) => {
        if (
          active
          && authenticationVersion.current === bootstrapVersion
          && axios.isAxiosError(error)
          && error.response?.status === 401
        ) {
          setSession(null);
          setStatus("anonymous");
        }
      });

    return () => {
      active = false;
    };
  }, []);

  const signIn = useCallback(async (request: SignInRequest) => {
    const currentSession = await requestSignIn(request);
    authenticationVersion.current += 1;
    setSession(currentSession);
    setStatus("authenticated");
    return currentSession;
  }, []);

  const clearRevokedSession = useCallback(() => {
    authenticationVersion.current += 1;
    queryClient.clear();
    setSession(null);
    setStatus("anonymous");
  }, [queryClient]);

  const value = useMemo(
    () => ({ status, session, signIn, clearRevokedSession }),
    [clearRevokedSession, session, signIn, status],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
