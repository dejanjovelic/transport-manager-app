namespace TransportManager.Api.Services.Dtos.Drivers;

/// <summary>One driver, as a list row and as a single record.</summary>
/// <param name="Deactivation">The stored deactivation; null for an active driver.</param>
/// <param name="Version">The optimistic-concurrency version that versioned writes send back.</param>
public sealed record DriverDto(
    int Id,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? Note,
    bool IsActive,
    DeactivationDto? Deactivation,
    int Version);
