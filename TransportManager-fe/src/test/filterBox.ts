import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

/** The title of the narrow-screen filter box, for example `Filteri` or `Filteri (2)`. */
export function filterBoxTitle(): HTMLElement {
  return screen.getByRole("button", { name: /^Filteri( \(\d+\))?$/ });
}

/** The line under the title that shows what limits the list. */
export function filterBoxLine(): HTMLElement {
  return document.querySelector<HTMLElement>(".filter-box__summary")!;
}

/** Opens the closed filter box of a narrow screen, so its controls can be used. */
export async function openFilterBox(user: Pick<typeof userEvent, "click"> = userEvent) {
  await user.click(filterBoxTitle());
}
