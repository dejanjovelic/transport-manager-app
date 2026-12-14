import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type VehicleList = components["schemas"]["VehicleListDto"];
export type Vehicle = components["schemas"]["VehicleDto"];
export type ExpiryWarning = components["schemas"]["ExpiryWarning"];
export type VehicleListParams = NonNullable<paths["/api/vehicles"]["get"]["parameters"]["query"]>;
export type CreateVehicleRequest = components["schemas"]["CreateVehicleRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of vehicle server state; `all` prefixes every vehicle query, `list` every page. */
export const vehicleQueryKeys = {
  all: ["vehicles"] as const,
  list: ["vehicles", "list"] as const,
};

/** Reads one page (from 1) of the vehicle list. */
export async function getVehicles(params: VehicleListParams): Promise<VehicleList> {
  const response = await api.get<VehicleList>("/vehicles", { params });
  return response.data;
}

/** Creates an active vehicle with the status AVAILABLE and returns it with its normalized plate. */
export async function createVehicle(request: CreateVehicleRequest): Promise<Vehicle> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Vehicle>("/vehicles", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
