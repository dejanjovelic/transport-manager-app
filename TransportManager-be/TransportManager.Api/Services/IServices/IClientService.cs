using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Clients;

namespace TransportManager.Api.Services.IServices;

public interface IClientService
{
    /// <summary>
    /// Reads one page (from 1) of the active clients, sorted by name in the Serbian alphabet, with
    /// the identifier as the tie-breaker.
    /// </summary>
    Task<ClientListDto> GetClientsAsync(int page, CancellationToken cancellationToken = default);

    /// <summary>Reads one client, active or inactive; an unknown identifier is <c>CLIENT_NOT_FOUND</c>.</summary>
    Task<ClientDto> GetClientAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an active client at version 1 and its <c>ClientCreated</c> audit entry in one
    /// transaction, on behalf of the signed-in <paramref name="actor"/>. A repeated tax number is
    /// <c>CLIENT_TAX_NUMBER_TAKEN</c>, also when the name is repeated too; a repeated name alone is
    /// <c>CLIENT_NAME_TAKEN</c>.
    /// </summary>
    Task<ClientDto> CreateClientAsync(
        ClaimsPrincipal actor,
        CreateClientRequestDto request,
        CancellationToken cancellationToken = default);
}
