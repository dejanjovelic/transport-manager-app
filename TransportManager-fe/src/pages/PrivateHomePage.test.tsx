import { screen, waitFor, within } from "@testing-library/react";
import {
  AxiosError,
  AxiosHeaders,
  type AxiosAdapter,
  type AxiosResponse,
  type InternalAxiosRequestConfig,
} from "axios";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { CurrentSession } from "../api/authentication";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";

const normalSession: CurrentSession = {
  username: "administrator",
  firstName: "Petar",
  lastName: "Petrović",
  role: "Administrator",
  requiresPasswordChange: false,
  ...defaultLifetime,
};

const unavailableMessage = "Privatni sadržaj trenutno nije dostupan.";

type AccessOutcome = { status: number } | "network-error";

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
      AxiosError.ERR_BAD_RESPONSE,
      config,
      undefined,
      response,
    ),
  );
}

// Replaces only the HTTP transport, so the real API helpers, axios response handling,
// query and page all run.
function serveAccessCheck(outcome: AccessOutcome): AxiosAdapter {
  return vi.fn<AxiosAdapter>((config) => {
    if (config.url === "/auth/session") {
      return respond(config, 200, normalSession);
    }
    if (config.url === "/application/access") {
      if (outcome === "network-error") {
        return Promise.reject(new AxiosError("Network Error", AxiosError.ERR_NETWORK, config));
      }
      return respond(config, outcome.status, "");
    }
    throw new Error(`Unexpected request: ${config.method} ${config.url}`);
  });
}

describe("private home access check", () => {
  const originalAdapter = api.defaults.adapter;

  beforeEach(() => {
    vi.spyOn(console, "error");
  });

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  it("shows no unavailable alert and logs no query error when the server confirms access", async () => {
    const adapter = serveAccessCheck({ status: 204 });
    api.defaults.adapter = adapter;

    renderApp("/");

    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText("Provera pristupa...")).not.toBeInTheDocument());
    expect(adapter).toHaveBeenCalledWith(
      expect.objectContaining({ method: "get", url: "/application/access" }),
    );
    expect(screen.queryByText(unavailableMessage)).not.toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(console.error).not.toHaveBeenCalled();
  });

  it("contains no links and no sign-out button; they are in the side menu", async () => {
    api.defaults.adapter = serveAccessCheck({ status: 204 });

    renderApp("/");

    const page = (await screen.findByText("Dobro došli, Petar.")).closest("main")!;
    expect(within(page).queryAllByRole("link")).toHaveLength(0);
    expect(within(page).queryAllByRole("button")).toHaveLength(0);
    expect(within(screen.getByRole("complementary")).getByRole("link", { name: "Promeni lozinku" })).toHaveAttribute(
      "href",
      "/lozinka",
    );
  });

  it.each<[string, AccessOutcome]>([
    ["403", { status: 403 }],
    ["500", { status: 500 }],
    ["a network error", "network-error"],
  ])("shows the unavailable alert when the access check fails with %s", async (_name, outcome) => {
    api.defaults.adapter = serveAccessCheck(outcome);

    renderApp("/");

    // A connectivity failure also shows the global connection notice, a second alert.
    expect(await screen.findByText(unavailableMessage)).toHaveAttribute("role", "alert");
    expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByText("Provera pristupa...")).not.toBeInTheDocument();
  });
});
