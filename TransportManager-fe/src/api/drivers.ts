import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type DriverList = components["schemas"]["DriverListDto"];
export type Driver = components["schemas"]["DriverDto"];
export type DriverListParams = NonNullable<paths["/api/drivers"]["get"]["parameters"]["query"]>;
export type DriverStatusFilter = components["schemas"]["DriverStatusFilter"];
export type DriverAssignmentFilter = components["schemas"]["DriverAssignmentFilter"];
export type DriverSort = components["schemas"]["DriverSort"];
export type CreateDriverRequest = components["schemas"]["CreateDriverRequestDto"];
export type UpdateDriverRequest = components["schemas"]["UpdateDriverRequestDto"];
export type DeactivateDriverRequest = components["schemas"]["DeactivateDriverRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of driver server state; `all` prefixes every driver query, `list` every page. */
export const driverQueryKeys = {
  all: ["drivers"] as const,
  list: ["drivers", "list"] as const,
  /** The driver picker of one vehicle. */
  assignable: (vehicleId: number) => ["drivers", "assignable", vehicleId] as const,
  /** Every driver picker: prefixes `assignable` and `unassigned`. */
  pickers: ["drivers", "assignable"] as const,
  /** The driver picker of the `Novo vozilo` panel: drivers without a vehicle. */
  unassigned: ["drivers", "assignable", "unassigned"] as const,
};

/** Reads one page (from 1) of the driver list with the given filters, search, and sort. */
export async function getDrivers(params: DriverListParams): Promise<DriverList> {
  const response = await api.get<DriverList>("/drivers", { params });
  return response.data;
}

/**
 * Reads the drivers a driver picker offers, sorted by last name, first name, and identifier: every
 * driver without a vehicle, plus the vehicle's own driver when `vehicleId` is given (`Dodeli
 * vozača`). Without it (`Novo vozilo`), only the drivers without a vehicle.
 */
export async function getAssignableDrivers(vehicleId?: number): Promise<Driver[]> {
  const response = await api.get<Driver[]>("/drivers/assignable", { params: { vehicleId } });
  return response.data;
}

/** Reads one driver with its current version. */
export async function getDriver(id: number): Promise<Driver> {
  const response = await api.get<Driver>(`/drivers/${id}`);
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

/**
 * Saves a driver's names, phone, and note when `version` is still current, and returns the driver
 * with its new version (the same version after a save that changed nothing).
 */
export async function updateDriver(id: number, request: UpdateDriverRequest): Promise<Driver> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<Driver>(`/drivers/${id}`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Deactivates a driver with a required reason, without a version (the server checks the current
 * state), and returns them inactive, without a vehicle, with the stored deactivation and new version.
 */
export async function deactivateDriver(id: number, request: DeactivateDriverRequest): Promise<Driver> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Driver>(`/drivers/${id}/deactivate`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Reactivates a driver, without a body or a version (the server checks the current state), and
 * returns them active, without a vehicle or a deactivation, with the new version.
 */
export async function reactivateDriver(id: number): Promise<Driver> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Driver>(`/drivers/${id}/reactivate`, undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
