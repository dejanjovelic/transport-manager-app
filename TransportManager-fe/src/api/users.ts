import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type UserList = components["schemas"]["UserListDto"];
export type UserListItem = components["schemas"]["UserListItemDto"];
export type UserStatusFilter = components["schemas"]["UserStatusFilter"];
export type UserRoleFilter = NonNullable<components["schemas"]["UserRoleFilter"]>;
export type UserSort = components["schemas"]["UserSort"];
export type UserListParams = NonNullable<paths["/api/users"]["get"]["parameters"]["query"]>;

/** Reads one page (from 1) of the user list with the given filters, search, and sort. */
export async function getUsers(params: UserListParams): Promise<UserList> {
  const response = await api.get<UserList>("/users", { params });
  return response.data;
}
