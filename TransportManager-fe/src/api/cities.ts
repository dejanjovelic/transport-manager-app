import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type CityList = components["schemas"]["CityListDto"];
export type City = components["schemas"]["CityDto"];
export type CityListParams = NonNullable<paths["/api/cities"]["get"]["parameters"]["query"]>;
export type CreateCityRequest = components["schemas"]["CreateCityRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of city server state; `all` prefixes every city query, `list` every page. */
export const cityQueryKeys = {
  all: ["cities"] as const,
  list: ["cities", "list"] as const,
};

/** Reads one page (from 1) of the active cities. */
export async function getCities(params: CityListParams): Promise<CityList> {
  const response = await api.get<CityList>("/cities", { params });
  return response.data;
}

/** Creates an active city and returns it with its identifier and version. */
export async function createCity(request: CreateCityRequest): Promise<City> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<City>("/cities", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
