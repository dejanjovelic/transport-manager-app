import { describe, expect, it } from "vitest";
import { placeReasonBubble } from "./reasonBubblePlacement";

const window = { width: 1000, height: 700 };
const bubble = { width: 200, height: 40 };

function button(left: number, top: number) {
  return { left, top, width: 100, height: 32 };
}

describe("placeReasonBubble", () => {
  it("opens on the preferred side when it fits, centred on the button", () => {
    expect(placeReasonBubble(button(500, 300), bubble, window, "start")).toEqual({
      side: "start",
      left: 290,
      top: 296,
      arrow: 20,
    });
    expect(placeReasonBubble(button(500, 300), bubble, window, "end")).toEqual({
      side: "end",
      left: 610,
      top: 296,
      arrow: 20,
    });
  });

  it("opens on the other side when the preferred side has no room", () => {
    // At the table's right edge there is no room after the button.
    expect(placeReasonBubble(button(880, 300), bubble, window, "end").side).toBe("start");
    // Near the left edge there is no room before it.
    expect(placeReasonBubble(button(100, 300), bubble, window, "start").side).toBe("end");
  });

  it("uses exactly the room there is: the margin from the window's edge is kept", () => {
    // start: 218 - 10 - 200 = 8, exactly the margin.
    expect(placeReasonBubble(button(218, 300), bubble, window, "start").side).toBe("start");
    expect(placeReasonBubble(button(217, 300), bubble, window, "start").side).toBe("end");
  });

  it("opens below, then above, when neither side fits, kept inside the window", () => {
    const narrow = { width: 360, height: 640 };
    const below = placeReasonBubble(button(200, 300), bubble, narrow, "start");
    expect(below).toEqual({ side: "below", left: 150, top: 342, arrow: 100 });

    const above = placeReasonBubble(button(200, 590), bubble, narrow, "start");
    expect(above.side).toBe("above");
    expect(above.top).toBe(540);
  });

  it("keeps the bubble inside the window along the side, with the arrow still on the button", () => {
    const placement = placeReasonBubble(button(500, 2), bubble, window, "start");
    expect(placement.top).toBe(8);
    expect(placement.arrow).toBe(12);
  });
});
