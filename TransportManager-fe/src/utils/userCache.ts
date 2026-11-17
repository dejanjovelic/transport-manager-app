import type { QueryClient } from "@tanstack/react-query";
import { getUser, userQueryKeys, type User, type UserList, type UserListItem } from "../api/users";

function toListItem(user: User): UserListItem {
  // The list rows have every field of the user except its version.
  const { concurrencyStamp: _version, ...item } = user;
  void _version;
  return item;
}

/** Replaces the account's row in every cached list page, without a refetch. */
export function replaceUserRows(queryClient: QueryClient, user: User) {
  const item = toListItem(user);
  queryClient.setQueriesData<UserList>({ queryKey: userQueryKeys.list }, (list) =>
    list && list.items.some((row) => row.id === user.id)
      ? { ...list, items: list.items.map((row) => (row.id === user.id ? item : row)) }
      : list,
  );
}

/**
 * Applies a successful deactivation without a refetch: the row is replaced in place, so it stays
 * in the current filtered view until the list is read again, and the active-account count of
 * every cached page (the count ignores the filters) no longer includes the account.
 */
export function applyDeactivation(queryClient: QueryClient, user: User) {
  applyActiveChange(queryClient, user, -1);
}

/**
 * Applies a successful reactivation the same way: the row is replaced in place, and the
 * active-account count of every cached page includes the account again, so the actions blocked
 * at the limit block at once.
 */
export function applyReactivation(queryClient: QueryClient, user: User) {
  applyActiveChange(queryClient, user, 1);
}

function applyActiveChange(queryClient: QueryClient, user: User, countChange: number) {
  replaceUserRows(queryClient, user);
  queryClient.setQueriesData<UserList>({ queryKey: userQueryKeys.list }, (list) =>
    list ? { ...list, activeAccountCount: Math.max(0, Number(list.activeAccountCount) + countChange) } : list,
  );
}

/** Reads the account fresh from the server; a cached detail is never used for its version. */
export function fetchUserFresh(queryClient: QueryClient, userId: string): Promise<User> {
  return queryClient.fetchQuery({
    queryKey: userQueryKeys.detail(userId),
    queryFn: () => getUser(userId),
    staleTime: 0,
  });
}
