import { describe, expect, it } from "vitest";
import { placeCalendar } from "./calendarPlacement";

const calendar = { width: 260, height: 300 };
const screen = { width: 1200, height: 800 };
const field = (left: number, top: number, width = 400) => ({ left, top, width, height: 34 });

describe("placeCalendar", () => {
  it("opens under the field, left edges aligned", () => {
    expect(placeCalendar(field(700, 100), calendar, screen)).toEqual({ side: "below", left: 700, top: 140 });
  });

  it("opens above the field when there is not enough room below", () => {
    // 600 + 34 + 6 = 640; only 152 px left below, 586 above.
    expect(placeCalendar(field(700, 600), calendar, screen)).toEqual({ side: "above", left: 700, top: 294 });
  });

  it("stays below when the room below is just enough", () => {
    // Below starts at 492 and the calendar ends at 792, 8 px from the bottom.
    expect(placeCalendar(field(700, 452), calendar, screen).side).toBe("below");
    expect(placeCalendar(field(700, 453), calendar, screen).side).toBe("above");
  });

  it("shifts left to stay inside the window's right edge", () => {
    expect(placeCalendar(field(1000, 100), calendar, screen).left).toBe(1200 - 8 - 260);
  });

  it("keeps the margin from the left edge", () => {
    expect(placeCalendar(field(2, 100), calendar, screen).left).toBe(8);
  });

  it("centres a calendar wider than the window less its margins (touch days on a 320 px screen)", () => {
    expect(placeCalendar(field(16, 100, 250), { width: 318, height: 380 }, { width: 320, height: 640 }).left).toBe(1);
  });

  it("takes the larger side in a window too short for either", () => {
    const short = { width: 1200, height: 400 };
    expect(placeCalendar(field(10, 250), calendar, short)).toEqual({ side: "above", left: 10, top: 8 });
    expect(placeCalendar(field(10, 100), calendar, short)).toEqual({ side: "below", left: 10, top: 92 });
  });
});
