import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook } from "@testing-library/react";
import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from "axios";
import { createElement, type ReactNode } from "react";
import { describe, expect, it } from "vitest";
import {
  classifyUserWriteFailure,
  rememberedOutcomeHint,
  rememberedOutcomePasswordNote,
  unknownOutcomeMessage,
  unknownOutcomePasswordNote,
} from "./userWriteFailure";
import { useUserWriteOutcome } from "./useUserWriteOutcome";

const config = { headers: new AxiosHeaders() } as InternalAxiosRequestConfig;
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";

function failure(status: number, data: unknown = "") {
  return new AxiosError("failed", AxiosError.ERR_BAD_RESPONSE, config, undefined, {
    status,
    statusText: "",
    data,
    headers: new AxiosHeaders(),
    config,
  });
}

const networkError = new AxiosError("Network Error", AxiosError.ERR_NETWORK, config);
const timeout = new AxiosError("timeout of 30000ms exceeded", AxiosError.ECONNABORTED, config);

describe("classifyUserWriteFailure", () => {
  it("recognizes DATABASE_BUSY before the connectivity check", () => {
    expect(classifyUserWriteFailure(failure(503, { code: "DATABASE_BUSY", message: busyMessage }))).toEqual({
      kind: "databaseBusy",
      message: busyMessage,
    });
  });

  it.each([
    ["no response", networkError],
    ["the timeout", timeout],
    ["502", failure(502)],
    ["504", failure(504)],
    ["503 without DATABASE_BUSY", failure(503, { code: "OTHER", message: "x" })],
    ["503 without a body", failure(503)],
  ])("treats %s as an unknown outcome", (_name, error) => {
    expect(classifyUserWriteFailure(error)).toEqual({ kind: "unknownOutcome" });
  });

  it("returns the field errors of a ValidationProblemDetails", () => {
    const errors = { username: ["poruka"] };
    expect(classifyUserWriteFailure(failure(400, { title: "x", errors }))).toEqual({ kind: "validation", errors });
  });

  it("returns the code and message of an ApiErrorDto", () => {
    expect(classifyUserWriteFailure(failure(400, { code: "USERNAME_TAKEN", message: "zauzeto" }))).toEqual({
      kind: "rejection",
      code: "USERNAME_TAKEN",
      message: "zauzeto",
    });
  });

  it("leaves a 401 to the central session handling", () => {
    expect(classifyUserWriteFailure(failure(401))).toEqual({ kind: "unauthorized" });
  });

  it.each([
    ["an empty 403", failure(403)],
    ["a 400 without a known shape", failure(400, "text")],
    ["an error that is not an HTTP error", new Error("x")],
  ])("reports %s as another failure", (_name, error) => {
    expect(classifyUserWriteFailure(error)).toEqual({ kind: "other" });
  });
});

describe("useUserWriteOutcome", () => {
  function setup(issuesTemporaryPassword: boolean) {
    const queryClient = new QueryClient();
    queryClient.setQueryData(["users", "list", { page: 1 }], { items: [] });
    queryClient.setQueryData(["other"], 1);
    const wrapper = ({ children }: { children: ReactNode }) =>
      createElement(QueryClientProvider, { client: queryClient }, children);
    const { result } = renderHook(
      () => useUserWriteOutcome({ issuesTemporaryPassword, staleQueryKeys: [["users", "list"]] }),
      { wrapper },
    );
    return { result, queryClient };
  }

  const usernameTaken = failure(400, { code: "USERNAME_TAKEN", message: "zauzeto" });

  it("marks only the given queries stale after an unknown outcome and adds the password note", () => {
    const { result, queryClient } = setup(true);

    let handled!: ReturnType<typeof result.current.failed>;
    act(() => {
      handled = result.current.failed(networkError);
    });

    expect(handled.formMessages).toEqual([unknownOutcomeMessage, unknownOutcomePasswordNote]);
    expect(queryClient.getQueryState(["users", "list", { page: 1 }])?.isInvalidated).toBe(true);
    expect(queryClient.getQueryState(["other"])?.isInvalidated).toBe(false);
  });

  it("adds the hint to a following rejection until a save succeeds", () => {
    const { result } = setup(true);

    expect(result.current.failed(usernameTaken).formMessages).toEqual([]);
    result.current.failed(networkError);
    // Replies that say nothing about the earlier attempt keep the flag.
    result.current.failed(failure(503, { code: "DATABASE_BUSY", message: busyMessage }));
    result.current.failed(failure(400, { errors: { username: ["x"] } }));
    result.current.failed(failure(500, { code: "UNEXPECTED_ERROR", message: "x" }));
    expect(result.current.failed(usernameTaken).formMessages).toEqual([
      rememberedOutcomeHint,
      rememberedOutcomePasswordNote,
    ]);

    result.current.succeeded();
    expect(result.current.failed(usernameTaken).formMessages).toEqual([]);
  });

  it.each(["USER_VERSION_CONFLICT", "ACCOUNT_ALREADY_ACTIVE", "ACCOUNT_ALREADY_INACTIVE"])(
    "adds the hint without the password note to %s for a write that issues no password",
    (code) => {
      const { result } = setup(false);
      result.current.failed(networkError);

      expect(result.current.failed(failure(409, { code, message: "x" })).formMessages).toEqual([rememberedOutcomeHint]);
    },
  );

  it("adds no hint to codes that say nothing about an earlier attempt", () => {
    const { result } = setup(true);
    result.current.failed(networkError);

    expect(
      result.current.failed(failure(400, { code: "ACTIVE_ACCOUNT_LIMIT_REACHED", message: "x" })).formMessages,
    ).toEqual([]);
  });
});
