import type { StatusPillColour } from "../components/StatusPill";

/** Serbian labels of the vehicle operational status codes. */
export const vehicleStatusLabels: Record<string, string> = {
  AVAILABLE: "Slobodno",
  IN_SERVICE: "Na servisu",
  ON_TRIP: "Na turi",
};

/** The pill colour of each operational status code. */
const vehicleStatusColours: Record<string, StatusPillColour> = {
  AVAILABLE: "green",
  IN_SERVICE: "grey",
  ON_TRIP: "blue",
};

/** The label and pill colour of an operational status, or `null` for a code the frontend does not know. */
export function vehicleStatusDisplay(code: string): { label: string; colour: StatusPillColour } | null {
  return Object.hasOwn(vehicleStatusLabels, code)
    ? { label: vehicleStatusLabels[code], colour: vehicleStatusColours[code] }
    : null;
}

const wholeNumber = new Intl.NumberFormat("sr-Latn-RS", { maximumFractionDigits: 0 });
const oneDecimal = new Intl.NumberFormat("sr-Latn-RS", { maximumFractionDigits: 1 });

/** A calendar date `yyyy-MM-dd` as `20.12.2026.`; built from the text, so no time zone can shift the day. */
export function formatCalendarDate(date: string): string {
  const [year, month, day] = date.split("-");
  return `${day}.${month}.${year}.`;
}

/**
 * A UTC instant (ISO 8601, for example `2026-11-15T13:30:00Z`) as the calendar date it falls on in
 * `timeZone`, `15.11.2026.`; without `timeZone`, in the browser's time zone, so an instant just
 * before UTC midnight can be the next day locally (docs/DESIGN.md, `deactivatedAt`).
 */
export function formatInstantAsLocalDate(instant: string, timeZone?: string): string {
  const parts = new Intl.DateTimeFormat("sr-Latn-RS", {
    timeZone,
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
  }).formatToParts(new Date(instant));
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find((candidate) => candidate.type === type)?.value ?? "";
  return `${part("day")}.${part("month")}.${part("year")}.`;
}

/** The number of the estimated mileage, `125.000`; the page adds the unit `km` and the `procena` label. */
export function formatMileage(kilometers: number | string): string {
  return wholeNumber.format(Number(kilometers));
}

/** The number of the consumption norm, `32,5` (`30` for a whole number); the page adds the unit `l/100 km`. */
export function formatConsumptionNorm(norm: number | string): string {
  return oneDecimal.format(Number(norm));
}
