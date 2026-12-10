/// <reference types="vite/client" />
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeAll, describe, expect, it } from "vitest";
import { CardList } from "../components/CardList";
import { MoreActionsMenu } from "../components/MoreActionsMenu";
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

/** The value of a property in the base (not narrow) rule whose selector list contains `selector`. */
function colourOf(selector: string, property: string): string {
  const rule = rules.find((candidate) => selectors(candidate).includes(selector) && candidate.style.getPropertyValue(property) !== "");
  const value = rule?.style.getPropertyValue(property);
  if (!value) {
    throw new Error(`No ${property} for ${selector}`);
  }
  return value;
}

function channels(colour: string): number[] {
  const hex = /^#([0-9a-f]{6})$/i.exec(colour);
  if (hex) {
    return [0, 2, 4].map((offset) => parseInt(hex[1].slice(offset, offset + 2), 16));
  }
  const rgb = /^rgba?\((\d+),\s*(\d+),\s*(\d+)/.exec(colour);
  if (rgb) {
    return rgb.slice(1, 4).map(Number);
  }
  throw new Error(`Unreadable colour ${colour}`);
}

/** WCAG 2 relative luminance. */
function luminance(colour: string): number {
  const [r, g, b] = channels(colour).map((channel) => {
    const value = channel / 255;
    return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrast(foreground: string, background: string): number {
  const [light, dark] = [luminance(foreground), luminance(background)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
}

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

  it("hides the active-accounts bar on a narrow screen", () => {
    const narrowBar = narrowRules.find((rule) => selectors(rule).includes(".stat-card__bar"));
    expect(narrowBar?.style.getPropertyValue("display")).toBe("none");
  });

  it.each([
    ["amber", ".stat-card--full"],
    ["red", ".stat-card--over"],
  ])("gives every text of the %s card state at least 4.5:1 contrast against its background", (_state, state) => {
    const background = colourOf(state, "background");
    const texts = [
      `${state} .stat-card__label`,
      `${state} .stat-card__value small`,
      `${state} .stat-card__note`,
    ].map((selector) => colourOf(selector, "color"));
    // The number keeps the general text colour in every state.
    texts.push(colourOf(".stat-card__value", "color"));
    for (const text of texts) {
      expect(contrast(text, background), `${text} on ${background}`).toBeGreaterThanOrEqual(4.5);
    }
  });

  it("makes the status switch span the full width on a narrow screen", () => {
    const narrowSwitch = narrowRules.find((rule) => selectors(rule).includes(".status-switch"));
    expect(narrowSwitch?.style.getPropertyValue("width")).toBe("100%");
  });

  describe("card actions on touch screens and with a mouse", () => {
    /**
     * The `min-height` the cascade gives `element` on a narrow screen, with or without a touch
     * screen: among the base, narrow, and (for touch) `any-pointer: coarse` rules whose selector
     * matches, the most specific wins, and the later one on a tie.
     */
    function minHeight(element: Element, touch: boolean): string {
      const sheet = Array.from(document.styleSheets).at(-1)!;
      const applies = (rule: CSSRule): CSSStyleRule[] => {
        if (rule instanceof CSSStyleRule) {
          return [rule];
        }
        if (rule instanceof CSSMediaRule) {
          const condition = rule.conditionText;
          if (condition.includes("max-width: 860px") || (touch && condition.includes("any-pointer: coarse"))) {
            return styleRules(rule.cssRules);
          }
        }
        return [];
      };
      const specificity = (selector: string): number => {
        const plain = selector.replace(/:where\([^)]*\)/g, "");
        const ids = (plain.match(/#[\w-]+/g) ?? []).length;
        const classes = (plain.match(/\.[\w-]+|\[[^\]]+\]|:(?!:)[\w-]+/g) ?? []).length;
        const elements = (plain.match(/(^|[\s>+~])[a-z]+/g) ?? []).length;
        return ids * 10000 + classes * 100 + elements;
      };
      const matches = (selector: string) => {
        try {
          return element.matches(selector);
        } catch {
          return false;
        }
      };
      let best: { weight: number; value: string } | null = null;
      for (const rule of Array.from(sheet.cssRules).flatMap(applies)) {
        const value = rule.style.getPropertyValue("min-height");
        const matching = selectors(rule).filter(matches);
        if (value === "" || matching.length === 0) {
          continue;
        }
        const weight = Math.max(...matching.map(specificity));
        if (best === null || weight >= best.weight) {
          best = { weight, value };
        }
      }
      return best?.value ?? "";
    }

    async function openCardMenu() {
      render(
        <CardList
          items={[{ id: "a" }]}
          getKey={(item) => item.id}
          renderCard={() => ({
            heading: "Marko Marković",
            actions: (
              <>
                <button type="button" className="secondary">Izmeni podatke</button>
                <MoreActionsMenu menuId="card-menu" items={[{ label: "Promeni ulogu", blockedReason: null, onSelect: () => undefined }]} />
              </>
            ),
          })}
        />,
      );
      await userEvent.click(screen.getByRole("button", { name: "Još" }));
      return {
        button: screen.getByRole("button", { name: "Izmeni podatke" }),
        more: screen.getByRole("button", { name: "Još" }),
        item: screen.getByRole("menuitem", { name: "Promeni ulogu" }),
      };
    }

    it("makes a card's action buttons and its Još menu items at least 44 px tall on touch screens", async () => {
      const { button, more, item } = await openCardMenu();

      for (const element of [button, more, item]) {
        expect(parseFloat(minHeight(element, true)), element.textContent ?? "").toBeGreaterThanOrEqual(44);
      }
    });

    it("keeps the normal control height with a mouse only", async () => {
      const { button, more, item } = await openCardMenu();

      expect(minHeight(button, false)).toBe("");
      expect(minHeight(more, false)).toBe("");
      expect(minHeight(item, false)).toBe("34px");
    });
  });
});
