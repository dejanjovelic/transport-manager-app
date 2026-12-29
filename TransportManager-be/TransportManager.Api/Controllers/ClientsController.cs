using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Controllers.ModelBinding;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Clients;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

/// <summary>
/// Reads use the fallback policy: any role with a normal session. Creating and editing a client
/// require an operator or an administrator; deactivating and reactivating require an administrator.
/// </summary>
[ApiController]
[Route("api/clients")]
public sealed class ClientsController(IClientService clientService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ClientListDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ClientListDto>> GetClients(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "Broj stranice mora biti najmanje 1.")]
        int page = 1,
        [ModelBinder(typeof(EnumNameModelBinder))] ClientStatusFilter status = ClientStatusFilter.Active,
        [FromQuery] string? search = null,
        [ModelBinder(typeof(EnumNameModelBinder))] ClientSort sort = ClientSort.Name,
        CancellationToken cancellationToken = default) =>
        await clientService.GetClientsAsync(new ClientListQuery(page, status, search, sort), cancellationToken);

    // Only whole numbers match, so any other identifier is an unknown /api path (an empty 404).
    [HttpGet("{id:int}")]
    [ProducesResponseType<ClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ClientDto>> GetClient(int id, CancellationToken cancellationToken) =>
        await clientService.GetClientAsync(id, cancellationToken);

    // A 400 is a ValidationProblemDetails for a field error, or an ApiErrorDto for a taken name or
    // tax number.
    [HttpPost]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<ClientDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ClientDto>> CreateClient(
        CreateClientRequestDto request,
        CancellationToken cancellationToken)
    {
        var created = await clientService.CreateClientAsync(User, request, cancellationToken);
        return CreatedAtAction(nameof(GetClient), new { id = created.Id }, created);
    }

    // A 400 has the same two shapes as on create.
    [HttpPut("{id:int}")]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<ClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ClientDto>> UpdateClient(
        int id,
        UpdateClientRequestDto request,
        CancellationToken cancellationToken) =>
        await clientService.UpdateClientAsync(User, id, request, cancellationToken);

    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = AuthenticationPolicies.Administrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<ClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ClientDto>> DeactivateClient(int id, CancellationToken cancellationToken) =>
        await clientService.DeactivateClientAsync(User, id, cancellationToken);

    [HttpPost("{id:int}/reactivate")]
    [Authorize(Policy = AuthenticationPolicies.Administrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<ClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ClientDto>> ReactivateClient(int id, CancellationToken cancellationToken) =>
        await clientService.ReactivateClientAsync(User, id, cancellationToken);
}
