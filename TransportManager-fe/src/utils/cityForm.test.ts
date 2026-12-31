import { describe, expect, it } from "vitest";
import { isValidPostalCode } from "./cityForm";

describe("isValidPostalCode", () => {
  it.each(["1", "19210", "110 00", "LV-1010", "sw1a 1AA", ` ${"1".repeat(12)} `])("accepts %j", (value) => {
    expect(isValidPostalCode(value)).toBe(true);
  });

  // The fifth-last value starts with a Cyrillic letter that looks like the Latin A.
  it.each(["", "   ", "1".repeat(13), "ABC", "-", "А1000", "Š1000", "١٢٣", "19.210", "19\t210"])("refuses %j", (value) => {
    expect(isValidPostalCode(value)).toBe(false);
  });
});
