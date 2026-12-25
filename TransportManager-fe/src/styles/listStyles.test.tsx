/// <reference types="vite/client" />
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeAll, describe, expect, it } from "vitest";
import { CardList } from "../components/CardList";
import { FilterBox } from "../components/FilterBox";
import { MoreActionsMenu } from "../components/MoreActionsMenu";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { SearchField } from "../components/SearchField";
import { StatusSwitch } from "../components/StatusSwitch";
import { setScreen } from "../test/screenWidth";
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

type Device = {
  /** Printing uses the base rules only, as a wide screen does. */
  layout?: "narrow" | "wide";
  /** Whether the main pointer really hovers (`hover: hover`). */
  canHover?: boolean;
  /** Whether the element is in the hover state, which a touch screen can keep after a tap. */
  hovered?: boolean;
};

/** The selector without its `:where()` parts, which add no weight. They can contain brackets. */
function withoutWhere(selector: string): string {
  const start = selector.indexOf(":where(");
  if (start === -1) {
    return selector;
  }
  let depth = 0;
  let end = start + ":where".length;
  do {
    depth += selector[end] === "(" ? 1 : selector[end] === ")" ? -1 : 0;
    end += 1;
  } while (depth > 0 && end < selector.length);
  return withoutWhere(selector.slice(0, start) + selector.slice(end));
}

/**
 * The value of `property` that the cascade gives `element`, on a narrow screen unless `device`
 * says otherwise, with or without a touch screen: among the base rules and the rules of the
 * matching media queries whose selector matches, the most specific wins, and the later one on a
 * tie.
 */
