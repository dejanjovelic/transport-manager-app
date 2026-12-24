import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { Dialog } from "./Dialog";
import { RuleBlockedButton } from "./RuleBlockedButton";

const firstReason = "Prvi razlog.";
const secondReason = "Drugi razlog.";

function renderButtons(options: { firstDisabled?: boolean } = {}) {
  const firstAction = vi.fn();
  const secondAction = vi.fn();
  render(
    <div>
      <RuleBlockedButton blockedReason={firstReason} reasonId="first-reason" disabled={options.firstDisabled} onClick={firstAction}>
        Prvo
      </RuleBlockedButton>
      <RuleBlockedButton blockedReason={secondReason} reasonId="second-reason" onClick={secondAction}>
        Drugo
      </RuleBlockedButton>
      <button type="button">Slobodno</button>
      <p>Prazno mesto</p>
    </div>,
  );
  return {
    firstAction,
    secondAction,
    first: screen.getByRole("button", { name: "Prvo" }),
    second: screen.getByRole("button", { name: "Drugo" }),
  };
}

/** The bubble element the button points to; it stays in the DOM while closed. */
function bubbleOf(button: HTMLElement) {
  return document.getElementById(button.getAttribute("aria-describedby")!)!;
}

/** A tap with a finger, as on a phone: pointer type `touch`, not the default mouse click. */
async function tap(target: Element) {
  await userEvent.pointer({ keys: "[TouchA]", target });
}

