/// <reference types="vite/client" />
import { beforeAll, describe, expect, it } from "vitest";
import mainCss from "./main.scss?inline";

// jsdom applies no styles, so the date field's rules are checked on the compiled CSS.
let sheet: CSSStyleSheet;

function styleRules(list: CSSRuleList): CSSStyleRule[] {
  return Array.from(list).filter((rule): rule is CSSStyleRule => rule instanceof CSSStyleRule);
}

/** The last value of `property` in the rules for exactly `selector`. */
function valueIn(rules: CSSStyleRule[], selector: string, property: string): string {
  const values = rules
    .filter((rule) => rule.selectorText.split(",").map((part) => part.trim()).includes(selector))
    .map((rule) => rule.style.getPropertyValue(property).trim())
    .filter((value) => value !== "");
  return values.at(-1) ?? "";
}

function luminance(hex: string): number {
  const [r, g, b] = [1, 3, 5].map((offset) => {
    const value = parseInt(hex.slice(offset, offset + 2), 16) / 255;
    return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

const contrast = (a: string, b: string) => {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
};

/** A colour as `#rrggbb`, whether the compiled CSS writes it as hex or `rgb()`. */
function hex(colour: string): string {
  const rgb = /^rgba?\((\d+),\s*(\d+),\s*(\d+)/.exec(colour);
  return rgb ? `#${rgb.slice(1, 4).map((channel) => Number(channel).toString(16).padStart(2, "0")).join("")}` : colour;
}

beforeAll(() => {
  const style = document.createElement("style");
  style.textContent = mainCss;
  document.head.append(style);
  sheet = style.sheet!;
});

describe("date field styles", () => {
  it("places the calendar against the window, so no scrolling ancestor clips it", () => {
    expect(valueIn(styleRules(sheet.cssRules), ".date-field__calendar", "position")).toBe("fixed");
  });

  it("gives the placeholder at least 4.5:1 contrast against the white field", () => {
    const base = styleRules(sheet.cssRules);
    const placeholder = valueIn(base, ".date-field__row input::placeholder", "color");
    expect(valueIn(base, ".date-field__row input::placeholder", "opacity")).toBe("1");
    expect(contrast(hex(placeholder), "#ffffff")).toBeGreaterThanOrEqual(4.5);
  });

  it("makes the day cells and month arrows at least 44 px on touch screens only", () => {
    const coarse = Array.from(sheet.cssRules)
      .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.conditionText.includes("any-pointer: coarse"))
      .flatMap((media) => styleRules(media.cssRules));
    for (const property of [
      "--rdp-day-width",
      "--rdp-day-height",
      "--rdp-day_button-width",
      "--rdp-day_button-height",
      "--rdp-nav_button-width",
      "--rdp-nav_button-height",
    ]) {
      expect(valueIn(coarse, ".date-field__calendar", property), property).toBe("44px");
      expect(valueIn(styleRules(sheet.cssRules), ".date-field__calendar", property), property).not.toBe("44px");
    }
  });
});
