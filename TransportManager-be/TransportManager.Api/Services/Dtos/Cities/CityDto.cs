using TransportManager.Api.Services.Dtos.Countries;

namespace TransportManager.Api.Services.Dtos.Cities;

/// <summary>One city, as a list row and as a single record.</summary>
/// <param name="Version">The optimistic-concurrency version that versioned writes send back.</param>
public sealed record CityDto(
    int Id,
    string Name,
    string PostalCode,
    CountryDto Country,
    bool IsActive,
    int Version);
