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
