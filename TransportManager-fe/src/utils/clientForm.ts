import type { FieldPath } from "react-hook-form";

/** The editable fields of a client. */
export type ClientForm = {
  name: string;
  city: string;
  taxNumber: string;
};

export const clientFieldNames: FieldPath<ClientForm>[] = ["name", "city", "taxNumber"];

export const emptyClientForm: ClientForm = { name: "", city: "", taxNumber: "" };

// The server's messages and limits (docs/DESIGN.md, "Client and city pages"); the server stays
// the authority.
export const clientNameMessage = "Naziv je obavezan i može imati najviše 200 karaktera.";
export const clientCityMessage = "Grad je obavezan i može imati najviše 100 karaktera.";
export const taxNumberMessage =
  "PIB je obavezan, mora imati od 2 do 30 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znakove - . / i mora imati bar jednu cifru.";
export const clientNameMaxLength = 200;
export const clientCityMaxLength = 100;

/**
 * The server's tax number rule on the trimmed value: 2 to 30 characters, only the Latin letters
 * A–Z in any letter case, the digits 0–9, spaces, `-`, `.`, and `/`, with at least one digit.
 */
export function isValidTaxNumber(value: string): boolean {
  const taxNumber = value.trim();
  return /^[A-Za-z0-9 ./-]{2,30}$/.test(taxNumber) && /[0-9]/.test(taxNumber);
}
