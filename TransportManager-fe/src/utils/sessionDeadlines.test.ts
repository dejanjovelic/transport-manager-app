import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from "axios";
import { describe, expect, it } from "vitest";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import {
  formatCountdown,
  nextPhaseChangeIn,
  sessionPhase,
  toSessionDeadlines,
} from "./sessionDeadlines";

describe("session deadlines", () => {
  it("converts remaining seconds, including numeric strings, relative to the receipt time", () => {
    const deadlines = toSessionDeadlines(
      { idleExpiresInSeconds: "1800", absoluteExpiresInSeconds: 28800, warningLeadSeconds: 300 },
      1000,
    );

    expect(deadlines).toEqual({
      idleExpiresAt: 1000 + 1_800_000,
      absoluteExpiresAt: 1000 + 28_800_000,
      warningLeadMs: 300_000,
      receivedAt: 1000,
    });
  });

  it("never places the idle deadline after the absolute deadline", () => {
    const deadlines = toSessionDeadlines(
      { idleExpiresInSeconds: 600, absoluteExpiresInSeconds: 120, warningLeadSeconds: 60 },
      0,
    );

    expect(deadlines.idleExpiresAt).toBe(120_000);
  });

  it("moves through active, idle warning and expiry around the idle deadline", () => {
    const deadlines = { idleExpiresAt: 600_000, absoluteExpiresAt: 3_600_000, warningLeadMs: 60_000, receivedAt: 0 };

    expect(sessionPhase(deadlines, 539_999).kind).toBe("active");
    expect(sessionPhase(deadlines, 540_000)).toEqual({ kind: "idle-warning", remainingMs: 60_000 });
    expect(sessionPhase(deadlines, 600_000).kind).toBe("expired");
  });

  it("prefers the absolute warning once the absolute deadline is within the lead", () => {
    const deadlines = { idleExpiresAt: 3_590_000, absoluteExpiresAt: 3_600_000, warningLeadMs: 60_000, receivedAt: 0 };

    expect(sessionPhase(deadlines, 3_545_000)).toEqual({
      kind: "absolute-warning",
      remainingMs: 45_000,
    });
  });

  it.each([
    { gapMs: 0, kind: "absolute-warning" },
    { gapMs: 1000, kind: "absolute-warning" },
    { gapMs: 59_999, kind: "absolute-warning" },
    { gapMs: 60_000, kind: "idle-warning" },
    { gapMs: 61_000, kind: "idle-warning" },
  ])("starts one $kind a lead before the earlier deadline when the absolute one is $gapMs ms later", ({ gapMs, kind }) => {
    const deadlines = {
      idleExpiresAt: 600_000,
      absoluteExpiresAt: 600_000 + gapMs,
      warningLeadMs: 60_000,
      receivedAt: 0,
    };

    expect(sessionPhase(deadlines, 539_999).kind).toBe("active");
    expect(sessionPhase(deadlines, 540_000)).toEqual({ kind, remainingMs: 60_000 });
    // The kind never changes before expiry, so the dialog never switches.
    for (let now = 540_000; now < 600_000; now += 500) {
      expect(sessionPhase(deadlines, now).kind).toBe(kind);
    }
    expect(sessionPhase(deadlines, 599_999)).toEqual({ kind, remainingMs: 1 });
    expect(sessionPhase(deadlines, 600_000).kind).toBe("expired");
  });

  it("schedules the next evaluation at the next warning or expiry moment", () => {
    const deadlines = { idleExpiresAt: 600_000, absoluteExpiresAt: 3_600_000, warningLeadMs: 60_000, receivedAt: 0 };

    expect(nextPhaseChangeIn(deadlines, 0)).toBe(540_000);
    expect(nextPhaseChangeIn(deadlines, 540_000)).toBe(60_000);
    expect(nextPhaseChangeIn(deadlines, 600_000)).toBe(2_940_000);
    expect(nextPhaseChangeIn(deadlines, 3_600_000)).toBe(0);
  });

  it("formats the countdown as minutes and seconds, rounding up", () => {
    expect(formatCountdown(300_000)).toBe("05:00");
    expect(formatCountdown(59_001)).toBe("01:00");
    expect(formatCountdown(1)).toBe("00:01");
    expect(formatCountdown(-5)).toBe("00:00");
  });
});

describe("request failure classification", () => {
  const config = { headers: new AxiosHeaders() } as InternalAxiosRequestConfig;
  const withStatus = (status: number) =>
    new AxiosError("failed", undefined, config, undefined, {
      status,
      statusText: "",
      data: "",
      headers: new AxiosHeaders(),
      config,
    });

  it.each([
    ["no response", new AxiosError("Network Error", AxiosError.ERR_NETWORK, config), true],
    ["a timeout", new AxiosError("timeout", AxiosError.ECONNABORTED, config), true],
    ["502", withStatus(502), true],
    ["503", withStatus(503), true],
    ["504", withStatus(504), true],
    ["500", withStatus(500), false],
    ["401", withStatus(401), false],
    ["403", withStatus(403), false],
    ["a non-HTTP error", new Error("boom"), false],
  ])("classifies %s", (_name, error, connectivity) => {
    expect(isConnectivityFailure(error)).toBe(connectivity);
  });

  it("recognizes only 401 as unauthorized", () => {
    expect(isUnauthorized(withStatus(401))).toBe(true);
    expect(isUnauthorized(withStatus(403))).toBe(false);
  });
});
