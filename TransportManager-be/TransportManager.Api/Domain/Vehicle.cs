namespace TransportManager.Api.Domain;

/// <summary>
/// A vehicle (<c>Vozilo</c>). Vehicles are never deleted: they are <c>Aktivno</c> or
/// <c>Neaktivno</c>, and an inactive vehicle keeps the reason, time, and acting administrator of
/// the deactivation.
/// </summary>
public sealed class Vehicle
{
    public int Id { get; set; }

    /// <summary>The normalized registration plate, for example <c>BG 253-KL</c>.</summary>
    public required string RegistrationPlate { get; set; }

    /// <summary>
    /// The plate's comparison key: the normalized plate with every space and hyphen removed, for
    /// example <c>BG253KL</c>. The database computes it and keeps it unique, so the application
    /// never writes it (docs/DESIGN.md, plate uniqueness).
    /// </summary>
    public string RegistrationPlateKey { get; private set; } = string.Empty;

    public required string Make { get; set; }

    public required string Model { get; set; }

    /// <summary>Whole kilometers when the vehicle was entered; the base of the estimated mileage.</summary>
    public int StartingMileage { get; set; }

    public DateOnly? RegistrationExpiresOn { get; set; }

    public DateOnly? NextInspectionOn { get; set; }

    /// <summary>The expected fuel consumption in liters per 100 km, entered by the user.</summary>
    public decimal? ConsumptionNorm { get; set; }

    public int StatusId { get; set; }

    /// <summary>The operational status; loaded with the vehicle by the repository.</summary>
    public VehicleStatus Status { get; set; } = null!;

    /// <summary>
    /// The driver currently assigned to the vehicle; null when it has none. A driver is on at most
    /// one vehicle, which a unique index guarantees (docs/DESIGN.md, one vehicle per driver).
    /// </summary>
    public int? CurrentDriverId { get; set; }

    /// <summary>The current driver; loaded with the vehicle by the repository.</summary>
    public Driver? CurrentDriver { get; set; }

    public bool IsActive { get; set; } = true;

    public string? DeactivationReason { get; set; }

    public DateTime? DeactivatedAtUtc { get; set; }

    public string? DeactivatedByUserId { get; set; }

    /// <summary>The administrator's full name (<c>Ime Prezime</c>) at the time of the deactivation.</summary>
    public string? DeactivatedByName { get; set; }

    /// <summary>
    /// The optimistic-concurrency token: <c>1</c> for a new vehicle, raised by 1 on every save that
    /// changes the vehicle.
    /// </summary>
    public int Version { get; set; } = 1;
}
