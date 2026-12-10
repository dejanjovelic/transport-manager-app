/// <reference types="vite/client" />
import { afterEach, beforeAll, describe, expect, it } from "vitest";
import mainCss from "./main.scss?inline";

// jsdom applies no styles, so the placement of the success pop-ups (docs/DESIGN.md, "Success
// pop-ups") is checked on the compiled CSS.
let sheet: CSSStyleSheet;

function styleRules(list: CSSRuleList): CSSStyleRule[] {
  return Array.from(list).filter((rule): rule is CSSStyleRule => rule instanceof CSSStyleRule);
}

function narrowRules(): CSSStyleRule[] {
  return Array.from(sheet.cssRules)
    .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.conditionText.includes("max-width: 860px"))
    .flatMap((media) => styleRules(media.cssRules));
}

/** The value of `property` from the last rule in `rules` that applies to `element`. */
function valueFor(rules: CSSStyleRule[], element: Element, property: string): string {
  const values = rules
    .filter((rule) => element.matches(rule.selectorText))
    .map((rule) => rule.style.getPropertyValue(property))
    .filter((value) => value !== "");
  return values.at(-1) ?? "";
}

/** The pop-up region, optionally with an open side panel in the dialog layer next to it. */
function render(withPanel: boolean): Element {
  document.body.innerHTML =
    '<div class="session-content"><div class="pop-ups"></div></div>' +
    `<div class="dialog-layer">${withPanel ? '<section class="dialog dialog--panel"></section>' : ""}</div>`;
  return document.querySelector(".pop-ups")!;
}

beforeAll(() => {
  const style = document.createElement("style");
  style.textContent = mainCss;
  document.head.append(style);
  sheet = style.sheet!;
});

afterEach(() => {
  document.body.innerHTML = "";
});

describe("success pop-up placement", () => {
  it("sits at the bottom centre of a wide screen, also while a side panel is open", () => {
    for (const withPanel of [false, true]) {
      const region = render(withPanel);
      const base = styleRules(sheet.cssRules);

      expect(valueFor(base, region, "bottom")).toBe("20px");
      expect(valueFor(base, region, "left")).toBe("50%");
      expect(valueFor(base, region, "transform")).toBe("translateX(-50%)");
      expect(valueFor(base, region, "right")).toBe("");
      expect(valueFor(base, region, "max-width")).toMatch(/^min\(400px, /);
    }
  });

  it("spans the full bottom width of a narrow screen without a side panel", () => {
    const region = render(false);
    const narrow = narrowRules();

    expect(valueFor(narrow, region, "left")).toBe("14px");
    expect(valueFor(narrow, region, "right")).toBe("14px");
    expect(valueFor(narrow, region, "bottom")).toBe("14px");
    expect(valueFor(narrow, region, "transform")).toBe("none");
  });

  it("sits above the side panel's button row on a narrow screen while a side panel is open", () => {
    const region = render(true);
    const narrow = narrowRules();
    // The panel's button row on a touch screen: border, padding, 44 px buttons, padding.
    const buttonRowHeight = 1 + 14 + 44 + 14;

    expect(valueFor(narrow, region, "left")).toBe("14px");
    expect(valueFor(narrow, region, "right")).toBe("14px");
    expect(parseFloat(valueFor(narrow, region, "bottom"))).toBeGreaterThanOrEqual(buttonRowHeight + 14);
  });
});
