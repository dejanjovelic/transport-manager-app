using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Vehicles;

// Properties, not a positional record, for the same reasons as CreateVehicleRequestDto. The status
// is read like the role of ChangeUserRoleRequestDto: trimmed, in any letter case.
public sealed record ChangeVehicleStatusRequestDto
{
    /// <summary><c>AVAILABLE</c>, <c>IN_SERVICE</c>, or <c>ON_TRIP</c>; stored as the upper-case code.</summary>
    [Required(ErrorMessage = VehicleFieldMessages.Status)]
    [VehicleStatusCode(ErrorMessage = VehicleFieldMessages.Status)]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// The vehicle's version as the client last read it; compared, never trusted. Nullable so that
    /// a missing version is a field error, not a silent zero.
    /// </summary>
    [Required(ErrorMessage = VehicleFieldMessages.Version)]
    public int? Version { get; init; }
}
