using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Drivers;

namespace TransportManager.Api.Services.Mappings;

public sealed class DriverMappingProfile : Profile
{
    public DriverMappingProfile()
    {
        CreateMap<Vehicle, DriverCurrentVehicleDto>()
            .ForCtorParam(nameof(DriverCurrentVehicleDto.Plate), options => options.MapFrom(vehicle => vehicle.RegistrationPlate));
        CreateMap<Driver, DriverDto>()
            .ForCtorParam(
                nameof(DriverDto.Deactivation),
                options => options.MapFrom(driver => DeactivationMapping.ToDto(
                    driver.IsActive,
                    driver.DeactivationReason,
                    driver.DeactivatedAtUtc,
                    driver.DeactivatedByName)));
    }
}
