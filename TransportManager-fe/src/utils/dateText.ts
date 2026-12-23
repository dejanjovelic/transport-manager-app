import { format } from "date-fns/format";

/** The single message for any text that is not a valid date (docs/DESIGN.md, "Date field"). */
export const invalidDateMessage = "Datum nije ispravan. Unesite ga na primer kao 20.12.2026.";
/** The empty field's placeholder, which is also its screen-reader description. */
export const dateFieldHint = "npr. 20.12.2026.";

// Day and month with one or two digits and a four-digit year, separated by `.`, `,`, or `-`,
// with an optional final `.` or `,`. A two-digit year and `/` are not accepted.
const dateTextPattern = /^(\d{1,2})[.,-](\d{1,2})[.,-](\d{4})[.,]?$/;

/**
 * The calendar date a field's text names, read only by the Serbian rules and never by the
 * browser's own date parsing: `null` for an empty field, `undefined` for text that is not a
 * date (including a day that does not exist, such as `31.02.2027`, and year `0000`). The result
 * is local midnight of that day.
 */
export function parseDateText(text: string): Date | null | undefined {
  const trimmed = text.trim();
  if (trimmed === "") {
    return null;
  }
  const match = dateTextPattern.exec(trimmed);
  if (!match) {
    return undefined;
  }
  const [day, month, year] = [Number(match[1]), Number(match[2]), Number(match[3])];
  // The API's date type starts at year 1.
  if (year < 1) {
    return undefined;
  }
  const date = new Date(year, month - 1, day);
  // `Date` rolls an impossible day over into the next month; such a date is not the one typed.
  // The year is set again because `new Date` reads years 0–99 as 1900–1999.
  date.setFullYear(year);
  return date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day
    ? date
    : undefined;
}

/** A date in the field's normal form, `05.03.2027.`. */
export const formatDateText = (date: Date) => format(date, "dd.MM.yyyy.");

/** The field's text as the API's `yyyy-MM-dd`; `null` for an empty or invalid field. */
export function dateTextToIso(text: string): string | null {
  const date = parseDateText(text);
  return date ? format(date, "yyyy-MM-dd") : null;
}

/** The API's `yyyy-MM-dd` as the field shows it (`2026-12-20` as `20.12.2026.`); empty for none. */
export function isoToDateText(iso: string | null): string {
  if (!iso) {
    return "";
  }
  const [year, month, day] = iso.split("-");
  return `${day}.${month}.${year}.`;
}
