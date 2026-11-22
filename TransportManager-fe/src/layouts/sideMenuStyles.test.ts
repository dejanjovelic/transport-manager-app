/// <reference types="vite/client" />
import { beforeAll, describe, expect, it } from "vitest";
import layoutCss from "../styles/_layout.scss?inline";

// jsdom applies no styles, so the narrow menu's visibility rules are checked on the compiled CSS.
const openMenuSelector = ".app-layout--menu-open .side-menu";
let rules: CSSRuleList;

function styleIn(mediaCondition: string, selector: string): CSSStyleDeclaration | undefined {
  const media = Array.from(rules).find(
    (rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.conditionText.includes(mediaCondition),
  );
  const rule = Array.from(media?.cssRules ?? []).find(
    (inner): inner is CSSStyleRule =>
      inner instanceof CSSStyleRule && inner.selectorText.split(",").some((part) => part.trim() === selector),
  );
  return rule?.style;
}

beforeAll(() => {
  const style = document.createElement("style");
  style.textContent = layoutCss;
  document.head.append(style);
  rules = style.sheet!.cssRules;
});

describe("narrow side menu styles", () => {
  it("makes the opened menu visible at once, so focus can move into it while it slides in", () => {
    const opened = styleIn("max-width", openMenuSelector);

    expect(opened?.getPropertyValue("visibility")).toBe("visible");
    expect(opened?.getPropertyValue("transition")).toMatch(/(^|,)\s*visibility 0s(\s|,|$)/);
  });

  it("does not animate the opened menu when reduced motion is requested", () => {
    expect(styleIn("prefers-reduced-motion", openMenuSelector)?.getPropertyValue("transition")).toBe("none");
  });
});
