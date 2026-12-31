import type { FieldPath } from "react-hook-form";

/** The editable fields of a city; the country is the identifier as the select holds it. */
export type CityForm = {
  name: string;
  postalCode: string;
  countryId: string;
};

export const cityFieldNames: FieldPath<CityForm>[] = ["name", "postalCode", "countryId"];

export const emptyCityForm: CityForm = { name: "", postalCode: "", countryId: "" };

/** The country a new city starts with: Serbia, found by its stable code. */
export const defaultCountryCode = "RS";

// The server's messages and limits (docs/DESIGN.md, "Client and city pages"); the server stays
// the authority.
export const cityNameMessage = "Naziv je obavezan i može imati najviše 100 karaktera.";
export const postalCodeMessage =
  "Poštanski broj je obavezan, može imati najviše 12 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znak - i mora imati bar jednu cifru.";
export const cityCountryMessage = "Izaberite državu.";
export const cityNameMaxLength = 100;

/**
 * The server's postal code rule on the trimmed value: at most 12 characters, only the Latin letters
 * A–Z in any letter case, the digits 0–9, spaces, and `-`, with at least one digit.
 */
export function isValidPostalCode(value: string): boolean {
  const postalCode = value.trim();
  return /^[A-Za-z0-9 -]{1,12}$/.test(postalCode) && /[0-9]/.test(postalCode);
}
