/// <reference types="vite/client" />
import { beforeAll, describe, expect, it } from "vitest";
import mainCss from "./main.scss?inline";

// jsdom applies no styles, so the narrow card's width is checked on the compiled CSS.
let rules: CSSRuleList;

function narrowStyle(selector: string): CSSStyleDeclaration | undefined {
  const rule = Array.from(rules)
    .filter((candidate): candidate is CSSMediaRule =>
      candidate instanceof CSSMediaRule && candidate.conditionText.includes("max-width: 860px"))
    .flatMap((media) => Array.from(media.cssRules))
    .find((inner): inner is CSSStyleRule =>
      inner instanceof CSSStyleRule && inner.selectorText.split(",").some((part) => part.trim() === selector));
  return rule?.style;
}

beforeAll(() => {
  const style = document.createElement("style");
  style.textContent = mainCss;
  document.head.append(style);
  rules = style.sheet!.cssRules;
});

describe("centred card styles", () => {
  it("keeps the sign-in card at its normal width on a narrow screen", () => {
    const narrowCard = narrowStyle(".auth-card");
    expect(narrowCard).toBeDefined();
    expect(narrowCard?.getPropertyValue("width")).toBe("");
  });
});
