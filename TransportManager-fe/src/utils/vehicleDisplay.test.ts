import { describe, expect, it } from "vitest";
import { formatInstantAsLocalDate } from "./vehicleDisplay";

describe("formatInstantAsLocalDate", () => {
  it("shows the local date of an instant during the day", () => {
    expect(formatInstantAsLocalDate("2026-11-15T13:30:00Z", "Europe/Belgrade")).toBe("15.11.2026.");
  });

  it("moves an instant just before UTC midnight to the next local day", () => {
    expect(formatInstantAsLocalDate("2026-11-15T23:30:00Z", "Europe/Belgrade")).toBe("16.11.2026.");
  });

  it("keeps the UTC date where the time zone has not passed midnight", () => {
    expect(formatInstantAsLocalDate("2026-11-15T23:30:00Z", "UTC")).toBe("15.11.2026.");
  });

  it("uses summer time: 22:30 UTC in July is already the next day in Belgrade", () => {
    expect(formatInstantAsLocalDate("2026-07-15T22:30:00Z", "Europe/Belgrade")).toBe("16.07.2026.");
  });

  it("pads single-digit days and months", () => {
    expect(formatInstantAsLocalDate("2026-01-05T08:00:00Z", "Europe/Belgrade")).toBe("05.01.2026.");
  });
});
