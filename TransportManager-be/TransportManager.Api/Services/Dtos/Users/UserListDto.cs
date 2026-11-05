namespace TransportManager.Api.Services.Dtos.Users;

/// <param name="TotalCount">The number of accounts matching the list's filters.</param>
/// <param name="TotalPages">The number of pages for <paramref name="TotalCount"/>; zero when nothing matches.</param>
/// <param name="ActiveAccountCount">Every account with <c>IsActive = true</c>, independent of the filters.</param>
public sealed record UserListDto(
    IReadOnlyList<UserListItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    int ActiveAccountCount);
