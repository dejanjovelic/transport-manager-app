/// <reference types="vite/client" />
import { beforeAll, describe, expect, it } from "vitest";
import mainCss from "./main.scss?inline";

// jsdom applies no styles, so the side panel's layout rules are checked on the compiled CSS.
let sheet: CSSStyleSheet;

function styleRules(list: CSSRuleList): CSSStyleRule[] {
  return Array.from(list).filter((rule): rule is CSSStyleRule => rule instanceof CSSStyleRule);
}

function mediaRules(condition: string): CSSStyleRule[] {
  return Array.from(sheet.cssRules)
    .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.conditionText.includes(condition))
    .flatMap((media) => styleRules(media.cssRules));
}

/** The value of `property` in the rules for exactly `selector`, the last one winning. */
function valueIn(rules: CSSStyleRule[], selector: string, property: string): string {
  const values = rules
    .filter((rule) => rule.selectorText.split(",").map((part) => part.trim()).includes(selector))
    .map((rule) => rule.style.getPropertyValue(property))
    .filter((value) => value !== "");
  return values.at(-1) ?? "";
}

/** Every style rule in source order, media rules' contents in place. */
function order(): CSSStyleRule[] {
  return Array.from(sheet.cssRules).flatMap((rule) =>
    rule instanceof CSSMediaRule ? styleRules(rule.cssRules) : rule instanceof CSSStyleRule ? [rule] : []);
}

/** Specificity (ids, classes, elements) of a simple compound selector such as `button.icon-button`. */
function specificity(selector: string): [number, number, number] {
  return [
    (selector.match(/#[\w-]+/g) ?? []).length,
    (selector.match(/\.[\w-]+|\[[^\]]+\]|:(?!:)[\w-]+/g) ?? []).length,
    (selector.match(/(^|[\s>+~])[a-z]+/g) ?? []).length,
  ];
}

function compare(a: number[], b: number[]): number {
  return a.map((value, index) => value - b[index]).find((difference) => difference !== 0) ?? 0;
}

beforeAll(() => {
  const style = document.createElement("style");
  style.textContent = mainCss;
  document.head.append(style);
  sheet = style.sheet!;
});

describe("side panel styles", () => {
  it("is about 440 px wide at the right edge and as tall as the screen", () => {
    const base = styleRules(sheet.cssRules);

    expect(valueIn(base, ".dialog--panel", "width")).toBe("min(100%, 440px)");
    expect(valueIn(base, ".dialog--panel", "height")).toBe("100%");
    expect(valueIn(base, ".dialog-backdrop--panel", "justify-content")).toBe("flex-end");
  });

  it("fills the width on a narrow screen", () => {
    expect(valueIn(mediaRules("max-width: 860px"), ".dialog--panel", "width")).toBe("100%");
  });

  it("gives the ✕ a tap area of at least 44 × 44 px on touch screens, overriding the icon-button size", () => {
    const touch = mediaRules("any-pointer: coarse");
    const touchRule = touch.find((rule) => rule.selectorText.includes("dialog__close"))!;
    const iconRule = styleRules(sheet.cssRules).find((rule) => rule.selectorText === "button.icon-button")!;

    expect(parseFloat(touchRule.style.getPropertyValue("width"))).toBeGreaterThanOrEqual(44);
    expect(parseFloat(touchRule.style.getPropertyValue("height"))).toBeGreaterThanOrEqual(44);
    // The ✕ is also an icon-button (34 px wide); the touch rule wins only if it is at least as
    // specific and comes later.
    expect(compare(specificity(touchRule.selectorText), specificity(iconRule.selectorText))).toBeGreaterThanOrEqual(0);
    expect(order().indexOf(touchRule)).toBeGreaterThan(order().indexOf(iconRule));
  });

  it("adds no space below the form, so its buttons end at the bottom edge of the panel", () => {
    document.body.innerHTML = `
      <section class="dialog dialog--panel">
        <div class="dialog__body">
          <form><input><div class="dialog-actions"><button>Sačuvaj</button></div></form>
        </div>
      </section>`;
    const form = document.querySelector("form")!;
    const loading = document.createElement("p");
    document.querySelector(".dialog__body")!.replaceChildren(loading);
    const matching = (element: Element) =>
      order().filter((rule) => rule.style.getPropertyValue("margin-bottom") !== "" && element.matches(rule.selectorText));

    expect(matching(loading).length).toBeGreaterThan(0);
    document.querySelector(".dialog__body")!.replaceChildren(form);
    expect(matching(form)).toEqual([]);
    document.body.innerHTML = "";
  });

  it("keeps the form's buttons at the bottom while the fields scroll", () => {
    const base = styleRules(sheet.cssRules);

    expect(valueIn(base, ".dialog__body", "overflow-y")).toBe("auto");
    expect(valueIn(base, ".dialog__body .dialog-actions", "position")).toBe("sticky");
    expect(valueIn(base, ".dialog__body .dialog-actions", "bottom")).toBe("0px");
  });
});

describe("dialog button row and page scroll styles", () => {
  it("puts 12 px between the buttons of a dialog's button row", () => {
    expect(valueIn(styleRules(sheet.cssRules), ".dialog-actions", "gap")).toBe("12px");
  });

  it("makes the buttons of the row at least 44 px tall on touch screens", () => {
    const touch = mediaRules("any-pointer: coarse");

    expect(parseFloat(valueIn(touch, ".dialog-actions button", "min-height"))).toBeGreaterThanOrEqual(44);
  });

  it("stops the page scrolling while a dialog is open and always keeps the scrollbar's space", () => {
    const base = styleRules(sheet.cssRules);

    expect(valueIn(base, "html.dialog-open", "overflow")).toBe("hidden");
    expect(valueIn(base, "html", "scrollbar-gutter")).toBe("stable");
  });

  it("stacks both texts of a button label in one place and hides the one not shown", () => {
    const base = styleRules(sheet.cssRules);

    expect(valueIn(base, ".button-label", "display")).toBe("inline-grid");
    expect(valueIn(base, ".button-label__text", "grid-area").replace(/\s/g, "")).toMatch(/^1\/1/);
    document.body.innerHTML =
      '<span class="button-label"><span class="button-label__text">A</span>' +
      '<span class="button-label__text" aria-hidden="true">B</span></span>';
    const [shown, hidden] = Array.from(document.querySelectorAll(".button-label__text"));
    const visibility = (element: Element) =>
      base.filter((rule) => element.matches(rule.selectorText)).map((rule) => rule.style.getPropertyValue("visibility")).filter(Boolean);

    expect(visibility(hidden)).toEqual(["hidden"]);
    expect(visibility(shown)).toEqual([]);
    document.body.innerHTML = "";
  });
});
