using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Countries;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Controllers;

/// <summary>Read only, with the fallback policy: any role with a normal session.</summary>
[ApiController]
[Route("api/countries")]
public sealed class CountriesController(ICountryService countryService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<CountryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<List<CountryDto>>> GetCountries(CancellationToken cancellationToken) =>
        await countryService.GetCountriesAsync(cancellationToken);
}
