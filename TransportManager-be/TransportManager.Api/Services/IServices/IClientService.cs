using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Clients;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IClientService
{
    /// <summary>
    /// Reads one page (from 1) of the clients that match the filter and the search, sorted in the
    /// Serbian alphabet, with the name and then the identifier as the tie-breakers.
    /// </summary>
    Task<ClientListDto> GetClientsAsync(ClientListQuery query, CancellationToken cancellationToken = default);

    /// <summary>Reads one client, active or inactive; an unknown identifier is <c>CLIENT_NOT_FOUND</c>.</summary>
    Task<ClientDto> GetClientAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an active client at version 1 and its <c>ClientCreated</c> audit entry in one
    /// transaction, on behalf of the signed-in <paramref name="actor"/>. A repeated tax number is
    /// <c>CLIENT_TAX_NUMBER_TAKEN</c>, also when the name is repeated too; a repeated name alone is
    /// <c>CLIENT_NAME_TAKEN</c>. Both messages say so when the existing client is inactive.
    /// </summary>
    Task<ClientDto> CreateClientAsync(
        ClaimsPrincipal actor,
        CreateClientRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a client's name, tax number, and city and its <c>ClientUpdated</c> audit entry in one
    /// transaction, on behalf of the signed-in <paramref name="actor"/>. Checked in this order: an
    /// unknown identifier is <c>CLIENT_NOT_FOUND</c>, a stale version is <c>CLIENT_VERSION_CONFLICT</c>,
    /// an inactive client is <c>CLIENT_INACTIVE</c>, and a tax number or name of another client is
    /// refused as on create. A save that changes nothing returns the client as it is, without a new
    /// version or an audit entry.
    /// </summary>
    Task<ClientDto> UpdateClientAsync(
        ClaimsPrincipal actor,
        int id,
        UpdateClientRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deactivates a client and writes its <c>ClientDeactivated</c> audit entry in one transaction,
    /// on behalf of the signed-in administrator <paramref name="actor"/>. There is no reason and no
    /// version: an unknown identifier is <c>CLIENT_NOT_FOUND</c>, and a client that is already
    /// inactive is <c>CLIENT_ALREADY_INACTIVE</c>.
    /// </summary>
    Task<ClientDto> DeactivateClientAsync(ClaimsPrincipal actor, int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reactivates a client and writes its <c>ClientReactivated</c> audit entry, under the same rules
    /// as <see cref="DeactivateClientAsync"/>; a client that is already active is
    /// <c>CLIENT_ALREADY_ACTIVE</c>.
    /// </summary>
    Task<ClientDto> ReactivateClientAsync(ClaimsPrincipal actor, int id, CancellationToken cancellationToken = default);
}
