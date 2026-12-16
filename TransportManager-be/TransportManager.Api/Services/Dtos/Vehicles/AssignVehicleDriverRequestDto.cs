using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Vehicles;

// Properties, not a positional record, for the same reasons as CreateVehicleRequestDto.
public sealed record AssignVehicleDriverRequestDto
{
    /// <summary>The driver to assign; null (or absent) removes the vehicle's current driver.</summary>
    public int? DriverId { get; init; }

    /// <summary>
    /// The vehicle's version as the client last read it; compared, never trusted. Nullable so that
    /// a missing version is a field error, not a silent zero.
    /// </summary>
    [Required(ErrorMessage = VehicleFieldMessages.Version)]
    public int? Version { get; init; }
}
