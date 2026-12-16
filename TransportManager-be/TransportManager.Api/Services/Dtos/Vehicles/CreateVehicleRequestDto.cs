using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Vehicles;

// Properties, not a positional record, for the same reasons as CreateUserRequestDto: camelCase
// validation keys and field errors (not JSON errors) for missing members. [Required] treats a
// value of only whitespace as missing, and the format attributes ignore blank values, so a blank
// field reports only its message once.
public sealed record CreateVehicleRequestDto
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

    /// <summary>The driver of the new vehicle; null (or absent) creates it without a driver.</summary>
    public int? DriverId { get; init; }
}
