namespace TransportManager.Api.Services.Dtos.Vehicles;

/// <param name="TotalCount">The number of vehicles matching the list's filters.</param>
/// <param name="TotalPages">The number of pages for <paramref name="TotalCount"/>; zero when nothing matches.</param>
public sealed record VehicleListDto(
    IReadOnlyList<VehicleDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
