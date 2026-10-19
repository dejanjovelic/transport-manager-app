import axios, { type InternalAxiosRequestConfig } from "axios";

/** Requests without a response within this time are treated as a connectivity failure. */
export const requestTimeoutMs = 30_000;

export const api = axios.create({
  baseURL: "/api",
  headers: {
    Accept: "application/json",
  },
  withCredentials: true,
  timeout: requestTimeoutMs,
});

// A 401 on these requests has its own confirmed meaning, handled by the caller: a failed
// sign-in, an already ended session at sign-out, and the voluntary password change notice.
// The caller still ends the session through the same complete clear.
export const confirmedLossExceptions: readonly string[] = [
  "/auth/sign-in",
  "/auth/sign-out",
  "/auth/password-change",
];

export interface SessionHooks {
  /** The authentication version while a session is authenticated, otherwise null. */
  authenticatedVersion(): number | null;
  /** Called when the server rejects a request sent during that authenticated version. */
  onConfirmedLoss(version: number): void;
}

let sessionHooks: SessionHooks | null = null;
const sentDuringVersion = new WeakMap<InternalAxiosRequestConfig, number>();

export function registerSessionHooks(hooks: SessionHooks): () => void {
  sessionHooks = hooks;
  return () => {
    if (sessionHooks === hooks) {
      sessionHooks = null;
    }
  };
}

api.interceptors.request.use((config) => {
  const version = sessionHooks?.authenticatedVersion() ?? null;
  if (version !== null) {
    sentDuringVersion.set(config, version);
  }
  return config;
});

api.interceptors.response.use(undefined, (error: unknown) => {
  if (axios.isAxiosError(error) && error.response?.status === 401 && error.config) {
    const version = sentDuringVersion.get(error.config);
    if (version !== undefined && !confirmedLossExceptions.includes(error.config.url ?? "")) {
      sessionHooks?.onConfirmedLoss(version);
    }
  }
  return Promise.reject(error);
});
