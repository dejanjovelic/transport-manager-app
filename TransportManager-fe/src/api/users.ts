import type { components } from "./generated/api-schema";
import { api } from "./api";

export type UserList = components["schemas"]["UserListDto"];
export type UserListItem = components["schemas"]["UserListItemDto"];

/** Reads one page (from 1) of the default user list: active accounts, sorted by last name. */
export async function getUsers(page: number): Promise<UserList> {
  const response = await api.get<UserList>("/users", { params: { page } });
  return response.data;
}
