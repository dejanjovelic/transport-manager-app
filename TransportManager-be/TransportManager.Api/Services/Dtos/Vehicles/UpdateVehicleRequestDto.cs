using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Vehicles;

// The fields and rules of CreateVehicleRequestDto, for the same reasons, plus the version.
public sealed record UpdateVehicleRequestDto
{
    [Required(ErrorMessage = VehicleFieldMessages.Plate)]
    [VehiclePlate(ErrorMessage = VehicleFieldMessages.Plate)]
    public string Plate { get; init; } = string.Empty;

    [Required(ErrorMessage = VehicleFieldMessages.Make)]
    [NormalizedMaxLength(VehicleFieldLimits.MakeModelMaxLength, ErrorMessage = VehicleFieldMessages.Make)]
    public string Make { get; init; } = string.Empty;

    [Required(ErrorMessage = VehicleFieldMessages.Model)]
    [NormalizedMaxLength(VehicleFieldLimits.MakeModelMaxLength, ErrorMessage = VehicleFieldMessages.Model)]
    public string Model { get; init; } = string.Empty;

    /// <summary>Whole kilometers; nullable only so that a missing value is a field error.</summary>
    [Required(ErrorMessage = VehicleFieldMessages.StartingMileage)]
    [Range(0, VehicleFieldLimits.StartingMileageMax, ErrorMessage = VehicleFieldMessages.StartingMileage)]
    public int? StartingMileage { get; init; }

    public DateOnly? RegistrationExpiresOn { get; init; }

    public DateOnly? NextInspectionOn { get; init; }

    /// <summary>Liters per 100 km; null when unknown.</summary>
    [ConsumptionNorm(ErrorMessage = VehicleFieldMessages.ConsumptionNorm)]
    public decimal? ConsumptionNorm { get; init; }

    /// <summary>
    /// The vehicle's version as the client last read it; compared, never trusted. Nullable so that
    /// a missing version is a field error, not a silent zero.
    /// </summary>
    [Required(ErrorMessage = VehicleFieldMessages.Version)]
    public int? Version { get; init; }
}
