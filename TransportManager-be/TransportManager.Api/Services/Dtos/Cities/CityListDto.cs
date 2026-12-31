namespace TransportManager.Api.Services.Dtos.Cities;

/// <param name="TotalCount">The number of cities in the list, on all pages.</param>
/// <param name="TotalPages">The number of pages for <paramref name="TotalCount"/>; zero when the list is empty.</param>
public sealed record CityListDto(
    IReadOnlyList<CityDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
