using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Vehicles;

// Properties, not a positional record, for the same reasons as CreateVehicleRequestDto. There is
// no version: the server checks the vehicle's current state itself (docs/DESIGN.md, "Lifecycle,
// audit, and concurrent changes").
public sealed record DeactivateVehicleRequestDto
{
    /// <summary>Why the vehicle is deactivated; stored whitespace normalized.</summary>
    [Required(ErrorMessage = VehicleFieldMessages.DeactivationReason)]
    [NormalizedMaxLength(VehicleFieldLimits.DeactivationReasonMaxLength, ErrorMessage = VehicleFieldMessages.DeactivationReason)]
    public string Reason { get; init; } = string.Empty;
}
