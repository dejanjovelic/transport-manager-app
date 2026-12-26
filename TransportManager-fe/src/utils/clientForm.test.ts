import { describe, expect, it } from "vitest";
import { isValidTaxNumber } from "./clientForm";

describe("isValidTaxNumber", () => {
  it.each(["12", "A1", "ATU12345678", "atu12345678", "100 12-3.4/56", ` ${"1".repeat(30)} `])("accepts %j", (value) => {
    expect(isValidTaxNumber(value)).toBe(true);
  });

  // The third-last value is Cyrillic, which looks like the Latin ATU.
  it.each(["", " 1 ", "1".repeat(31), "ATU", "-./", "100_123", "100\t123", "АТУ12345678", "Š12345678", "١٢٣"])("refuses %j", (value) => {
    expect(isValidTaxNumber(value)).toBe(false);
  });
});
