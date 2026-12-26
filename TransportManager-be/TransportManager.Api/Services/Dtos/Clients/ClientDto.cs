namespace TransportManager.Api.Services.Dtos.Clients;

/// <summary>One client, as a list row and as a single record.</summary>
/// <param name="Version">The optimistic-concurrency version that versioned writes send back.</param>
public sealed record ClientDto(
    int Id,
    string Name,
    string TaxNumber,
    string City,
    bool IsActive,
    int Version);
