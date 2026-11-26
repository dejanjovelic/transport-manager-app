import { act, waitFor } from "@testing-library/react";
import {
  AxiosError,
  AxiosHeaders,
  type AxiosAdapter,
  type AxiosResponse,
  type InternalAxiosRequestConfig,
} from "axios";
import { expect, vi } from "vitest";
import type { CurrentSession } from "../api/authentication";
import { setSessionClock } from "../utils/sessionClock";

/**
 * Fake timers drive both clocks. `sleep` moves only the wall clock, as a computer that
 * slept may leave the monotonic clock behind.
 */
export function installTestClock() {
  vi.useFakeTimers({
    shouldAdvanceTime: true,
    toFake: ["setTimeout", "clearTimeout", "setInterval", "clearInterval", "Date"],
  });
  let sleptMs = 0;
  let ticking = false;
  let tickedMs = 0;
  setSessionClock({
    // A ticking clock advances on every read, like performance.now() in a browser.
    monotonicNow: () => Date.now() - sleptMs + (ticking ? ++tickedMs : tickedMs),
    wallNow: () => Date.now(),
  });
  return {
    async advance(ms: number) {
      await act(async () => {
        await vi.advanceTimersByTimeAsync(ms);
      });
    },
    /** From now on, every monotonic read advances the clock by 1 ms. */
    tickOnEveryRead() {
      ticking = true;
    },
    /** Monotonic reads made since ticking started. */
    reads: () => tickedMs,
    sleep(ms: number) {
      sleptMs += ms;
      vi.setSystemTime(Date.now() + ms);
    },
    uninstall() {
      setSessionClock(null);
      vi.useRealTimers();
    },
  };
}

export type Reply = { status: number; data?: unknown } | "network-error" | "timeout";

export interface SessionServerOptions {
  idleSeconds?: number;
  absoluteSeconds?: number;
  warningLeadSeconds?: number;
  requiresPasswordChange?: boolean;
}

export const testUser = {
  username: "administrator",
  firstName: "Petar",
  lastName: "Petrović",
  role: "Administrator",
};

function respond(
  config: InternalAxiosRequestConfig,
  status: number,
  data: unknown,
): Promise<AxiosResponse> {
  const response: AxiosResponse = {
    data,
    status,
    statusText: "",
    headers: new AxiosHeaders(),
    config,
  };
  if (status >= 200 && status < 300) {
    return Promise.resolve(response);
  }
  return Promise.reject(
    new AxiosError(
      `Request failed with status code ${status}`,
      status >= 500 ? AxiosError.ERR_BAD_RESPONSE : AxiosError.ERR_BAD_REQUEST,
      config,
      undefined,
      response,
    ),
  );
}

export function reply(config: InternalAxiosRequestConfig, outcome: Reply): Promise<AxiosResponse> {
  if (outcome === "network-error") {
    return Promise.reject(new AxiosError("Network Error", AxiosError.ERR_NETWORK, config));
  }
  if (outcome === "timeout") {
    return Promise.reject(
      new AxiosError(`timeout of ${config.timeout}ms exceeded`, AxiosError.ECONNABORTED, config),
    );
  }
  return respond(config, outcome.status, outcome.data ?? "");
}

/**
 * A server that keeps the session deadlines on the (fake) wall clock, renews only on the
 * activity endpoint, and reports remaining whole seconds like the backend. Handlers can
 * override any route; `offline` makes every request fail without a response.
 */
