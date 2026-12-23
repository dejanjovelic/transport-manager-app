using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Controllers.ModelBinding;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

/// <summary>
/// Reads use the fallback policy: any role with a normal session. Writes other than deactivation
/// and reactivation require an operator or an administrator.
/// </summary>
[ApiController]
[Route("api/vehicles")]
public sealed class VehiclesController(IVehicleService vehicleService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<VehicleListDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleListDto>> GetVehicles(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "Broj stranice mora biti najmanje 1.")]
        int page = 1,
        [ModelBinder(typeof(EnumNameModelBinder))] VehicleStatusFilter status = VehicleStatusFilter.Active,
        [ModelBinder(typeof(EnumNameModelBinder))] VehicleOperationalStatusFilter? operationalStatus = null,
        [ModelBinder(typeof(BooleanNameModelBinder))] bool warningsOnly = false,
        [FromQuery] string? search = null,
        [ModelBinder(typeof(EnumNameModelBinder))] VehicleSort sort = VehicleSort.Plate,
        CancellationToken cancellationToken = default) =>
        await vehicleService.GetVehiclesAsync(
            new VehicleListQuery(page, status, operationalStatus, warningsOnly, search, sort),
            cancellationToken);

    // Only whole numbers match, so any other identifier is an unknown /api path (an empty 404).
    [HttpGet("{id:int}")]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> GetVehicle(int id, CancellationToken cancellationToken) =>
        await vehicleService.GetVehicleAsync(id, cancellationToken);

    [HttpPost]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> CreateVehicle(
        CreateVehicleRequestDto request,
        CancellationToken cancellationToken)
    {
        var created = await vehicleService.CreateVehicleAsync(User, request, cancellationToken);
        return CreatedAtAction(nameof(GetVehicle), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> UpdateVehicle(
        int id,
        UpdateVehicleRequestDto request,
        CancellationToken cancellationToken) =>
        await vehicleService.UpdateVehicleAsync(User, id, request, cancellationToken);

    [HttpPut("{id:int}/status")]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> ChangeVehicleStatus(
        int id,
        ChangeVehicleStatusRequestDto request,
        CancellationToken cancellationToken) =>
        await vehicleService.ChangeVehicleStatusAsync(User, id, request, cancellationToken);

    [HttpPut("{id:int}/driver")]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> AssignVehicleDriver(
        int id,
        AssignVehicleDriverRequestDto request,
        CancellationToken cancellationToken) =>
        await vehicleService.AssignDriverAsync(User, id, request, cancellationToken);

    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = AuthenticationPolicies.Administrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> DeactivateVehicle(
        int id,
        DeactivateVehicleRequestDto request,
        CancellationToken cancellationToken) =>
        await vehicleService.DeactivateVehicleAsync(User, id, request, cancellationToken);

    [HttpPost("{id:int}/reactivate")]
    [Authorize(Policy = AuthenticationPolicies.Administrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VehicleDto>> ReactivateVehicle(int id, CancellationToken cancellationToken) =>
        await vehicleService.ReactivateVehicleAsync(User, id, cancellationToken);
}
