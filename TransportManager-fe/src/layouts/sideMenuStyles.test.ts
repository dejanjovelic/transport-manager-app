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

/** A rule outside every media query. */
function baseStyle(selector: string): CSSStyleDeclaration | undefined {
  return Array.from(rules).find(
    (rule): rule is CSSStyleRule =>
      rule instanceof CSSStyleRule && rule.selectorText.split(",").some((part) => part.trim() === selector),
  )?.style;
}

const headerHeight = "60px";

describe("application frame styles", () => {
  it("keeps the top bar in place while the page scrolls", () => {
    const topBar = baseStyle(".top-bar");

    expect(topBar?.getPropertyValue("position")).toBe("sticky");
    expect(topBar?.getPropertyValue("top")).toBe("0px");
    expect(topBar?.getPropertyValue("height")).toBe(headerHeight);
  });

  it("keeps the mockup's space between the top bar and the page content on wide and narrow screens", () => {
    const content = baseStyle(".app-layout__content");

    expect(content?.getPropertyValue("padding")).toBe("24px");
    // `flex: 1` is serialized in its long form.
    expect(content?.getPropertyValue("flex")).toBe("1 1 0%");
    expect(content?.getPropertyValue("min-width")).toBe("0px");
    expect(styleIn("max-width", ".app-layout__content")?.getPropertyValue("padding")).toBe("16px 14px 24px");
  });

  it("fits the full-screen card page /lozinka into the space below the top bar, so it does not scroll", () => {
    // The space left for the page: the window minus the top bar and the content area's padding
    // above and below (24 + 24 px wide, 16 + 24 px narrow).
    expect(baseStyle(".app-layout .auth-page")?.getPropertyValue("min-height")).toBe("calc(100vh - 108px)");
    expect(styleIn("max-width", ".app-layout .auth-page")?.getPropertyValue("min-height")).toBe(
      "calc(100vh - 100px)",
    );
  });

  it("hides the menu button on a wide screen and shows it on a narrow one", () => {
    expect(baseStyle(".top-bar__menu-button")?.getPropertyValue("display")).toBe("none");
    expect(styleIn("max-width", ".top-bar__menu-button")?.getPropertyValue("display")).toBe("inline-flex");
  });

  it("opens the narrow menu and its backdrop below the top bar, which stays above them and below dialogs", () => {
    const menu = styleIn("max-width", ".side-menu");
    const backdrop = styleIn("max-width", ".app-layout__backdrop");
    const topBarLayer = Number(baseStyle(".top-bar")?.getPropertyValue("z-index"));

    expect(menu?.getPropertyValue("top")).toBe(headerHeight);
    expect(menu?.getPropertyValue("height")).toBe(`calc(100% - ${headerHeight})`);
    expect(backdrop?.getPropertyValue("top")).toBe(headerHeight);
    expect(backdrop?.getPropertyValue("bottom")).toBe("0px");
    expect(topBarLayer).toBeGreaterThan(Number(menu?.getPropertyValue("z-index")));
    expect(topBarLayer).toBeGreaterThan(Number(backdrop?.getPropertyValue("z-index")));
    // Centred dialogs and the side panel (z-index 30) dim the top bar too.
    expect(topBarLayer).toBeLessThan(30);
  });

  it("keeps the wide side menu in place below the top bar", () => {
    const menu = baseStyle(".side-menu");

    expect(menu?.getPropertyValue("position")).toBe("sticky");
    expect(menu?.getPropertyValue("top")).toBe(headerHeight);
  });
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
