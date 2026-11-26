import { waitFor } from "@testing-library/react";

/** The `Aktivni nalozi` card of the user list, or null while it is not shown. */
export function activeAccountsCard(): HTMLElement | null {
  return document.querySelector<HTMLElement>(".stat-card");
}

/** The card's count as shown, for example `4 / 6`, or null while the card is not shown. */
export function shownActiveAccountCount(): string | null {
  return activeAccountsCard()?.querySelector(".stat-card__value")?.textContent ?? null;
}

/** Waits until the card shows `{count} / 6`, which means the user list has loaded. */
export function findActiveAccountCount(count: number, options: { timeout?: number } = {}): Promise<void> {
  return waitFor(
    () => {
      if (shownActiveAccountCount() !== `${count} / 6`) {
        throw new Error(`Expected the active-accounts card to show "${count} / 6", found "${shownActiveAccountCount()}".`);
      }
    },
    { timeout: options.timeout },
  );
}
