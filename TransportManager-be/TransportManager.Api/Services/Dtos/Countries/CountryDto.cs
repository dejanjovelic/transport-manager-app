namespace TransportManager.Api.Services.Dtos.Countries;

/// <summary>A country, as a choice on the city form and as the country of a city.</summary>
/// <param name="Code">The stable two-letter code, for example <c>RS</c>.</param>
public sealed record CountryDto(int Id, string Name, string Code);
