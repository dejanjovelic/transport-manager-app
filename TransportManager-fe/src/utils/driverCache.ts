import type { QueryClient } from "@tanstack/react-query";
import { driverQueryKeys, type Driver, type DriverList } from "../api/drivers";

/**
 * Replaces the driver's row in every cached list page, without a refetch, so the row stays in the
 * current view until the list is read again.
 */
export function replaceDriverRows(queryClient: QueryClient, driver: Driver) {
  queryClient.setQueriesData<DriverList>({ queryKey: driverQueryKeys.list }, (list) =>
    list && list.items.some((row) => row.id === driver.id)
      ? { ...list, items: list.items.map((row) => (row.id === driver.id ? driver : row)) }
      : list,
  );
}
