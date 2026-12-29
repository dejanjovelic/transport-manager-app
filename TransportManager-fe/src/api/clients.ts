import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type ClientList = components["schemas"]["ClientListDto"];
export type Client = components["schemas"]["ClientDto"];
export type ClientListParams = NonNullable<paths["/api/clients"]["get"]["parameters"]["query"]>;
export type ClientStatusFilter = components["schemas"]["ClientStatusFilter"];
export type ClientSort = components["schemas"]["ClientSort"];
export type CreateClientRequest = components["schemas"]["CreateClientRequestDto"];
export type UpdateClientRequest = components["schemas"]["UpdateClientRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of client server state; `all` prefixes every client query, `list` every page. */
export const clientQueryKeys = {
  all: ["clients"] as const,
  list: ["clients", "list"] as const,
};

/** Reads one page (from 1) of the client list with the given filter, search, and sort. */
export async function getClients(params: ClientListParams): Promise<ClientList> {
  const response = await api.get<ClientList>("/clients", { params });
  return response.data;
}

/** Reads one client with its current version. */
export async function getClient(id: number): Promise<Client> {
  const response = await api.get<Client>(`/clients/${id}`);
  return response.data;
}

/** Creates an active client and returns it with its identifier and version. */
export async function createClient(request: CreateClientRequest): Promise<Client> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Client>("/clients", request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Saves a client's name, city, and tax number when `version` is still current, and returns the
 * client with its new version (the same version after a save that changed nothing).
 */
export async function updateClient(id: number, request: UpdateClientRequest): Promise<Client> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.put<Client>(`/clients/${id}`, request, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Deactivates a client, without a body or a version (the server checks the current state), and
 * returns it inactive, with its new version.
 */
export async function deactivateClient(id: number): Promise<Client> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Client>(`/clients/${id}/deactivate`, undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}

/**
 * Reactivates a client, without a body or a version (the server checks the current state), and
 * returns it active, with its new version.
 */
export async function reactivateClient(id: number): Promise<Client> {
  const antiforgery = await api.get<AntiforgeryToken>("/auth/antiforgery");
  const response = await api.post<Client>(`/clients/${id}/reactivate`, undefined, {
    headers: {
      "X-CSRF-TOKEN": antiforgery.data.requestToken,
    },
  });
  return response.data;
}
