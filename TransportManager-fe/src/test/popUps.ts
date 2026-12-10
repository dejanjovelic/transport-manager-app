import { screen } from "@testing-library/react";
import { expect } from "vitest";

/** The success pop-ups' live region; the only `status` region on a private page. */
export const popUpRegion = () => screen.getByRole("status");

/** The texts of the visible pop-ups, top first. */
export const popUpTexts = () =>
  Array.from(popUpRegion().querySelectorAll(".pop-up__text"), (text) => text.textContent);

export function expectNoPopUp() {
  expect(popUpTexts()).toEqual([]);
}
