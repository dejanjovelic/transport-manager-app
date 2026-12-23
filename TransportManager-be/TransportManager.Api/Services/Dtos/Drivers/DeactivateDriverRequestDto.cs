using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Drivers;

// Properties, not a positional record, like DeactivateVehicleRequestDto. There is no version: the
// server checks the driver's current state itself (docs/DESIGN.md, "Lifecycle, audit, and
// concurrent changes").
public sealed record DeactivateDriverRequestDto
{
    /// <summary>Why the driver is deactivated; stored whitespace normalized.</summary>
    [Required(ErrorMessage = DriverFieldMessages.DeactivationReason)]
    [NormalizedMaxLength(DriverFieldLimits.DeactivationReasonMaxLength, ErrorMessage = DriverFieldMessages.DeactivationReason)]
    public string Reason { get; init; } = string.Empty;
}
