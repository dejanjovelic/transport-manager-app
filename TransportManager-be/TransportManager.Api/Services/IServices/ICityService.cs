using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Cities;

namespace TransportManager.Api.Services.IServices;

public interface ICityService
{
    /// <summary>
    /// Reads one page (from 1) of the active cities, sorted by name in the Serbian alphabet, with the
    /// identifier as the tie-breaker.
    /// </summary>
    Task<CityListDto> GetCitiesAsync(int page, CancellationToken cancellationToken = default);

    /// <summary>Reads one city, active or inactive; an unknown identifier is <c>CITY_NOT_FOUND</c>.</summary>
    Task<CityDto> GetCityAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an active city at version 1 and its <c>CityCreated</c> audit entry in one transaction,
    /// on behalf of the signed-in <paramref name="actor"/>. An unknown country is
    /// <c>COUNTRY_NOT_FOUND</c>; a city that repeats the country, the postal code, and the name of an
    /// existing one is <c>CITY_TAKEN</c>.
    /// </summary>
    Task<CityDto> CreateCityAsync(
        ClaimsPrincipal actor,
        CreateCityRequestDto request,
        CancellationToken cancellationToken = default);
}
