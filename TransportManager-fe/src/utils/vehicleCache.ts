import type { QueryClient } from "@tanstack/react-query";
import { vehicleQueryKeys, type Vehicle, type VehicleList } from "../api/vehicles";

/**
 * Replaces the vehicle's row in every cached list page, without a refetch, so the row stays in the
 * current view until the list is read again.
 */
export function replaceVehicleRows(queryClient: QueryClient, vehicle: Vehicle) {
  queryClient.setQueriesData<VehicleList>({ queryKey: vehicleQueryKeys.list }, (list) =>
    list && list.items.some((row) => row.id === vehicle.id)
      ? { ...list, items: list.items.map((row) => (row.id === vehicle.id ? vehicle : row)) }
      : list,
  );
}
