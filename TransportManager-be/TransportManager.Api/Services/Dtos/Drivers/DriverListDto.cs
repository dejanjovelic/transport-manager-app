namespace TransportManager.Api.Services.Dtos.Drivers;

/// <param name="TotalCount">The number of drivers matching the list's filters.</param>
/// <param name="TotalPages">The number of pages for <paramref name="TotalCount"/>; zero when nothing matches.</param>
public sealed record DriverListDto(
    IReadOnlyList<DriverDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
