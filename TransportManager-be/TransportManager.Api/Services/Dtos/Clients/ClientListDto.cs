namespace TransportManager.Api.Services.Dtos.Clients;

/// <param name="TotalCount">The number of clients in the list, on all pages.</param>
/// <param name="TotalPages">The number of pages for <paramref name="TotalCount"/>; zero when the list is empty.</param>
public sealed record ClientListDto(
    IReadOnlyList<ClientDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
