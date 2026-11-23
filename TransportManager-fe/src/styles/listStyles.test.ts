/// <reference types="vite/client" />
import { beforeAll, describe, expect, it } from "vitest";
import mainCss from "./main.scss?inline";

// jsdom applies no styles, so the list styles are checked on the compiled CSS.
let rules: CSSStyleRule[];
let narrowRules: CSSStyleRule[];

function styleRules(list: CSSRuleList): CSSStyleRule[] {
  return Array.from(list).filter((rule): rule is CSSStyleRule => rule instanceof CSSStyleRule);
}

function selectors(rule: CSSStyleRule): string[] {
  return rule.selectorText.split(",").map((part) => part.trim());
}

beforeAll(() => {
  const style = document.createElement("style");
  style.textContent = mainCss;
  document.head.append(style);
  const all = style.sheet!.cssRules;
  const narrowMedia = Array.from(all).filter((rule): rule is CSSMediaRule =>
    rule instanceof CSSMediaRule && rule.conditionText.includes("max-width: 860px"));
  rules = [...styleRules(all), ...Array.from(all).filter((rule) => rule instanceof CSSMediaRule).flatMap(
    (media) => styleRules((media as CSSMediaRule).cssRules))];
  narrowRules = narrowMedia.flatMap((media) => styleRules(media.cssRules));
});

describe("list styles", () => {
  it("gives inputs and selects at least 16 px text on a narrow screen, through the global rule", () => {
    const global = narrowRules.find((rule) => ["input", "select", "textarea"].every((tag) => selectors(rule).includes(tag)));
    expect(global?.style.getPropertyValue("font-size")).toBe("16px");
  });

  it("does not override the text size of the filter bar's fields, so the global rule applies to them", () => {
    const fieldRules = rules.filter((rule) =>
      selectors(rule).some((selector) => /\.(filter-bar|search-field)/.test(selector) && /\b(input|select)\b/.test(selector)));
    for (const rule of fieldRules) {
      expect(rule.style.getPropertyValue("font-size"), rule.selectorText).toBe("");
    }
  });

  it("reserves one line for the active-account count, so the panel does not move while it is unknown", () => {
    const countLine = rules.find((rule) => selectors(rule).includes(".active-count"));
    expect(countLine?.style.getPropertyValue("min-height")).toBe("1lh");
  });

  it("makes the status switch span the full width on a narrow screen", () => {
    const narrowSwitch = narrowRules.find((rule) => selectors(rule).includes(".status-switch"));
    expect(narrowSwitch?.style.getPropertyValue("width")).toBe("100%");
  });
});
