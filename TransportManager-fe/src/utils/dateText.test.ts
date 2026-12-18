import { describe, expect, it } from "vitest";
import { dateTextToIso, formatDateText, isoToDateText, parseDateText } from "./dateText";

const day = (date: Date | null | undefined) =>
  date ? [date.getFullYear(), date.getMonth() + 1, date.getDate()] : date;

describe("parseDateText", () => {
  it.each(["5.3.2027", "05.03.2027.", "5,3,2027", "5-3-2027", " 5.3.2027 ", "05.03.2027,", "5.03,2027"])(
    "reads %j as 5 March 2027",
    (text) => {
      expect(day(parseDateText(text))).toEqual([2027, 3, 5]);
    },
  );

  it.each([
    // `Date` would roll these over into the next month.
    "31.02.2027",
    "29.02.2027",
    "31.04.2027",
    "0.3.2027",
    "5.13.2027",
    "5.0.2027",
    // The browser would read this as 3 May.
    "5/3/2027",
    // The century would be a guess.
    "5.3.27",
    "5.3.202",
    "5.3.20271",
    "005.3.2027",
    "5..3.2027",
    "5.3.2027..",
    "abc",
    "5. 3. 2027",
    "2027-03-05",
    // The API's date type starts at year 1.
    "01.01.0000",
  ])("rejects %j", (text) => {
    expect(parseDateText(text)).toBeUndefined();
  });

  it("accepts the last day of February in a leap year", () => {
    expect(day(parseDateText("29.02.2028"))).toEqual([2028, 2, 29]);
  });

  it("keeps a four-digit year below 100 as typed", () => {
    expect(day(parseDateText("05.03.0099"))).toEqual([99, 3, 5]);
  });

  it("reads an empty or blank field as no date", () => {
    expect(parseDateText("")).toBeNull();
    expect(parseDateText("   ")).toBeNull();
  });
});

describe("conversions", () => {
  it("writes the normal form with two-digit day and month and a final dot", () => {
    expect(formatDateText(new Date(2027, 2, 5))).toBe("05.03.2027.");
  });

  it("turns the field's text into the API's date without a time-zone shift", () => {
    expect(dateTextToIso("20.12.2026.")).toBe("2026-12-20");
    expect(dateTextToIso("1.1.2027")).toBe("2027-01-01");
    expect(dateTextToIso("31,12,2026")).toBe("2026-12-31");
  });

  it("sends no date for an empty field", () => {
    expect(dateTextToIso("")).toBeNull();
  });

  it("shows the API's date in the field's form", () => {
    expect(isoToDateText("2026-12-20")).toBe("20.12.2026.");
    expect(isoToDateText("2027-01-05")).toBe("05.01.2027.");
    expect(isoToDateText(null)).toBe("");
  });
});
