import { describe, expect, it } from "vitest";
import {
  emptyVehicleForm,
  isValidPlate,
  normalizePlate,
  parseConsumptionNorm,
  parseStartingMileage,
  toCreateVehicleRequest,
} from "./vehicleForm";

describe("parseStartingMileage", () => {
  it.each<[string, number]>([
    ["0", 0],
    ["125000", 125000],
    ["9999999", 9_999_999],
    // Dots only between groups of exactly three digits, as the list shows mileage.
    ["125.000", 125000],
    ["1.250", 1250],
    ["9.999.999", 9_999_999],
    ["1.000.000", 1_000_000],
    [" 125.000 ", 125000],
  ])("reads %j as %d km", (text, kilometers) => {
    expect(parseStartingMileage(text)).toBe(kilometers);
  });

  it.each([
    // Never read as another number: these are not whole kilometers in groups of three.
    "12.5",
    "1.25",
    "125.00",
    "1.2345",
    "12.34.567",
    "0.125",
    ".125",
    "125.",
    "125,000",
    "12 500",
    // Outside 0 to 9.999.999.
    "-5",
    "10000000",
    "10.000.000",
    "12.345.678",
    // Required.
    "",
    "   ",
    "abc",
  ])("rejects %j", (text) => {
    expect(parseStartingMileage(text)).toBeNull();
  });
});

describe("parseConsumptionNorm", () => {
  it.each<[string, number]>([
    ["32,5", 32.5],
    ["32.5", 32.5],
    ["0,1", 0.1],
    ["100", 100],
    ["100,0", 100],
    ["32,50", 32.5],
    [" 7 ", 7],
  ])("reads %j as %d", (text, norm) => {
    expect(parseConsumptionNorm(text)).toBe(norm);
  });

  it("treats a blank norm as absent", () => {
    expect(parseConsumptionNorm("")).toBeNull();
    expect(parseConsumptionNorm("  ")).toBeNull();
  });

  it.each(["0", "0,0", "-1", "32,55", "0,05", "100,1", "150", "1.000,5", "32,", "abc"])("rejects %j", (text) => {
    expect(parseConsumptionNorm(text)).toBeUndefined();
  });
});

describe("plate", () => {
  it("normalizes whitespace and uppercases Serbian letters", () => {
    expect(normalizePlate("  ča   123-ab ")).toBe("ČA 123-AB");
    expect(normalizePlate("čćđ šž-1")).toBe("ČĆĐ ŠŽ-1");
  });

  it.each<[string, boolean]>([
    ["bg 253-kl", true],
    ["ča 123-ab", true],
    ["W-12345A", true],
    ["A1", true],
    ["A", false],
    ["ABCDEFGHIJ12345", true],
    ["ABCDEFGHIJ123456", false],
    ["ABCDEFG  1234567", true],
    ["- -", false],
    ["BG_253", false],
    ["BG.253", false],
    ["ВG 253", false],
  ])("checks %j as %s", (plate, valid) => {
    expect(isValidPlate(plate)).toBe(valid);
  });
});

describe("toCreateVehicleRequest", () => {
  it("converts the numbers and sends absent optional values as null", () => {
    expect(
      toCreateVehicleRequest({ ...emptyVehicleForm, plate: "bg 253-kl", make: "Iveco", model: "Daily", startingMileage: "125.000" }),
    ).toEqual({
      plate: "bg 253-kl",
      make: "Iveco",
      model: "Daily",
      startingMileage: 125000,
      registrationExpiresOn: null,
      nextInspectionOn: null,
      consumptionNorm: null,
    });
  });
});
