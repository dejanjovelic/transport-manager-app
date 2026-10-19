import axios from "axios";
import { isConnectivityFailure } from "../api/requestFailure";

export const passwordChangeUncertainMessage =
  "Server nije dostupan ili nije odgovorio, pa nije poznato da li je lozinka promenjena. Ako vas aplikacija zatim obavesti da je sesija završena, prijavite se novom lozinkom.";

/**
 * Without an answer from the server the change may still have been applied: a dropped
 * connection, a timeout or a gateway status cannot tell "never sent" from "applied".
 */
export function isUncertainPasswordChangeFailure(error: unknown): boolean {
  return !axios.isAxiosError(error) || isConnectivityFailure(error);
}
