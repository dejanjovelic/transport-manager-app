namespace TransportManager.Api.Services.Dtos.Vehicles;

/// <summary>One vehicle, as a list row and as a single record.</summary>
/// <param name="Plate">The normalized registration plate, for example <c>BG 253-KL</c>.</param>
/// <param name="EstimatedMileage">The starting mileage plus the distances of the vehicle's trips; an estimate, not an odometer reading.</param>
/// <param name="RegistrationExpiryWarning">Calculated by the server from its local calendar date.</param>
/// <param name="NextInspectionWarning">Calculated by the server from its local calendar date.</param>
/// <param name="ConsumptionNorm">Liters per 100 km; null when not entered.</param>
/// <param name="Status">The operational status code: <c>AVAILABLE</c>, <c>IN_SERVICE</c>, or <c>ON_TRIP</c>.</param>
/// <param name="CurrentDriver">The driver currently assigned to the vehicle; null when it has none.</param>
/// <param name="Deactivation">The stored deactivation; null for an active vehicle.</param>
/// <param name="Version">The optimistic-concurrency version that versioned writes send back.</param>
public sealed record VehicleDto(
    int Id,
    string Plate,
    string Make,
    string Model,
    int StartingMileage,
    int EstimatedMileage,
    DateOnly? RegistrationExpiresOn,
    ExpiryWarning RegistrationExpiryWarning,
    DateOnly? NextInspectionOn,
    ExpiryWarning NextInspectionWarning,
    decimal? ConsumptionNorm,
    string Status,
    VehicleCurrentDriverDto? CurrentDriver,
    bool IsActive,
    DeactivationDto? Deactivation,
    int Version);
