using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos;
using TransportManager.Api.Services.Dtos.Drivers;

namespace TransportManager.Api.Services.Mappings;

public sealed class DriverMappingProfile : Profile
{
    public DriverMappingProfile()
    {
        CreateMap<Driver, DriverDto>()
            .ForCtorParam(nameof(DriverDto.Deactivation), options => options.MapFrom(driver => ToDeactivation(driver)));
    }

    // An active driver has no deactivation. SQLite returns the stored time without a kind; it was
    // written in UTC, so it is marked as UTC and serialized with a trailing Z.
    private static DeactivationDto? ToDeactivation(Driver driver) =>
        driver.IsActive
            ? null
            : new DeactivationDto(
                driver.DeactivationReason ?? string.Empty,
                DateTime.SpecifyKind(driver.DeactivatedAtUtc.GetValueOrDefault(), DateTimeKind.Utc),
                driver.DeactivatedByName ?? string.Empty);
}
