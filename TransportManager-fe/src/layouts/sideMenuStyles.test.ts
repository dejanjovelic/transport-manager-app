/// <reference types="vite/client" />
import { beforeAll, describe, expect, it } from "vitest";
import layoutCss from "../styles/_layout.scss?inline";

// jsdom applies no styles, so the narrow menu's visibility rules are checked on the compiled CSS.
// The side menu is hidden behind the menu button at 1520 px or less; every other narrow-screen
// style applies at 860 px or less (docs/DESIGN.md, "Application frame").
const menuHidden = "max-width: 1520px";
const narrow = "max-width: 860px";
const openMenuSelector = ".app-layout--menu-open .side-menu";
let rules: CSSRuleList;

function mediaRules(mediaCondition: string): CSSMediaRule[] {
  return Array.from(rules).filter(
    (rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.conditionText.includes(mediaCondition),
  );
}

/** Every selector of the style rules inside the media queries with this condition. */
function selectorsIn(mediaCondition: string): string[] {
  return mediaRules(mediaCondition)
    .flatMap((media) => Array.from(media.cssRules))
    .filter((rule): rule is CSSStyleRule => rule instanceof CSSStyleRule)
    .flatMap((rule) => rule.selectorText.split(",").map((part) => part.trim()));
}

function styleIn(mediaCondition: string, selector: string): CSSStyleDeclaration | undefined {
  const rule = mediaRules(mediaCondition).flatMap((media) => Array.from(media.cssRules)).find(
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
    expect(styleIn(narrow, ".app-layout__content")?.getPropertyValue("padding")).toBe("16px 14px 24px");
  });

  it("fits the full-screen card page /lozinka into the space below the top bar, so it does not scroll", () => {
    // The space left for the page: the window minus the top bar and the content area's padding
    // above and below (24 + 24 px wide, 16 + 24 px narrow).
    expect(baseStyle(".app-layout .auth-page")?.getPropertyValue("min-height")).toBe("calc(100vh - 108px)");
    expect(styleIn(narrow, ".app-layout .auth-page")?.getPropertyValue("min-height")).toBe(
      "calc(100vh - 100px)",
    );
  });

  it("hides the menu button above 1520 px and shows it at 1520 px or less", () => {
    expect(baseStyle(".top-bar__menu-button")?.getPropertyValue("display")).toBe("none");
    expect(styleIn(menuHidden, ".top-bar__menu-button")?.getPropertyValue("display")).toBe("inline-flex");
  });

  it("hides the side menu at 1520 px or less, off the screen and out of the Tab order", () => {
    const menu = styleIn(menuHidden, ".side-menu");

    expect(menu?.getPropertyValue("position")).toBe("fixed");
    expect(menu?.getPropertyValue("transform")).toBe("translateX(-100%)");
    expect(menu?.getPropertyValue("visibility")).toBe("hidden");
  });

  it("moves only the side menu to the 1520 px breakpoint and keeps every other narrow-screen style at 860 px", () => {
    const menuSelectors = [".side-menu", openMenuSelector, ".app-layout__backdrop", ".top-bar__menu-button"];

    expect(new Set(selectorsIn(menuHidden))).toEqual(new Set(menuSelectors));
    expect(selectorsIn(narrow)).toEqual(
      expect.arrayContaining([".top-bar", ".app-layout__content", ".app-layout .auth-page", ".app-layout .private-page > section"]),
    );
    for (const selector of menuSelectors) {
      expect(selectorsIn(narrow), selector).not.toContain(selector);
    }
  });

  it("opens the narrow menu and its backdrop below the top bar, which stays above them and below dialogs", () => {
    const menu = styleIn(menuHidden, ".side-menu");
    const backdrop = styleIn(menuHidden, ".app-layout__backdrop");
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
    const opened = styleIn(menuHidden, openMenuSelector);

    expect(opened?.getPropertyValue("visibility")).toBe("visible");
    expect(opened?.getPropertyValue("transition")).toMatch(/(^|,)\s*visibility 0s(\s|,|$)/);
  });

  it("does not animate the opened menu when reduced motion is requested", () => {
    expect(styleIn("prefers-reduced-motion", openMenuSelector)?.getPropertyValue("transition")).toBe("none");
  });
});
