import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type VehicleList = components["schemas"]["VehicleListDto"];
export type Vehicle = components["schemas"]["VehicleDto"];
export type ExpiryWarning = components["schemas"]["ExpiryWarning"];
export type VehicleListParams = NonNullable<paths["/api/vehicles"]["get"]["parameters"]["query"]>;
export type VehicleStatusFilter = components["schemas"]["VehicleStatusFilter"];
export type VehicleOperationalStatusFilter = NonNullable<components["schemas"]["VehicleOperationalStatusFilter"]>;
export type VehicleSort = components["schemas"]["VehicleSort"];
export type CreateVehicleRequest = components["schemas"]["CreateVehicleRequestDto"];
export type UpdateVehicleRequest = components["schemas"]["UpdateVehicleRequestDto"];
export type ChangeVehicleStatusRequest = components["schemas"]["ChangeVehicleStatusRequestDto"];
export type AssignVehicleDriverRequest = components["schemas"]["AssignVehicleDriverRequestDto"];
export type DeactivateVehicleRequest = components["schemas"]["DeactivateVehicleRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of vehicle server state; `all` prefixes every vehicle query, `list` every page. */
export const vehicleQueryKeys = {
  all: ["vehicles"] as const,
  list: ["vehicles", "list"] as const,
};

/** Reads one page (from 1) of the vehicle list with the given filters, search, and sort. */
export async function getVehicles(params: VehicleListParams): Promise<VehicleList> {
  const response = await api.get<VehicleList>("/vehicles", { params });
  return response.data;
}

/** Reads one vehicle with its current version. */
export async function getVehicle(id: number): Promise<Vehicle> {
  const response = await api.get<Vehicle>(`/vehicles/${id}`);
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

/**
 * Saves a vehicle's plate, make, model, starting mileage, dates, and consumption norm when
 * `version` is still current, and returns the vehicle with its new version (the same version
 * after a save that changed nothing).
 */
export async function updateVehicle(id: number, request: UpdateVehicleRequest): Promise<Vehicle> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<Vehicle>(`/vehicles/${id}`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Sets a vehicle's operational status when `version` is still current, and returns the vehicle with
 * its new version (the same version when the status was already the chosen one).
 */
export async function changeVehicleStatus(id: number, request: ChangeVehicleStatusRequest): Promise<Vehicle> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<Vehicle>(`/vehicles/${id}/status`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Assigns a driver to a vehicle, or removes its driver with `driverId: null`, when `version` is still
 * current, and returns the vehicle (with the same version when the choice equals its current driver).
 */
export async function assignVehicleDriver(id: number, request: AssignVehicleDriverRequest): Promise<Vehicle> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<Vehicle>(`/vehicles/${id}/driver`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Deactivates a vehicle with a required reason, without a version (the server checks the current
 * state), and returns it inactive, without a driver, with its stored deactivation and new version.
 */
export async function deactivateVehicle(id: number, request: DeactivateVehicleRequest): Promise<Vehicle> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Vehicle>(`/vehicles/${id}/deactivate`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Reactivates a vehicle, without a body or a version (the server checks the current state), and
 * returns it active, AVAILABLE, without a driver or a deactivation, with its new version.
 */
export async function reactivateVehicle(id: number): Promise<Vehicle> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Vehicle>(`/vehicles/${id}/reactivate`, undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
