/// <reference types="vite/client" />
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeAll, describe, expect, it } from "vitest";
import { CardList } from "../components/CardList";
import { MoreActionsMenu } from "../components/MoreActionsMenu";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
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

/**
 * The value of `property` that the cascade gives `element` on a narrow screen, with or without a
 * touch screen: among the base, narrow, and (for touch) `any-pointer: coarse` rules whose selector
 * matches, the most specific wins, and the later one on a tie.
 */
function cascaded(element: Element, property: string, touch: boolean): string {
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
    // `:not()` itself adds nothing; the selector inside it counts.
  const classes = (plain.match(/\.[\w-]+|\[[^\]]+\]|:(?!:)(?!not\()[\w-]+/g) ?? []).length;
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
    const value = rule.style.getPropertyValue(property);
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


/** The `min-height` the cascade gives `element` on a narrow screen, with or without a touch screen. */
function minHeight(element: Element, touch: boolean): string {
  return cascaded(element, "min-height", touch);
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

  it("shows an empty value as muted italic text that stays readable on a white row", () => {
    expect(colourOf(".empty-value", "font-style")).toBe("italic");
    expect(contrast(colourOf(".empty-value", "color"), "#ffffff")).toBeGreaterThanOrEqual(4.5);
  });

  it("lets a list page use the full width of the content area", () => {
    const sectionRules = rules.filter((rule) =>
      selectors(rule).some((selector) => selector.endsWith(".users-page > section")) && rule.style.getPropertyValue("width") !== "");
    expect(sectionRules.length).toBeGreaterThan(0);
    for (const rule of sectionRules) {
      expect(rule.style.getPropertyValue("width"), rule.selectorText).toBe("100%");
    }
  });

  describe("the vehicle table", () => {
    it("keeps each deadline on one line in the table, and lets it wrap in a card", () => {
      render(
        <>
          <div className="deadlines"><span className="expiry-date" data-testid="row" /></div>
          <dd><span className="expiry-date" data-testid="card" /></dd>
        </>,
      );
      expect(cascaded(screen.getByTestId("row"), "flex-wrap", false)).toBe("nowrap");
      expect(cascaded(screen.getByTestId("card"), "flex-wrap", false)).toBe("wrap");
    });

    it("keeps an empty value on one line in a deadline and in the status cell, and lets it wrap in a card", () => {
      render(
        <>
          <table className="data-table">
            <tbody>
              <tr>
                <td className="vehicle-status"><span className="empty-value" data-testid="status">Nepoznat status</span></td>
                <td>
                  <div className="deadlines">
                    <span className="expiry-date"><span className="empty-value" data-testid="deadline">nije uneto</span></span>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
          <dd><span className="expiry-date"><span className="empty-value" data-testid="card">nije uneto</span></span></dd>
        </>,
      );
      expect(cascaded(screen.getByTestId("deadline"), "white-space", false)).toBe("nowrap");
      expect(cascaded(screen.getByTestId("status"), "white-space", false)).toBe("nowrap");
      expect(cascaded(screen.getByTestId("card"), "white-space", false)).not.toBe("nowrap");
    });

    it("lets only a marked heading wrap, and keeps the plate on one line", () => {
      render(
        <table className="data-table">
          <thead>
            <tr>
              <th className="data-table__wrapping-heading">Registarska oznaka</th>
              <th>Marka i model</th>
              <th className="data-table__number data-table__wrapping-heading">Normativ potrošnje</th>
            </tr>
          </thead>
          <tbody><tr><td className="vehicle-plate">BG 253-KL</td><td /><td /></tr></tbody>
        </table>,
      );
      expect(cascaded(screen.getByText("Registarska oznaka"), "white-space", false)).toBe("normal");
      expect(cascaded(screen.getByText("Marka i model"), "white-space", false)).toBe("nowrap");
      expect(cascaded(screen.getByText("Normativ potrošnje"), "white-space", false)).toBe("normal");
      expect(cascaded(screen.getByText("BG 253-KL"), "white-space", false)).toBe("nowrap");
    });
  });

  describe("table cells", () => {
    // 8 px at the sides, so every list fits a 1280 px window; the vertical padding is unchanged
    // (docs/DESIGN.md, "Table cell padding").
    it("have 8 px horizontal padding and the unchanged vertical padding in the headings and the rows", () => {
      render(
        <table className="data-table">
          <thead><tr><th>Naslov</th></tr></thead>
          <tbody><tr><td>Vrednost</td></tr></tbody>
        </table>,
      );
      for (const cell of [screen.getByText("Naslov"), screen.getByText("Vrednost")]) {
        expect(cascaded(cell, "padding-left", false), cell.textContent ?? "").toBe("8px");
        expect(cascaded(cell, "padding-right", false), cell.textContent ?? "").toBe("8px");
      }
      // jsdom does not expand `padding-block` into its longhands, so the heading's is read as written.
      expect(cascaded(screen.getByText("Naslov"), "padding-block", false)).toBe("10px");
      expect(cascaded(screen.getByText("Vrednost"), "padding-top", false)).toBe("12px");
      expect(cascaded(screen.getByText("Vrednost"), "padding-bottom", false)).toBe("12px");
    });
  });

  describe("row and card action buttons", () => {
    it("makes them 30 px high with 13 px text on one line, and keeps a row's buttons on one line", async () => {
      render(
        <>
          <table className="data-table">
            <tbody>
              <tr>
                <td className="data-table__actions" data-testid="cell">
                  <button type="button" className="secondary">Izmeni</button>
                  <RuleBlockedButton className="secondary" blockedReason="Razlog." reasonId="reason" onClick={() => undefined}>
                    Blokirano
                  </RuleBlockedButton>
                  <MoreActionsMenu menuId="row-menu" items={[{ label: "Promeni ulogu", blockedReason: null, onSelect: () => undefined }]} />
                </td>
              </tr>
            </tbody>
          </table>
          <CardList
            items={[{ id: "a" }]}
            getKey={(item) => item.id}
            renderCard={() => ({ heading: "Marko Marković", actions: <button type="button" className="secondary">Kartica</button> })}
          />
        </>,
      );
      await userEvent.click(screen.getByRole("button", { name: "Još" }));
      const buttons = [
        screen.getByRole("button", { name: "Izmeni" }),
        screen.getByRole("button", { name: "Blokirano" }),
        screen.getByRole("button", { name: "Još" }),
        screen.getByRole("button", { name: "Kartica" }),
      ];
      for (const button of buttons) {
        expect(cascaded(button, "height", false), button.textContent ?? "").toBe("30px");
        expect(cascaded(button, "padding", false), button.textContent ?? "").toBe("0px 10px");
        expect(cascaded(button, "font-size", false), button.textContent ?? "").toBe("13px");
        expect(cascaded(button, "white-space", false), button.textContent ?? "").toBe("nowrap");
      }
      expect(cascaded(screen.getByTestId("cell"), "white-space", false)).toBe("nowrap");
      // The open menu's items sit next to its button but keep their own size.
      expect(cascaded(screen.getByRole("menuitem", { name: "Promeni ulogu" }), "height", false)).not.toBe("30px");
    });
  });

  it("lines up a table row's buttons by their top edges, with the same vertical margins", () => {
    // jsdom has no layout, so this checks the rules that decide the position.
    render(
      <table className="data-table">
        <tbody>
          <tr>
            <td className="data-table__actions">
              <RuleBlockedButton className="secondary" blockedReason={null} reasonId="reason" onClick={() => undefined}>
                Izmeni
              </RuleBlockedButton>
              <MoreActionsMenu menuId="row-menu" items={[{ label: "Promeni ulogu", blockedReason: null, onSelect: () => undefined }]} />
              <button type="button" className="secondary">Deaktiviraj</button>
            </td>
          </tr>
        </tbody>
      </table>,
    );
    const aligned = [
      screen.getByRole("button", { name: "Izmeni" }).parentElement!,
      screen.getByRole("button", { name: "Još" }).parentElement!,
      screen.getByRole("button", { name: "Deaktiviraj" }),
    ];
    for (const element of aligned) {
      expect(cascaded(element, "vertical-align", false), element.textContent ?? "").toBe("top");
      expect(cascaded(element, "margin-top", false), element.textContent ?? "").toBe("3px");
      expect(cascaded(element, "margin-bottom", false), element.textContent ?? "").toBe("3px");
    }
  });

  describe("card actions on touch screens and with a mouse", () => {
    async function openCardMenu() {
      render(
        <CardList
          items={[{ id: "a" }]}
          getKey={(item) => item.id}
          renderCard={() => ({
            heading: "Marko Marković",
            actions: (
              <>
                <button type="button" className="secondary">Izmeni</button>
                <MoreActionsMenu menuId="card-menu" items={[{ label: "Promeni ulogu", blockedReason: null, onSelect: () => undefined }]} />
              </>
            ),
          })}
        />,
      );
      await userEvent.click(screen.getByRole("button", { name: "Još" }));
      return {
        button: screen.getByRole("button", { name: "Izmeni" }),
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

    it("adds no minimum height to a card's action buttons with a mouse only", async () => {
      const { button, more, item } = await openCardMenu();

      expect(minHeight(button, false)).toBe("");
      expect(minHeight(more, false)).toBe("");
      expect(minHeight(item, false)).toBe("34px");
    });
  });
});
