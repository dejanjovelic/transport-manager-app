import { describe, expect, it } from "vitest";
import { menuGap, menuMargin, placeMenu } from "./menuPlacement";

const window = { width: 1280, height: 600 };
const menu = { width: 220, height: 180 };
const button = (left: number, top: number) => ({ left, top, width: 60, height: 34 });

describe("more-actions menu placement", () => {
  it("opens below the button, right-aligned with it, when there is room", () => {
    expect(placeMenu(button(900, 100), menu, window)).toEqual({ side: "below", left: 960 - 220, top: 134 + menuGap });
  });

  it("opens below when the menu exactly fits", () => {
    const top = window.height - menuMargin - menu.height - menuGap - 34;
    expect(placeMenu(button(900, top), menu, window).side).toBe("below");
    expect(placeMenu(button(900, top + 1), menu, window).side).toBe("above");
  });

  it("opens upward near the window's bottom, fully inside the window", () => {
    expect(placeMenu(button(900, 540), menu, window)).toEqual({ side: "above", left: 740, top: 540 - menuGap - 180 });
  });

  it("stays below when there is even less room above", () => {
    const short = { width: 1280, height: 200 };
    expect(placeMenu(button(900, 60), menu, short)).toEqual({ side: "below", left: 740, top: 200 - menuMargin - 180 });
  });

  it("moves sideways to stay inside the window", () => {
    expect(placeMenu(button(10, 100), menu, window).left).toBe(menuMargin);
    expect(placeMenu(button(1250, 100), { width: 220, height: 180 }, window).left).toBe(1280 - menuMargin - 220);
  });
});
