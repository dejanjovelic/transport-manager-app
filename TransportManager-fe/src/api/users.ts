import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type UserList = components["schemas"]["UserListDto"];
export type UserListItem = components["schemas"]["UserListItemDto"];
export type UserStatusFilter = components["schemas"]["UserStatusFilter"];
export type UserRoleFilter = NonNullable<components["schemas"]["UserRoleFilter"]>;
export type UserSort = components["schemas"]["UserSort"];
export type UserListParams = NonNullable<paths["/api/users"]["get"]["parameters"]["query"]>;
export type User = components["schemas"]["UserDto"];
export type CreateUserRequest = components["schemas"]["CreateUserRequestDto"];
export type CreateUserResponse = components["schemas"]["CreateUserResponseDto"];
/** `{ user, temporaryPassword }`: the shape of every response that issues a temporary password. */
export type UserWithTemporaryPassword = CreateUserResponse;
export type UpdateUserProfileRequest = components["schemas"]["UpdateUserProfileRequestDto"];
export type ChangeUserRoleRequest = components["schemas"]["ChangeUserRoleRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of user-management server state; the list key prefixes every page and filter. */
export const userQueryKeys = {
  list: ["users", "list"] as const,
  detail: (id: string) => ["users", "detail", id] as const,
};

/** Reads one page (from 1) of the user list with the given filters, search, and sort. */
export async function getUsers(params: UserListParams): Promise<UserList> {
  const response = await api.get<UserList>("/users", { params });
  return response.data;
}

/**
 * Creates an account. The response carries the server-generated temporary password exactly
 * once; callers must keep it out of every cache and storage.
 */
export async function createUser(request: CreateUserRequest): Promise<CreateUserResponse> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<CreateUserResponse>("/users", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/** Reads one account, including the version token that a profile or role save sends back. */
export async function getUser(id: string): Promise<User> {
  const response = await api.get<User>(`/users/${encodeURIComponent(id)}`);
  return response.data;
}

/** Saves an account's profile; the request carries the version the client last read. */
export async function updateUserProfile(id: string, request: UpdateUserProfileRequest): Promise<User> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<User>(`/users/${encodeURIComponent(id)}/profile`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Deactivates an account; there is no body and no version. A deactivation ends every session of
 * that user.
 */
export async function deactivateUser(id: string): Promise<User> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<User>(`/users/${encodeURIComponent(id)}/deactivate`, undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Reactivates a deactivated account; there is no body and no version. The response carries a new
 * server-generated temporary password exactly once; callers must keep it out of every cache and
 * storage.
 */
export async function reactivateUser(id: string): Promise<UserWithTemporaryPassword> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<UserWithTemporaryPassword>(
    `/users/${encodeURIComponent(id)}/reactivate`,
    undefined,
    {
      headers: {
        "X-CSRF-TOKEN": antiforgery.data.requestToken,
      },
    },
  );
  return response.data;
}

/**
 * Replaces the account's roles with exactly the requested one; the request carries the version
 * the client last read. A change ends every session of that user.
 */
export async function changeUserRole(id: string, request: ChangeUserRoleRequest): Promise<User> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<User>(`/users/${encodeURIComponent(id)}/role`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

export async function resetUserPassword(id: string): Promise<UserWithTemporaryPassword> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<UserWithTemporaryPassword>(
    `/users/${encodeURIComponent(id)}/password-reset`,
    undefined,
    {
      headers: {
        "X-CSRF-TOKEN": antiforgery.data.requestToken,
      },
    },
  );
  return response.data;
}

/**
 * Ends the account's running lockout; there is no body and no version. The password and the
 * sessions stay unchanged, and an account that is not locked is returned unchanged.
 */
export async function unlockUser(id: string): Promise<User> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<User>(`/users/${encodeURIComponent(id)}/unlock`, undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
