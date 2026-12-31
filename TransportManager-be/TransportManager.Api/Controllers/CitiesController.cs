using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Cities;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

/// <summary>
/// Reads use the fallback policy: any role with a normal session. Creating a city requires an
/// operator or an administrator.
/// </summary>
[ApiController]
[Route("api/cities")]
public sealed class CitiesController(ICityService cityService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<CityListDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CityListDto>> GetCities(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "Broj stranice mora biti najmanje 1.")]
        int page = 1,
        CancellationToken cancellationToken = default) =>
        await cityService.GetCitiesAsync(page, cancellationToken);

    // Only whole numbers match, so any other identifier is an unknown /api path (an empty 404).
    [HttpGet("{id:int}")]
    [ProducesResponseType<CityDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CityDto>> GetCity(int id, CancellationToken cancellationToken) =>
        await cityService.GetCityAsync(id, cancellationToken);

    // A 400 is a ValidationProblemDetails for a field error, or an ApiErrorDto for a repeated city.
    // A 404 is an unknown country.
    [HttpPost]
    [Authorize(Policy = AuthenticationPolicies.OperatorOrAdministrator)]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<CityDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CityDto>> CreateCity(
        CreateCityRequestDto request,
        CancellationToken cancellationToken)
    {
        var created = await cityService.CreateCityAsync(User, request, cancellationToken);
        return CreatedAtAction(nameof(GetCity), new { id = created.Id }, created);
    }
}
