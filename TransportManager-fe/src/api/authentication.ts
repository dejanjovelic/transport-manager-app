import type { components } from "./generated/api-schema";
import { api } from "./api";

export type CurrentSession = components["schemas"]["CurrentSessionDto"];
export type SignInRequest = components["schemas"]["SignInRequestDto"];
export type ApiError = components["schemas"]["ApiErrorDto"];
export type MandatoryPasswordChangeRequest =
  components["schemas"]["MandatoryPasswordChangeRequestDto"];
export type PasswordChangeRequest = components["schemas"]["PasswordChangeRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

export async function getCurrentSession(): Promise<CurrentSession> {
  const response = await api.get<CurrentSession>("/auth/session");
  return response.data;
}

export async function signIn(request: SignInRequest): Promise<CurrentSession> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<CurrentSession>("/auth/sign-in", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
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