function cascaded(
  element: Element,
  property: string,
  touch: boolean,
  { layout = "narrow", canHover = false, hovered = false }: Device = {},
): string {
  const sheet = Array.from(document.styleSheets).at(-1)!;
  const applies = (rule: CSSRule): CSSStyleRule[] => {
    if (rule instanceof CSSStyleRule) {
      return [rule];
    }
    if (rule instanceof CSSMediaRule) {
      const condition = rule.conditionText;
      const narrowApplies = layout === "narrow" && condition.includes("max-width: 860px")
        && (canHover || !condition.includes("hover: hover"));
      if (narrowApplies || (touch && condition.includes("any-pointer: coarse"))) {
        return styleRules(rule.cssRules);
      }
    }
    return [];
  };
  const specificity = (selector: string): number => {
    const plain = withoutWhere(selector);
    const ids = (plain.match(/#[\w-]+/g) ?? []).length;
    // `:not()` itself adds nothing; the selector inside it counts.
  const classes = (plain.match(/\.[\w-]+|\[[^\]]+\]|:(?!:)(?!not\()[\w-]+/g) ?? []).length;
    const elements = (plain.match(/(^|[\s>+~])[a-z]+/g) ?? []).length;
    return ids * 10000 + classes * 100 + elements;
  };
  const matches = (selector: string) => {
    try {
      // jsdom never hovers, so the hover state is replaced by a condition that is always true.
      // Nor does it report keyboard focus on a button, so every focus counts as keyboard focus.
      const focusable = selector.replaceAll(":focus-visible", ":focus");
      return element.matches(hovered ? focusable.replaceAll(":hover", ":not(.never)") : focusable);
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

  describe("the narrow-screen filter box", () => {
    function renderBox() {
      setScreen("narrow");
      render(
        <FilterBox summary={[{ text: "Aktivni", counted: false }]} appliedSearch="petr" onSubmit={() => undefined}>
          <button type="submit">Pretraži</button>
        </FilterBox>,
      );
      return { title: screen.getByRole("button", { name: "Filteri (1)" }), form: document.querySelector("form")! };
    }

    it("really hides the closed form, although the filter bar sets its own display", async () => {
      const { title, form } = renderBox();
      expect(form).toHaveClass("filter-bar");
      expect(cascaded(form, "display", false)).toBe("none");
      expect(getComputedStyle(form).display).toBe("none");

      await userEvent.click(title);
      expect(cascaded(form, "display", false)).toBe("flex");
    });

    it("wraps a long line, also inside one long word, and never cuts it off", () => {
      renderBox();
      const line = document.querySelector(".filter-box__summary")!;
      expect(cascaded(line, "overflow-wrap", false)).toBe("anywhere");
      for (const element of [line, line.parentElement!]) {
        for (const property of ["white-space", "overflow", "text-overflow", "max-height", "height"]) {
          expect(cascaded(element, property, false), property).toBe("");
        }
      }
    });

    it("makes the title at least 44 px tall on touch screens and 34 px with a mouse only", () => {
      const { title } = renderBox();
      expect(minHeight(title, true)).toBe("44px");
      expect(minHeight(title, false)).toBe("");
      expect(cascaded(title, "height", false)).toBe("34px");
    });

    describe("colours", () => {
      const white = "#ffffff";
      const primary = "#2563eb";
      const primaryHover = "#1d4ed8";
      const primarySoft = "#eff6ff";
      const primaryBorder = "#bfdbfe";
      const text2 = "#334155";

      /** A colour in one form, because jsdom may give it as `rgb()`. */
      const hex = (colour: string) =>
        `#${channels(colour.replace(/^(#fff|white)$/i, white)).map((channel) => channel.toString(16).padStart(2, "0")).join("")}`;

      function renderFilters() {
        setScreen("narrow");
        render(
          <FilterBox summary={[{ text: "Aktivni", counted: false }]} appliedSearch="" onSubmit={() => undefined}>
            <span className="filter-bar__label" id="status-label">Status</span>
            <StatusSwitch value="active" labelId="status-label" onChange={() => undefined} />
            <select aria-label="Vozilo" />
            <label className="filter-bar__checkbox-label"><input type="checkbox" />Samo sa upozorenjem</label>
            <SearchField id="search" placeholder="" registration={{ name: "search", onChange: async () => undefined, onBlur: async () => undefined, ref: () => undefined }} />
          </FilterBox>,
        );
        const find = (selector: string) => document.querySelector<HTMLElement>(selector)!;
        return {
          title: find(".filter-box__title"),
          box: find(".filter-box"),
          line: find(".filter-box__summary"),
          form: find("form"),
          label: find(".filter-bar__label"),
          statusSwitch: find(".status-switch"),
          selected: find('.status-switch__option[aria-pressed="true"]'),
          unselected: find('.status-switch__option[aria-pressed="false"]'),
          select: find("select"),
          checkbox: find('input[type="checkbox"]'),
          search: find("#search"),
          submit: find('button[type="submit"]'),
        };
      }

      it("gives the closed and the open box one pale blue background, with the border only at its bottom", async () => {
        const { title, box, form } = renderFilters();
        const bottomBorder = (element: Element) => cascaded(element, "border-bottom-width", false);
        const borderColour = (element: Element) => hex(cascaded(element, "border-bottom-color", false));
        expect(hex(cascaded(box, "background", false))).toBe(primarySoft);
        expect(bottomBorder(box)).toBe("1px");
        expect(borderColour(box)).toBe(primaryBorder);

        await userEvent.click(title);
        for (const part of [box, form]) {
          expect(hex(cascaded(part, "background", false))).toBe(primarySoft);
        }
        expect(parseFloat(bottomBorder(box))).toBe(0);
        expect(bottomBorder(form)).toBe("1px");
        expect(borderColour(form)).toBe(primaryBorder);
      });

      it("uses the decided text and control colours, with at least 4.5:1 contrast", () => {
        const { title, line, label, statusSwitch, selected, unselected, select, search } = renderFilters();
        const texts: [Element, string, string][] = [
          [title, primaryHover, primarySoft],
          [line, text2, primarySoft],
          [label, text2, primarySoft],
          [unselected, text2, white],
          [selected, white, primary],
        ];
        for (const [element, colour, background] of texts) {
          expect(hex(cascaded(element, "color", false)), element.className).toBe(colour);
          expect(contrast(colour, background), element.className).toBeGreaterThanOrEqual(4.5);
        }
        expect(hex(cascaded(selected, "background", false))).toBe(primary);
        for (const control of [statusSwitch, select, search]) {
          expect(hex(cascaded(control, "background", false)), control.className).toBe(white);
        }
        expect(hex(cascaded(statusSwitch, "border-top-color", false))).toBe(primaryBorder);
      });

      it("shows the blue hover only where the device really has hover, and no hover colour after a tap", () => {
        const { title, unselected, selected, submit } = renderFilters();
        for (const element of [title, unselected, submit]) {
          const name = element.textContent ?? "";
          for (const property of ["background", "color"]) {
            const normal = cascaded(element, property, true);
            expect(normal, name).not.toBe("");
            expect(cascaded(element, property, true, { hovered: true }), `${name} ${property}`).toBe(normal);
          }
          const hover = { canHover: true, hovered: true };
          expect(hex(cascaded(element, "background", false, hover)), name).toBe(primaryBorder);
          expect(contrast(hex(cascaded(element, "color", false, hover)), primaryBorder), name).toBeGreaterThanOrEqual(4.5);
        }
        expect(hex(cascaded(selected, "background", false, { canHover: true, hovered: true }))).toBe(primary);
      });

      it("shows a solid blue focus ring on the fields, the checkbox, and the title", () => {
        const { title, select, search, checkbox } = renderFilters();
        for (const field of [select, search]) {
          // The form is closed, but jsdom still lets a script focus its fields.
          field.focus();
          expect(cascaded(field, "box-shadow", false), field.id).toMatch(/^0 0 0 2px (#2563eb|rgb\(37, 99, 235\))$/);
        }
        for (const element of [title, checkbox]) {
          element.focus();
          expect(cascaded(element, "outline", false), element.className).toMatch(/2px solid (#2563eb|rgb\(37, 99, 235\))/);
          expect(cascaded(element, "outline-offset", false), element.className).toBe("2px");
        }
        expect(contrast(primary, primarySoft)).toBeGreaterThanOrEqual(3);
      });

      it("keeps the current colours of the filter bar on a wide screen and in print", () => {
        const { form, label, statusSwitch, selected, unselected, submit, search } = renderFilters();
        const wide = (element: Element, property: string, hovered = false) =>
          cascaded(element, property, false, { layout: "wide", canHover: true, hovered });
        expect(wide(form, "background")).toBe("");
        expect(hex(wide(form, "border-bottom-color"))).toBe("#e2e8f0");
        expect(hex(wide(label, "color"))).toBe("#64748b");
        expect(hex(wide(statusSwitch, "background"))).toBe("#f1f5f9");
        expect(wide(statusSwitch, "padding")).toBe("3px");
        expect(wide(statusSwitch, "border")).toBe("");
        expect(hex(wide(unselected, "color"))).toBe("#64748b");
        expect(hex(wide(unselected, "color", true))).toBe("#0f172a");
        expect(wide(unselected, "background", true)).toBe("transparent");
        expect(hex(wide(selected, "color"))).toBe("#0f172a");
        expect(hex(wide(selected, "background"))).toBe(white);
        expect(hex(wide(submit, "background", true))).toBe("#f1f5f9");
        search.focus();
        expect(wide(search, "box-shadow")).toMatch(/0 0 0 3px/);

        // Every new colour is under a `screen` query, so printing, also from a narrow window, has none.
        const media = Array.from(Array.from(document.styleSheets).at(-1)!.cssRules)
          .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule)
          .filter((rule) => styleRules(rule.cssRules).some((inner) =>
            inner.selectorText.includes(".filter-b") && inner.style.getPropertyValue("background") !== ""));
        expect(media.length).toBeGreaterThan(0);
        for (const rule of media) {
          expect(rule.conditionText).toMatch(/^screen and \(max-width: 860px\)/);
        }
      });
    });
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
