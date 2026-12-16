namespace TransportManager.Api.Domain;

/// <summary>
/// A driver (<c>Vozač</c>). Names are not unique; drivers are told apart by <see cref="Id"/>.
/// Drivers are never deleted: they are <c>Aktivan</c> or <c>Neaktivan</c>, and an inactive driver
/// keeps the reason, time, and acting administrator of the deactivation.
/// </summary>
public sealed class Driver
{
    public int Id { get; set; }

    public required string FirstName { get; set; }

    public required string LastName { get; set; }

    public string? PhoneNumber { get; set; }

    public string? Note { get; set; }

    /// <summary>
    /// The vehicle the driver is currently assigned to, or null. The assignment is stored on the
    /// vehicle; loaded with the driver by the repository.
    /// </summary>
    public Vehicle? CurrentVehicle { get; set; }

    public bool IsActive { get; set; } = true;

    public string? DeactivationReason { get; set; }

    public DateTime? DeactivatedAtUtc { get; set; }

    public string? DeactivatedByUserId { get; set; }

    /// <summary>The administrator's full name (<c>Ime Prezime</c>) at the time of the deactivation.</summary>
    public string? DeactivatedByName { get; set; }

    /// <summary>
    /// The optimistic-concurrency token: <c>1</c> for a new driver, raised by 1 on every save that
    /// changes the driver.
    /// </summary>
    public int Version { get; set; } = 1;
}