describe("RuleBlockedButton reason bubble", () => {
  it("keeps the reason text in the DOM while closed, linked through aria-describedby", () => {
    const { first } = renderButtons();

    expect(first).toHaveAttribute("aria-disabled", "true");
    expect(first).not.toBeDisabled();
    expect(first).toHaveAccessibleDescription(firstReason);
    expect(bubbleOf(first)).toHaveAttribute("role", "tooltip");
    expect(bubbleOf(first)).toHaveTextContent(firstReason);
    expect(bubbleOf(first)).not.toBeVisible();
  });

  it("opens on a tap, closes on a second tap, and never runs the action", async () => {
    const { first, firstAction } = renderButtons();

    await tap(first);
    expect(bubbleOf(first)).toBeVisible();

    await tap(first);
    expect(bubbleOf(first)).not.toBeVisible();
    expect(firstAction).not.toHaveBeenCalled();
  });

  it("opens and closes on a pen tap like a finger tap", () => {
    const { first, firstAction } = renderButtons();
    // user-event cannot simulate a pen, so the press and the click are sent directly.
    const penTap = () => {
      fireEvent.pointerDown(first, { pointerType: "pen" });
      fireEvent.click(first, { detail: 1 });
    };

    penTap();
    expect(bubbleOf(first)).toBeVisible();

    penTap();
    expect(bubbleOf(first)).not.toBeVisible();
    expect(firstAction).not.toHaveBeenCalled();
  });

  it("toggles on a click with no press before it, as some screen readers send", () => {
    const { first, firstAction } = renderButtons();

    fireEvent.click(first, { detail: 1 });
    expect(bubbleOf(first)).toBeVisible();

    fireEvent.click(first, { detail: 1 });
    expect(bubbleOf(first)).not.toBeVisible();
    expect(firstAction).not.toHaveBeenCalled();
  });

  it("stays open when the tap first focuses the button and then clicks it (Android)", async () => {
    const { first } = renderButtons();

    // When the finger lifts, the browser focuses the button (not as keyboard focus) and then
    // clicks it. The focus does not open the bubble, so the click does not close it again.
    await tap(first);

    expect(first).toHaveFocus();
    expect(first.matches(":focus-visible")).toBe(false);
    expect(bubbleOf(first)).toBeVisible();
  });

  it("keeps only one bubble open: opening a second closes the first", async () => {
    const { first, second } = renderButtons();

    await tap(first);
    await tap(second);

    expect(bubbleOf(first)).not.toBeVisible();
    expect(bubbleOf(second)).toBeVisible();

    // Hovering another button with the mouse also takes over.
    await userEvent.hover(first);
    expect(bubbleOf(first)).toBeVisible();
    expect(bubbleOf(second)).not.toBeVisible();
  });

  it("closes on a tap elsewhere", async () => {
    const { first } = renderButtons();

    await tap(first);
    await tap(screen.getByText("Prazno mesto"));
    expect(bubbleOf(first)).not.toBeVisible();

    // As on iOS, where a tap does not move focus: the press elsewhere alone closes it.
    await tap(first);
    fireEvent.pointerDown(screen.getByText("Prazno mesto"));
    expect(first).toHaveFocus();
    expect(bubbleOf(first)).not.toBeVisible();
  });

  it("closes on Escape", async () => {
    const { first } = renderButtons();

    await tap(first);
    await userEvent.keyboard("{Escape}");

    expect(bubbleOf(first)).not.toBeVisible();
    expect(first).toHaveFocus();
  });

  it("closes when focus leaves the button", async () => {
    const { second } = renderButtons();

    await tap(second);
    await userEvent.tab();

    // Focus goes to an ordinary button, which opens no bubble of its own.
    expect(screen.getByRole("button", { name: "Slobodno" })).toHaveFocus();
    expect(bubbleOf(second)).not.toBeVisible();
  });

  it("opens on keyboard focus; Enter and Space keep it open; Escape closes it until focus moves away", async () => {
    const { first, second, secondAction } = renderButtons();
    first.focus();
    await userEvent.tab();
    expect(second).toHaveFocus();
    expect(bubbleOf(second)).toBeVisible();

    await userEvent.keyboard("{Enter}");
    expect(bubbleOf(second)).toBeVisible();
    await userEvent.keyboard(" ");
    expect(bubbleOf(second)).toBeVisible();
    await userEvent.keyboard("{Enter}");
    expect(bubbleOf(second)).toBeVisible();
    expect(secondAction).not.toHaveBeenCalled();

    await userEvent.keyboard("{Escape}");
    expect(second).toHaveFocus();
    expect(bubbleOf(second)).not.toBeVisible();

    await userEvent.tab({ shift: true });
    await userEvent.tab();
    expect(second).toHaveFocus();
    expect(bubbleOf(second)).toBeVisible();
  });

  it("opens on mouse hover, stays while the pointer moves onto it, and closes after the pointer leaves", async () => {
    const { first } = renderButtons();

    await userEvent.hover(first);
    expect(bubbleOf(first)).toBeVisible();

    await userEvent.unhover(first);
    await userEvent.hover(bubbleOf(first));
    await new Promise((resolve) => setTimeout(resolve, 200));
    expect(bubbleOf(first)).toBeVisible();

    await userEvent.unhover(bubbleOf(first));
    await waitFor(() => expect(bubbleOf(first)).not.toBeVisible());
  });

  it("changes nothing on a mouse click: the bubble stays while hovered and closes after the pointer leaves", async () => {
    const { first, firstAction } = renderButtons();

    await userEvent.click(first);
    expect(bubbleOf(first)).toBeVisible();
    await userEvent.click(first);
    expect(bubbleOf(first)).toBeVisible();

    await userEvent.unhover(first);
    await waitFor(() => expect(bubbleOf(first)).not.toBeVisible());
    expect(firstAction).not.toHaveBeenCalled();
  });

  it("closes a bubble reopened by hover when the pointer leaves, after a click and another bubble's hover", async () => {
    const { first, second } = renderButtons();

    await userEvent.click(first);
    await userEvent.unhover(first);
    await userEvent.hover(second);
    await userEvent.unhover(second);
    await waitFor(() => expect(bubbleOf(second)).not.toBeVisible());

    await userEvent.hover(first);
    expect(bubbleOf(first)).toBeVisible();
    await userEvent.unhover(first);
    await waitFor(() => expect(bubbleOf(first)).not.toBeVisible());
  });

  it("forgets a tap that kept it open once another bubble replaced it, so a later hover does not keep it", async () => {
    const { first, second } = renderButtons();

    // A touch laptop: a tap on the first, then the mouse over the second takes over.
    await tap(first);
    await userEvent.hover(second);
    expect(bubbleOf(first)).not.toBeVisible();
    await userEvent.unhover(second);
    await waitFor(() => expect(bubbleOf(second)).not.toBeVisible());

    await userEvent.hover(first);
    expect(bubbleOf(first)).toBeVisible();
    await userEvent.unhover(first);
    await waitFor(() => expect(bubbleOf(first)).not.toBeVisible());
  });

  it("closes on a scroll that moves the button and on a window resize, not on a scroll that leaves it in place", async () => {
    const { first } = renderButtons();
    let left = 400;
    vi.spyOn(first, "getBoundingClientRect").mockImplementation(() => new DOMRect(left, 300, 80, 32));

    await tap(first);
    fireEvent.scroll(document);
    expect(bubbleOf(first)).toBeVisible();

    left = 350;
    fireEvent.scroll(screen.getByText("Prazno mesto").parentElement!);
    expect(bubbleOf(first)).not.toBeVisible();

    await tap(first);
    expect(bubbleOf(first)).toBeVisible();
    act(() => {
      window.dispatchEvent(new Event("resize"));
    });
    expect(bubbleOf(first)).not.toBeVisible();
  });

  it("is placed against the window on the side where it fits", async () => {
    const { first } = renderButtons();
    // A button at the left edge: no room on its preferred (start) side, so it opens at the end.
    vi.spyOn(first, "getBoundingClientRect").mockReturnValue(new DOMRect(8, 300, 80, 32));
    vi.spyOn(bubbleOf(first), "getBoundingClientRect").mockReturnValue(new DOMRect(0, 0, 200, 40));

    await tap(first);

    expect(bubbleOf(first)).toHaveAttribute("data-side", "end");
    expect(bubbleOf(first)).toHaveStyle({ left: "98px", top: "296px" });
  });

  it("has no bubble while the button waits for the server (disabled)", async () => {
    const { first } = renderButtons({ firstDisabled: true });

    expect(first).toBeDisabled();
    expect(first).not.toHaveAttribute("aria-disabled");
    expect(first).not.toHaveAttribute("aria-describedby");
    expect(document.getElementById("first-reason")).toBeNull();
    await userEvent.hover(first);
    expect(screen.queryByRole("tooltip")).toBeNull();
  });
});

