/** The `active` / `inactive` / `all` status filter shared by the lists. */
export type StatusFilterValue = "active" | "inactive" | "all";

/** The button texts of each value of the status switch. */
export type StatusSwitchLabels = Record<StatusFilterValue, string>;

/** The masculine form, used by the user and driver lists. */
export const defaultStatusSwitchLabels: StatusSwitchLabels = { active: "Aktivni", inactive: "Neaktivni", all: "Svi" };
