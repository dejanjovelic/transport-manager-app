import type { components } from "./generated/api-schema";
import { api } from "./api";
import { sessionClock } from "../utils/sessionClock";
import { toSessionDeadlines, type SessionDeadlines } from "../utils/sessionDeadlines";

export type CurrentSession = components["schemas"]["CurrentSessionDto"];
/** A session together with its deadlines, fixed when the response was received. */
export type AuthenticatedSession = CurrentSession & { deadlines: SessionDeadlines };
type SessionLifetime = components["schemas"]["SessionLifetimeDto"];
export type SignInRequest = components["schemas"]["SignInRequestDto"];
export type ApiError = components["schemas"]["ApiErrorDto"];
export type MandatoryPasswordChangeRequest =
  components["schemas"]["MandatoryPasswordChangeRequestDto"];
export type PasswordChangeRequest = components["schemas"]["PasswordChangeRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

// The remaining seconds are converted into local deadlines here, once, at the moment the
// response arrives; nothing re-reads them later.
function receiveSession(session: CurrentSession): AuthenticatedSession {
  return { ...session, deadlines: toSessionDeadlines(session, sessionClock.monotonicNow()) };
}

/** Reads the current session without renewing its idle period. */
export async function getCurrentSession(): Promise<AuthenticatedSession> {
  const response = await api.get<CurrentSession>("/auth/session");
  return receiveSession(response.data);
}

export async function signIn(request: SignInRequest): Promise<AuthenticatedSession> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<CurrentSession>("/auth/sign-in", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return receiveSession(response.data);
}

/** Renews the idle period after genuine user activity or an explicit continuation. */
export async function renewSessionActivity(): Promise<SessionDeadlines> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<SessionLifetime>("/auth/session/activity", undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return toSessionDeadlines(response.data, sessionClock.monotonicNow());
}

export async function replaceTemporaryPassword(
  request: MandatoryPasswordChangeRequest,
): Promise<void> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  await api.post("/auth/mandatory-password-change", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
}

export async function changePassword(request: PasswordChangeRequest): Promise<void> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  await api.post("/auth/password-change", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
}

export async function signOut(): Promise<void> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  await api.post("/auth/sign-out", undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
}

export async function verifyNormalAccess(): Promise<void> {
  await api.get("/application/access");
}
