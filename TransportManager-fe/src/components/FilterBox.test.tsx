import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { filterBoxLine, filterBoxTitle } from "../test/filterBox";
import { setScreen, setScreenWidth } from "../test/screenWidth";
import { FilterBox, type FilterSummaryPart } from "./FilterBox";

function renderBox(options: { summary?: FilterSummaryPart[]; appliedSearch?: string } = {}) {
  const onSubmit = vi.fn();
  render(
    <>
      <FilterBox
        summary={options.summary ?? [{ text: "Aktivni", counted: false }]}
        appliedSearch={options.appliedSearch ?? ""}
        onSubmit={onSubmit}
      >
        <input aria-label="Pretraga" />
      </FilterBox>
      <button type="button">Posle filtera</button>
    </>,
  );
  return { onSubmit };
}

describe("FilterBox", () => {
  it.each(["{Enter}", " "])("opens and closes with the key %j, keeps focus on the title, and submits nothing", async (key) => {
    setScreen("narrow");
    const { onSubmit } = renderBox();
    const user = userEvent.setup();

    await user.tab();
    expect(filterBoxTitle()).toHaveFocus();
    await user.keyboard(key);
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "true");
    expect(filterBoxTitle()).toHaveAttribute("aria-controls", screen.getByRole("search").id);
    expect(filterBoxTitle()).toHaveFocus();

    await user.keyboard(key);
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("search")).not.toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("lets Tab reach the filters only while it is open", async () => {
    setScreen("narrow");
    renderBox();
    const user = userEvent.setup();

    await user.tab();
    await user.tab();
    expect(screen.getByRole("button", { name: "Posle filtera" })).toHaveFocus();

    await user.click(filterBoxTitle());
    await user.tab();
    expect(screen.getByLabelText("Pretraga")).toHaveFocus();
  });

  it("counts only the counted parts and the applied search, and shows them all in order", () => {
    setScreen("narrow");
    renderBox({
      summary: [
        { text: "Svi", counted: true },
        { text: "Nije brojano", counted: false },
        { text: "Operater", counted: true },
      ],
      appliedSearch: "petr",
    });

    expect(filterBoxTitle().textContent).toBe("Filteri (3)");
    expect(filterBoxLine().textContent).toBe("Svi · Nije brojano · Operater · „petr“");
  });

  it("is a box at 860 px and always open filters at 861 px, and remembers that it was open", async () => {
    setScreenWidth(860);
    renderBox();
    expect(screen.queryByRole("search")).not.toBeInTheDocument();

    setScreenWidth(861);
    expect(document.querySelector(".filter-box")).toBeNull();
    expect(screen.getByRole("search")).toBeVisible();

    setScreenWidth(860);
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(filterBoxTitle());
    setScreenWidth(861);
    setScreenWidth(860);
    expect(filterBoxTitle()).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("search")).toBeVisible();
  });
});
