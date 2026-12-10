import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { ButtonLabel } from "./ButtonLabel";

function renderButton(showAlternative: boolean) {
  return render(
    <button type="button">
      <ButtonLabel label="Sačuvaj" alternative="Čuvanje…" showAlternative={showAlternative} />
    </button>,
  );
}

describe("ButtonLabel", () => {
  it("keeps both texts in the button and names it only by the usual label", () => {
    renderButton(false);

    const button = screen.getByRole("button");
    expect(button).toHaveAccessibleName("Sačuvaj");
    expect(button.querySelectorAll(".button-label__text")).toHaveLength(2);
    expect(screen.getByText("Čuvanje…")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText("Sačuvaj")).not.toHaveAttribute("aria-hidden");
  });

  it("names the button only by the alternative while it is shown", () => {
    renderButton(true);

    expect(screen.getByRole("button")).toHaveAccessibleName("Čuvanje…");
    expect(screen.getByText("Sačuvaj")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText("Čuvanje…")).not.toHaveAttribute("aria-hidden");
  });
});
