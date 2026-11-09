import axios from "axios";
import type { ApiError } from "../api/authentication";
import { isConnectivityFailure } from "../api/requestFailure";

export const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje naloga pre ponovnog pokušaja.";
/** Added to the unknown-outcome message for writes that issue a temporary password. */
export const unknownOutcomePasswordNote =
  "Ako je izmena sačuvana, novu privremenu lozinku dobijate resetovanjem lozinke.";
export const rememberedOutcomeHint =
  "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje naloga u listi.";
/** Added to the remembered-outcome hint for create and reactivate. */
export const rememberedOutcomePasswordNote =
  "Ako je nalog sačuvan, novu privremenu lozinku dobijate resetovanjem lozinke.";

/** Rejections that a repeated save gets when an earlier attempt with an unknown outcome was saved. */
const rememberedOutcomeCodes = new Set([
  "USER_VERSION_CONFLICT",
  "USERNAME_TAKEN",
  "ACCOUNT_ALREADY_ACTIVE",
  "ACCOUNT_ALREADY_INACTIVE",
]);

export type UserWriteFailure =
  /** Nothing was saved; the same input may be saved again by hand. */
  | { kind: "databaseBusy"; message: string }
  /** No answer from the server: the change may already be saved. */
  | { kind: "unknownOutcome" }
  /** The framework's field errors, keyed by the camelCase request field. */
  | { kind: "validation"; errors: Record<string, string[]> }
  /** A state or business rule, with its code and Serbian message. */
  | { kind: "rejection"; code: string; message: string }
  /** A confirmed session loss; it is handled centrally. */
  | { kind: "unauthorized" }
  | { kind: "other" };

function isApiError(data: unknown): data is ApiError {
  return typeof data === "object" && data !== null
    && typeof (data as ApiError).code === "string"
    && typeof (data as ApiError).message === "string";
}

function validationErrors(data: unknown): Record<string, string[]> | null {
  if (typeof data !== "object" || data === null) {
    return null;
  }
  const errors = (data as { errors?: unknown }).errors;
  return typeof errors === "object" && errors !== null ? (errors as Record<string, string[]>) : null;
}

/**
 * Classifies a failed user-management write. `DATABASE_BUSY` is checked before the
 * connectivity check, because it is a `503` that is known not to have saved anything.
 */
export function classifyUserWriteFailure(error: unknown): UserWriteFailure {
  if (!axios.isAxiosError(error)) {
    return { kind: "other" };
  }
  const data: unknown = error.response?.data;
  if (error.response?.status === 503 && isApiError(data) && data.code === "DATABASE_BUSY") {
    return { kind: "databaseBusy", message: data.message };
  }
  if (isConnectivityFailure(error)) {
    return { kind: "unknownOutcome" };
  }
  if (error.response?.status === 401) {
    return { kind: "unauthorized" };
  }
  const errors = error.response?.status === 400 ? validationErrors(data) : null;
  if (errors) {
    return { kind: "validation", errors };
  }
  if (isApiError(data)) {
    return { kind: "rejection", code: data.code, message: data.message };
  }
  return { kind: "other" };
}

/** The messages a dialog shows after an unknown outcome. */
export function unknownOutcomeMessages(issuesTemporaryPassword: boolean): string[] {
  return issuesTemporaryPassword
    ? [unknownOutcomeMessage, unknownOutcomePasswordNote]
    : [unknownOutcomeMessage];
}

/**
 * The hint added to a rejection that may be caused by an earlier attempt with an unknown
 * outcome; empty when the dialog remembers no such attempt or the code says nothing about it.
 */
export function rememberedOutcomeHints(
  code: string,
  rememberedUnknownOutcome: boolean,
  issuesTemporaryPassword: boolean,
): string[] {
  if (!rememberedUnknownOutcome || !rememberedOutcomeCodes.has(code)) {
    return [];
  }
  return issuesTemporaryPassword
    ? [rememberedOutcomeHint, rememberedOutcomePasswordNote]
    : [rememberedOutcomeHint];
}
