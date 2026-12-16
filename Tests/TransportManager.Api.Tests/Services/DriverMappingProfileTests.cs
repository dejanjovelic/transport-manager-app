using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.Mappings;

namespace TransportManager.Api.Tests.Services;

public sealed class DriverMappingProfileTests
{
    [Fact]
    public void Mapping_configuration_gives_every_driver_field_a_source()
    {
        using var services = CreateServices();

        services.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();
    }

    [Fact]
    public void Active_driver_maps_every_field_and_has_no_deactivation()
    {
        using var services = CreateServices();
        var driver = new Driver
        {
            Id = 7,
            FirstName = "Marko",
            LastName = "Petrović",
            PhoneNumber = "064 123 4567",
            Note = "Napomena",
            CurrentVehicle = new Vehicle { Id = 12, RegistrationPlate = "BG 253-KL", Make = "Iveco", Model = "Daily" },
            IsActive = true,
            Version = 4
        };

        var dto = services.GetRequiredService<IMapper>().Map<DriverDto>(driver);

        Assert.Equal(new DriverDto(7, "Marko", "Petrović", "064 123 4567", "Napomena", new DriverCurrentVehicleDto(12, "BG 253-KL"), true, null, 4), dto);
    }

    // No endpoint in this slice can make a driver inactive, so the deactivation is checked here.
    [Fact]
    public void Inactive_driver_maps_its_deactivation_with_the_time_as_a_utc_instant()
    {
        using var services = CreateServices();
        var driver = new Driver
        {
            Id = 3,
            FirstName = "Ana",
            LastName = "Anić",
            IsActive = false,
            DeactivationReason = "Prodato 15.11.2026.",
            // SQLite returns a stored DateTime without a kind.
            DeactivatedAtUtc = new DateTime(2026, 11, 15, 13, 30, 0, DateTimeKind.Unspecified),
            DeactivatedByUserId = "admin-id",
            DeactivatedByName = "Petar Jović",
            Version = 2
        };

        var dto = services.GetRequiredService<IMapper>().Map<DriverDto>(driver);

        Assert.False(dto.IsActive);
        Assert.NotNull(dto.Deactivation);
        Assert.Equal("Prodato 15.11.2026.", dto.Deactivation.Reason);
        Assert.Equal("Petar Jović", dto.Deactivation.DeactivatedByName);
        Assert.Equal(DateTimeKind.Utc, dto.Deactivation.DeactivatedAt.Kind);
        // Serialized with the API's JSON options, the time is an ISO 8601 instant ending in Z.
        var json = JsonSerializer.SerializeToElement(dto, new JsonOptions().SerializerOptions);
        var deactivation = json.GetProperty("deactivation");
        Assert.Equal(
            ["reason", "deactivatedAt", "deactivatedByName"],
            deactivation.EnumerateObject().Select(property => property.Name));
        Assert.Equal("2026-11-15T13:30:00Z", deactivation.GetProperty("deactivatedAt").GetString());
    }

    private static ServiceProvider CreateServices() =>
        new ServiceCollection()
            .AddLogging()
            .AddAutoMapper(_ => { }, typeof(DriverMappingProfile))
            .BuildServiceProvider();
}
