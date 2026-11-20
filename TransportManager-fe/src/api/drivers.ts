import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type DriverList = components["schemas"]["DriverListDto"];
export type Driver = components["schemas"]["DriverDto"];
export type DriverListParams = NonNullable<paths["/api/drivers"]["get"]["parameters"]["query"]>;

/** Query keys of driver server state; the list key prefixes every page. */
export const driverQueryKeys = {
  list: ["drivers", "list"] as const,
};

/** Reads one page (from 1) of the driver list. */
export async function getDrivers(params: DriverListParams): Promise<DriverList> {
  const response = await api.get<DriverList>("/drivers", { params });
  return response.data;
}
