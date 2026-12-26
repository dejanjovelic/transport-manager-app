import type { components, paths } from "./generated/api-schema";
import { api } from "./api";

export type ClientList = components["schemas"]["ClientListDto"];
export type Client = components["schemas"]["ClientDto"];
export type ClientListParams = NonNullable<paths["/api/clients"]["get"]["parameters"]["query"]>;
export type CreateClientRequest = components["schemas"]["CreateClientRequestDto"];
type AntiforgeryToken = components["schemas"]["AntiforgeryTokenDto"];

/** Query keys of client server state; `all` prefixes every client query, `list` every page. */
export const clientQueryKeys = {
  all: ["clients"] as const,
  list: ["clients", "list"] as const,
};

/** Reads one page (from 1) of the active clients, sorted by name. */
export async function getClients(params: ClientListParams): Promise<ClientList> {
  const response = await api.get<ClientList>("/clients", { params });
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
