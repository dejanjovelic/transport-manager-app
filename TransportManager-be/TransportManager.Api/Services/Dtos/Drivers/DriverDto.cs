namespace TransportManager.Api.Services.Dtos.Drivers;

/// <summary>One driver, as a list row and as a single record.</summary>
/// <param name="CurrentVehicle">The vehicle the driver is currently assigned to; null when none.</param>
/// <param name="Deactivation">The stored deactivation; null for an active driver.</param>
/// <param name="Version">The optimistic-concurrency version that versioned writes send back.</param>
public sealed record DriverDto(
    int Id,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? Note,
    DriverCurrentVehicleDto? CurrentVehicle,
    bool IsActive,
    DeactivationDto? Deactivation,
    int Version);
