import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

/**
 * The user-list table row of an account: the one row that contains an element whose whole text
 * is the username, so `marko` matches neither `marko2` nor the name `Marko Marković`. With
 * `hidden`, rows the page has made inaccessible (for example under an open dialog) count too.
 */
export function getUserRow(username: string, options: { hidden?: boolean } = {}): HTMLElement {
  const rows = screen
    .getAllByRole("row", { hidden: options.hidden ?? false })
    .filter((row) => within(row).queryAllByText(username, { exact: true }).length > 0);
  if (rows.length !== 1) {
    throw new Error(`Expected exactly one row for the username "${username}", found ${rows.length}.`);
  }
  return rows[0];
}

/** Waits until `getUserRow` finds the row. */
export function findUserRow(username: string, options: { hidden?: boolean } = {}): Promise<HTMLElement> {
  return waitFor(() => getUserRow(username, options));
}

/**
 * Opens the row's `Još` menu and returns the item with the accessible name `name`. The menu
 * stays inside the row in the DOM, so the item is found within it.
 */
export async function openRowMenuItem(
  row: HTMLElement,
  name: string,
  user: { click: (element: Element) => Promise<void> } = userEvent,
): Promise<HTMLElement> {
  await user.click(within(row).getByRole("button", { name: "Još" }));
  return within(within(row).getByRole("menu")).getByRole("menuitem", { name });
}

/** Opens the row's `Još` menu and chooses the item `name`. */
export async function chooseRowMenuItem(
  row: HTMLElement,
  name: string,
  user: { click: (element: Element) => Promise<void> } = userEvent,
): Promise<void> {
  await user.click(await openRowMenuItem(row, name, user));
}

/**
 * The narrow-layout card of an account: the one list item that contains an element whose whole
 * text is the username. The row helpers above (`openRowMenuItem`, `chooseRowMenuItem`) work on a
 * card too.
 */
export function getUserCard(username: string, options: { hidden?: boolean } = {}): HTMLElement {
  const cards = screen
    .getAllByRole("listitem", { hidden: options.hidden ?? false })
    .filter((card) => card.classList.contains("record-card"))
    .filter((card) => within(card).queryAllByText(username, { exact: true }).length > 0);
  if (cards.length !== 1) {
    throw new Error(`Expected exactly one card for the username "${username}", found ${cards.length}.`);
  }
  return cards[0];
}

/** Waits until `getUserCard` finds the card. */
export function findUserCard(username: string, options: { hidden?: boolean } = {}): Promise<HTMLElement> {
  return waitFor(() => getUserCard(username, options));
}