export function createSessionServer(options: SessionServerOptions = {}) {
  const idleMs = (options.idleSeconds ?? 30 * 60) * 1000;
  const absoluteMs = (options.absoluteSeconds ?? 8 * 60 * 60) * 1000;
  const warningLeadSeconds = options.warningLeadSeconds ?? 5 * 60;
  const signedInAt = Date.now();
  const state = {
    idleExpiresAt: signedInAt + idleMs,
    absoluteExpiresAt: signedInAt + absoluteMs,
    revoked: false,
    offline: false,
    /** Fake-time delay before each answer reaches the client; the server decides on arrival. */
    latencyMs: 0,
  };
  const overrides = new Map<string, (config: InternalAxiosRequestConfig) => Promise<AxiosResponse>>();
  const requestLog: { key: string; at: number; status?: number; data?: unknown }[] = [];
  let lastLifetime: { at: number; idleExpiresInSeconds: number; absoluteExpiresInSeconds: number } | null = null;

  const valid = () =>
    !state.revoked && Date.now() < Math.min(state.idleExpiresAt, state.absoluteExpiresAt);
  const lifetime = () => {
    const now = Date.now();
    const absolute = Math.max(0, Math.floor((state.absoluteExpiresAt - now) / 1000));
    const reported = {
      idleExpiresInSeconds: Math.min(Math.max(0, Math.floor((state.idleExpiresAt - now) / 1000)), absolute),
      absoluteExpiresInSeconds: absolute,
      warningLeadSeconds,
    };
    lastLifetime = { at: now, ...reported };
    return reported;
  };
  const session = (): CurrentSession => ({
    ...testUser,
    requiresPasswordChange: options.requiresPasswordChange ?? false,
    ...lifetime(),
  });

  const handle = (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    const key = `${config.method} ${config.url}`;
    if (state.offline) {
      return reply(config, "network-error");
    }
    const override = overrides.get(key);
    if (override) {
      return override(config);
    }
    return defaultReply(config);
  };

  const adapter = vi.fn<AxiosAdapter>(async (config) => {
    const entry: (typeof requestLog)[number] = { key: `${config.method} ${config.url}`, at: Date.now() };
    requestLog.push(entry);
    const settled = handle(config).then(
      (response) => {
        entry.status = response.status;
        entry.data = response.data;
        return { response };
      },
      (error: unknown) => {
        entry.status = error instanceof AxiosError ? error.response?.status : undefined;
        return { error };
      },
    );
    if (state.latencyMs > 0) {
      await new Promise((resolve) => setTimeout(resolve, state.latencyMs));
    }
    const outcome = await settled;
    if ("error" in outcome) {
      throw outcome.error;
    }
    return outcome.response;
  });

  const defaultReply = async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    const key = `${config.method} ${config.url}`;
    switch (key) {
      case "get /auth/antiforgery":
        return respond(config, 200, { requestToken: "token" });
      case "get /auth/session":
        return valid() ? respond(config, 200, session()) : respond(config, 401, "");
      case "post /auth/session/activity":
        if (!valid()) {
          return respond(config, 401, "");
        }
        state.idleExpiresAt = Math.min(Date.now() + idleMs, state.absoluteExpiresAt);
        return respond(config, 200, lifetime());
      case "get /application/access":
        return valid() ? respond(config, 204, "") : respond(config, 401, "");
      default:
        throw new Error(`Unexpected request: ${key}`);
    }
  };

  const calls = (method: string, url: string) =>
    adapter.mock.calls.filter(([config]) => config.method === method && config.url === url).length;

  return {
    adapter,
    state,
    calls,
    /** Requests to the route in order: when they were sent and, once answered, the reply. */
    requests: (method: string, url: string) =>
      requestLog.filter((entry) => entry.key === `${method} ${url}`),
    /** The server's own answer, ignoring overrides, e.g. to release a held request. */
    handle: defaultReply,
    off(key: string) {
      overrides.delete(key);
    },
    /**
     * Places the real deadlines `ms` past the whole seconds of the last reported lifetime,
     * as when the backend rounds the remaining time down.
     */
    roundAway(ms: number) {
      if (!lastLifetime) {
        throw new Error("No lifetime was reported yet.");
      }
      state.absoluteExpiresAt = lastLifetime.at + lastLifetime.absoluteExpiresInSeconds * 1000 + ms;
      state.idleExpiresAt = lastLifetime.at + lastLifetime.idleExpiresInSeconds * 1000 + ms;
    },
    /** Milliseconds of (fake) time since the session was signed in. */
    elapsed: () => Date.now() - signedInAt,
    /** Replaces the handling of one route, e.g. `on("post /auth/password-change", ...)`. */
    on(key: string, handler: (config: InternalAxiosRequestConfig) => Promise<AxiosResponse>) {
      overrides.set(key, handler);
    },
    /**
     * Holds the answer to the next renewal (`POST /auth/session/activity`) until released; any
     * other renewal, and every renewal after the release, is answered as usual. `release()`
     * resolves once the held answer has been delivered.
     */
    holdNextRenewal() {
      const held: { release: () => Promise<void> } = { release: async () => {} };
      let holding = false;
      overrides.set("post /auth/session/activity", (config) => {
        if (holding) {
          return defaultReply(config);
        }
        holding = true;
        return new Promise<AxiosResponse>((resolve, reject) => {
          held.release = () => {
            overrides.delete("post /auth/session/activity");
            return defaultReply(config).then(resolve, reject);
          };
        });
      });
      return held;
    },
    /** Renewal from another tab sharing the same cookie. */
    renewElsewhere() {
      state.idleExpiresAt = Math.min(Date.now() + idleMs, state.absoluteExpiresAt);
    },
  };
}

/**
 * For a test that clicks or types (activity, which renews the idle period) and then moves the
 * clock. Call before rendering. If the clock moves while the renewal is still on its way, React
 * applies the renewed deadlines only when that clock step ends, and the session monitor can skip
 * a warning or the local deadline (infrastructure slice 05). `renewedBy(server, activity)` waits
 * until the monitor listens for activity, runs `activity`, waits for the one renewal it sends,
 * and returns once React has applied the renewed deadlines.
 */
export function trackActivityRenewal() {
  const listeners = vi.spyOn(document, "addEventListener");
  listeners.mockClear();
  return async function renewedBy<T>(
    server: ReturnType<typeof createSessionServer>,
    activity: () => Promise<T>,
  ): Promise<T> {
    // Activity counts only once the monitor listens for it.
    await waitFor(() => expect(listeners).toHaveBeenCalledWith("pointerdown", expect.any(Function), true));
    const sent = server.calls("post", "/auth/session/activity");
    const renewal = server.holdNextRenewal();
    const result = await activity();
    await waitFor(() => expect(server.calls("post", "/auth/session/activity")).toBe(sent + 1));
    // Released inside act: React applies the renewed deadlines, and the monitor replaces its
    // timer, before act returns.
    await act(async () => {
      await renewal.release();
    });
    return result;
  };
}
