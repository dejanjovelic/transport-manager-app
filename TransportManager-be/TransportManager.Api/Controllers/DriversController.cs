using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Controllers;

/// <summary>Reads use the fallback policy: any role with a normal session.</summary>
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
        CancellationToken cancellationToken = default) =>
        await driverService.GetDriversAsync(page, cancellationToken);
}
