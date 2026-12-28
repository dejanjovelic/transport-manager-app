import type { QueryClient } from "@tanstack/react-query";
import { clientQueryKeys, type Client, type ClientList } from "../api/clients";

/**
 * Replaces the client's row in every cached list page, without a refetch, so the row stays in the
 * current view until the list is read again.
 */
export function replaceClientRows(queryClient: QueryClient, client: Client) {
  queryClient.setQueriesData<ClientList>({ queryKey: clientQueryKeys.list }, (list) =>
    list && list.items.some((row) => row.id === client.id)
      ? { ...list, items: list.items.map((row) => (row.id === client.id ? client : row)) }
      : list,
  );
}
