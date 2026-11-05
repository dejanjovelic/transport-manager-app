import axios from "axios";

const unavailableStatuses = new Set([502, 503, 504]);

/**
 * A temporary network interruption or unavailable server: no response at all (including a
 * timeout) or a gateway/unavailable status. It never means that authentication was lost.
 */
export function isConnectivityFailure(error: unknown): boolean {
  if (!axios.isAxiosError(error)) {
    return false;
  }
  return !error.response || unavailableStatuses.has(error.response.status);
}

export function isUnauthorized(error: unknown): boolean {
  return axios.isAxiosError(error) && error.response?.status === 401;
}

/** The server recognized the session but refused the request; the session stays. */
export function isForbidden(error: unknown): boolean {
  return axios.isAxiosError(error) && error.response?.status === 403;
}
