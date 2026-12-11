import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type DriverList = components["schemas"]["DriverListDto"];
export type Driver = components["schemas"]["DriverDto"];
export type DriverListParams = NonNullable<paths["/api/drivers"]["get"]["parameters"]["query"]>;
export type CreateDriverRequest = components["schemas"]["CreateDriverRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of driver server state; `all` prefixes every driver query, `list` every page. */
export const driverQueryKeys = {
  all: ["drivers"] as const,
  list: ["drivers", "list"] as const,
};

/** Reads one page (from 1) of the driver list. */
export async function getDrivers(params: DriverListParams): Promise<DriverList> {
  const response = await api.get<DriverList>("/drivers", { params });
  return response.data;
}

/** Creates an active driver and returns it with its identifier and version. */
export async function createDriver(request: CreateDriverRequest): Promise<Driver> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Driver>("/drivers", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
