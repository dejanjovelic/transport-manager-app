import { screen, waitFor, within } from "@testing-library/react";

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
