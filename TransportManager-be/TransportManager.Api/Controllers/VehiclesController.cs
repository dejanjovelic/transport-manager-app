using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Controllers;

/// <summary>Reads use the fallback policy: any role with a normal session.</summary>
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
        CancellationToken cancellationToken = default) =>
        await vehicleService.GetVehiclesAsync(page, cancellationToken);
}
