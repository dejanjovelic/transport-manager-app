import type { components } from "./generated/api-schema";
import { api } from "./api";

export type Country = components["schemas"]["CountryDto"];

/** Query key of the country list; it changes only with a new version of the application. */
export const countriesQueryKey = ["countries"] as const;

/** Reads every country, in Serbian alphabetical order. */
export async function getCountries(): Promise<Country[]> {
  const response = await api.get<Country[]>("/countries");
  return response.data;
}
