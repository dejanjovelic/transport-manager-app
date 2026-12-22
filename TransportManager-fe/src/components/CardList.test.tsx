import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { CardList } from "./CardList";

type Item = { id: string; name: string; note: string };

const items: Item[] = [
  { id: "a", name: "Prvi zapis", note: "Napomena A" },
  { id: "b", name: "Drugi zapis", note: "Napomena B" },
];

function renderCards(options: { leading?: boolean } = {}) {
  return render(
    <CardList
      items={items}
      getKey={(item) => item.id}
      renderCard={(item) => ({
        leading: options.leading ? <span aria-hidden="true" data-testid={`leading-${item.id}`}>PZ</span> : undefined,
        heading: item.name,
        subheading: <span>{`pod-${item.id}`}</span>,
        trailing: <span>{`stanje-${item.id}`}</span>,
        middle: <p>{item.note}</p>,
        actions: <button type="button">{`Radnja ${item.id}`}</button>,
        className: item.id === "b" ? "extra-class" : undefined,
      })}
    />,
  );
}

describe("CardList", () => {
  it("renders one list item per record inside one list", () => {
    renderCards();

    const list = screen.getByRole("list");
    expect(within(list).getAllByRole("listitem")).toHaveLength(2);
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("makes the record's name the card heading, before everything else in the card", () => {
    renderCards();

    const [first, second] = screen.getAllByRole("listitem");
    expect(within(first).getByRole("heading", { level: 2 })).toHaveTextContent("Prvi zapis");
    expect(within(second).getByRole("heading", { level: 2 })).toHaveTextContent("Drugi zapis");
    const heading = within(first).getByRole("heading");
    for (const later of [within(first).getByText("Napomena A"), within(first).getByRole("button")]) {
      expect(heading.compareDocumentPosition(later) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    }
  });

  it("puts a part right after the heading on its line, outside the heading element", () => {
    render(
      <CardList
        items={items}
        getKey={(item) => item.id}
        renderCard={(item) => ({ heading: item.name, headingAfter: <button type="button">{`Ikona ${item.id}`}</button> })}
      />,
    );

    const heading = screen.getByRole("heading", { name: "Prvi zapis" });
    const button = screen.getByRole("button", { name: "Ikona a" });
    expect(heading).not.toContainElement(button);
    expect(heading.nextElementSibling).toBe(button);
    expect(heading.parentElement).toHaveClass("record-card__heading-line");
  });

  it("leaves out the bottom area of a card without actions", () => {
    render(<CardList items={[1]} getKey={String} renderCard={(item) => ({ heading: `Zapis ${item}` })} />);

    expect(screen.getByRole("heading", { name: "Zapis 1" })).toBeInTheDocument();
    expect(document.querySelector(".record-card__actions")).toBeNull();
  });

  it("puts the heading, sub-line, and trailing part in the top area, the fields in the middle, and the actions at the bottom", () => {
    renderCards({ leading: true });

    const card = screen.getAllByRole("listitem")[0];
    const top = card.querySelector(".record-card__top")!;
    const middle = card.querySelector(".record-card__middle")!;
    const bottom = card.querySelector(".record-card__actions")!;
    expect(Array.from(card.children)).toEqual([top, middle, bottom]);
    expect(within(top as HTMLElement).getByTestId("leading-a")).toBeInTheDocument();
    expect(within(top as HTMLElement).getByRole("heading")).toHaveTextContent("Prvi zapis");
    expect(within(top as HTMLElement).getByText("pod-a")).toBeInTheDocument();
    expect(within(top as HTMLElement).getByText("stanje-a")).toBeInTheDocument();
    expect(within(middle as HTMLElement).getByText("Napomena A")).toBeInTheDocument();
    expect(within(bottom as HTMLElement).getByRole("button", { name: "Radnja a" })).toBeInTheDocument();
    expect(card).toHaveClass("record-card--with-leading");
  });

  it("adds the record's own class and marks cards without a leading part", () => {
    renderCards();

    const [first, second] = screen.getAllByRole("listitem");
    expect(second).toHaveClass("record-card", "extra-class");
    expect(first).not.toHaveClass("extra-class");
    expect(first).not.toHaveClass("record-card--with-leading");
  });
});
