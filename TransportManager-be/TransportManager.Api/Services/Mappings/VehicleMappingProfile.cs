using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Vehicles;

namespace TransportManager.Api.Services.Mappings;

/// <summary>
/// Maps the plain vehicle fields. The two expiry warnings are a business rule that depends on the
/// server's date, so the service sets them after mapping; the profile leaves them at <c>none</c>.
/// </summary>
public sealed class VehicleMappingProfile : Profile
{
    public VehicleMappingProfile()
    {
        CreateMap<Driver, VehicleCurrentDriverDto>();
        CreateMap<Vehicle, VehicleDto>()
            .ForCtorParam(nameof(VehicleDto.Plate), options => options.MapFrom(vehicle => vehicle.RegistrationPlate))
            // Until trips exist, the estimate equals the starting mileage.
            .ForCtorParam(nameof(VehicleDto.EstimatedMileage), options => options.MapFrom(vehicle => vehicle.StartingMileage))
            .ForCtorParam(nameof(VehicleDto.Status), options => options.MapFrom(vehicle => vehicle.Status.Code))
            .ForCtorParam(nameof(VehicleDto.RegistrationExpiryWarning), options => options.MapFrom(_ => ExpiryWarning.None))
            .ForCtorParam(nameof(VehicleDto.NextInspectionWarning), options => options.MapFrom(_ => ExpiryWarning.None))
            .ForCtorParam(
                nameof(VehicleDto.Deactivation),
                options => options.MapFrom(vehicle => DeactivationMapping.ToDto(
                    vehicle.IsActive,
                    vehicle.DeactivationReason,
                    vehicle.DeactivatedAtUtc,
                    vehicle.DeactivatedByName)));
    }
}