// Safari does not focus a pressed button: a bare click event, without the focus a press gives in
// other browsers.
describe("RuleBlockedButton focus on a click that does not focus it, as in Safari", () => {
  function DialogOpener() {
    const [open, setOpen] = useState(false);
    return (
      <>
        <RuleBlockedButton blockedReason={null} reasonId="reason" onClick={() => setOpen(true)}>
          Izmeni
        </RuleBlockedButton>
        {open && (
          <Dialog title="Izmena">
            <button type="button" onClick={() => setOpen(false)}>Otkaži</button>
          </Dialog>
        )}
      </>
    );
  }

  it("has focus by the time an allowed action runs", () => {
    let focused: Element | null = null;
    render(
      <RuleBlockedButton blockedReason={null} reasonId="reason" onClick={() => (focused = document.activeElement)}>
        Izmeni
      </RuleBlockedButton>,
    );
    const button = screen.getByRole("button", { name: "Izmeni" });

    fireEvent.click(button);

    expect(focused).toBe(button);
  });

  it("gets focus back when the dialog it opened closes", async () => {
    render(<DialogOpener />);
    const button = screen.getByRole("button", { name: "Izmeni" });

    fireEvent.click(button);
    await userEvent.click(screen.getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(button).toHaveFocus();
  });

  it("does not take focus or run the action while blocked", () => {
    const { first, firstAction } = renderButtons();

    fireEvent.click(first, { detail: 1 });

    expect(bubbleOf(first)).toBeVisible();
    expect(first).not.toHaveFocus();
    expect(firstAction).not.toHaveBeenCalled();
  });
});
