using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Controllers.ModelBinding;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

/// <summary>
/// Reads use the fallback policy: any role with a normal session. Writes other than deactivation
/// and reactivation require an operator or an administrator.
/// </summary>
[ApiController]
[Route("api/drivers")]
public sealed class DriversController(IDriverService driverService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DriverListDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DriverListDto>> GetDrivers(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "Broj stranice mora biti najmanje 1.")]
        int page = 1,
        [ModelBinder(typeof(EnumNameModelBinder))] DriverStatusFilter status = DriverStatusFilter.Active,
        [ModelBinder(typeof(EnumNameModelBinder))] DriverAssignmentFilter assignment = DriverAssignmentFilter.All,
        [FromQuery] string? search = null,
        [ModelBinder(typeof(EnumNameModelBinder))] DriverSort sort = DriverSort.LastName,
        CancellationToken cancellationToken = default) =>
        await driverService.GetDriversAsync(
            new DriverListQuery(page, status, assignment, search, sort),
            cancellationToken);

    // A read: the fallback policy lets every role with a normal session load the picker.
    [HttpGet("assignable")]
    [ProducesResponseType<List<DriverDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<List<DriverDto>>> GetAssignableDrivers(
        [FromQuery] int? vehicleId,
        CancellationToken cancellationToken) =>
        await driverService.GetAssignableDriversAsync(vehicleId, cancellationToken);

    // Only whole numbers match, so any other identifier is an unknown /api path (an empty 404).
    [HttpGet("{id:int}")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DriverDto>> GetDriver(int id, CancellationToken cancellationToken) =>
        await driverService.GetDriverAsync(id, cancellationToken);

    [HttpPost]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<DriverDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DriverDto>> CreateDriver(
        CreateDriverRequestDto request,
        CancellationToken cancellationToken)
    {
        var created = await driverService.CreateDriverAsync(User, request, cancellationToken);
        return CreatedAtAction(nameof(GetDriver), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DriverDto>> UpdateDriver(
        int id,
        UpdateDriverRequestDto request,
        CancellationToken cancellationToken) =>
        await driverService.UpdateDriverAsync(User, id, request, cancellationToken);

    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = AuthenticationPolicies.Administrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DriverDto>> DeactivateDriver(
        int id,
        DeactivateDriverRequestDto request,
        CancellationToken cancellationToken) =>
        await driverService.DeactivateDriverAsync(User, id, request, cancellationToken);

    [HttpPost("{id:int}/reactivate")]
    [Authorize(Policy = AuthenticationPolicies.Administrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DriverDto>> ReactivateDriver(int id, CancellationToken cancellationToken) =>
        await driverService.ReactivateDriverAsync(User, id, cancellationToken);
}
