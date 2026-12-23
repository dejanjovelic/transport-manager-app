using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class VehicleServiceTests
{
    // A fixed server zone one hour ahead of UTC, like Belgrade in winter, without daylight saving.
    private static readonly TimeZoneInfo PlusOneHour =
        TimeZoneInfo.CreateCustomTimeZone("Test+01", TimeSpan.FromHours(1), "Test+01", "Test+01");

    private static readonly TimeZoneInfo MinusTwoHours =
        TimeZoneInfo.CreateCustomTimeZone("Test-02", TimeSpan.FromHours(-2), "Test-02", "Test-02");

    // The design's example: an expiry date of 20.12.2026.
    [Theory]
    [InlineData(2026, 11, 19, "none")]
    [InlineData(2026, 11, 20, "expiringSoon")]
    [InlineData(2026, 12, 19, "expiringSoon")]
    [InlineData(2026, 12, 20, "expiringSoon")]
    [InlineData(2026, 12, 21, "expired")]
    [InlineData(2027, 6, 1, "expired")]
    public async Task Warning_follows_the_server_date_around_the_thirty_day_window(int year, int month, int day, string expected)
    {
        var vehicle = NewVehicle(1, "BG 253-KL");
        vehicle.RegistrationExpiresOn = new DateOnly(2026, 12, 20);
        vehicle.NextInspectionOn = new DateOnly(2026, 12, 20);
        // Noon local time, so only the date matters.
        var now = new DateTimeOffset(year, month, day, 11, 0, 0, TimeSpan.Zero);

        var item = Assert.Single((await ListAsync(now, PlusOneHour, vehicle)).Items);

        Assert.Equal(expected, Name(item.RegistrationExpiryWarning));
        Assert.Equal(expected, Name(item.NextInspectionWarning));
    }

    [Fact]
    public async Task Each_date_has_its_own_warning_and_an_absent_date_gives_none()
    {
        var registrationOnly = NewVehicle(1, "AA 1-AA");
        registrationOnly.RegistrationExpiresOn = new DateOnly(2026, 11, 18);
        var inspectionOnly = NewVehicle(2, "BB 1-BB");
        inspectionOnly.NextInspectionOn = new DateOnly(2026, 12, 1);
        var neither = NewVehicle(3, "CC 1-CC");
        var now = new DateTimeOffset(2026, 11, 19, 11, 0, 0, TimeSpan.Zero);

        var items = (await ListAsync(now, PlusOneHour, registrationOnly, inspectionOnly, neither)).Items;

        Assert.Equal((ExpiryWarning.Expired, ExpiryWarning.None), (items[0].RegistrationExpiryWarning, items[0].NextInspectionWarning));
        Assert.Equal((ExpiryWarning.None, ExpiryWarning.ExpiringSoon), (items[1].RegistrationExpiryWarning, items[1].NextInspectionWarning));
        Assert.Equal((ExpiryWarning.None, ExpiryWarning.None), (items[2].RegistrationExpiryWarning, items[2].NextInspectionWarning));
    }

    // 23:30 UTC on 19.11 is already 20.11 one hour east, and 00:30 UTC on 20.11 is still 19.11
    // two hours west: the server's local date decides, not the UTC date.
    [Theory]
    [InlineData(2026, 11, 19, 23, 30, 1, "expiringSoon")]
    [InlineData(2026, 11, 20, 0, 30, -2, "none")]
    public async Task Today_is_the_server_local_calendar_date(int year, int month, int day, int hour, int minute, int zoneHours, string expected)
    {
        var vehicle = NewVehicle(1, "BG 253-KL");
        vehicle.RegistrationExpiresOn = new DateOnly(2026, 12, 20);
        var now = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero);

        var item = Assert.Single((await ListAsync(now, zoneHours > 0 ? PlusOneHour : MinusTwoHours, vehicle)).Items);

        Assert.Equal(expected, Name(item.RegistrationExpiryWarning));
    }

    [Fact]
    public async Task Plain_fields_are_mapped_and_the_estimate_equals_the_starting_mileage()
    {
        var vehicle = NewVehicle(5, "BG 253-KL");
        vehicle.StartingMileage = 125000;
        vehicle.ConsumptionNorm = 32.5m;
        vehicle.Status = new VehicleStatus { Id = 2, Code = VehicleStatusCodes.InService };
        vehicle.CurrentDriverId = 7;
        vehicle.CurrentDriver = new Driver { Id = 7, FirstName = "Marko", LastName = "Petrović" };
        vehicle.Version = 4;
        var now = new DateTimeOffset(2026, 11, 19, 11, 0, 0, TimeSpan.Zero);

        var item = Assert.Single((await ListAsync(now, PlusOneHour, vehicle)).Items);

        Assert.Equal(
            new VehicleDto(5, "BG 253-KL", "Volvo", "FH16", 125000, 125000, null, ExpiryWarning.None, null, ExpiryWarning.None, 32.5m, "IN_SERVICE", new VehicleCurrentDriverDto(7, "Marko", "Petrović"), true, null, 4),
            item);
    }

    // The design's example date 20.12.2026 on either date field: the filter keeps a vehicle from
    // the first day of Uskoro ističe (20.11) on, and Isteklo too; the day before it does not.
    [Theory]
    [InlineData(2026, 11, 19, false)]
    [InlineData(2026, 11, 20, true)]
    [InlineData(2026, 12, 20, true)]
    [InlineData(2026, 12, 21, true)]
    public async Task Warning_filter_keeps_a_vehicle_from_the_first_warning_day_on_the_server_date(
        int year,
        int month,
        int day,
        bool kept)
    {
        var registration = NewVehicle(1, "AA 1-AA");
        registration.RegistrationExpiresOn = new DateOnly(2026, 12, 20);
        var inspection = NewVehicle(2, "BB 1-BB");
        inspection.NextInspectionOn = new DateOnly(2026, 12, 20);
        var later = NewVehicle(3, "CC 1-CC");
        later.RegistrationExpiresOn = new DateOnly(2027, 6, 1);
        later.NextInspectionOn = new DateOnly(2027, 6, 1);
        var neither = NewVehicle(4, "DD 1-DD");
        // Noon local time, so only the date matters.
        var now = new DateTimeOffset(year, month, day, 11, 0, 0, TimeSpan.Zero);

        var list = await ListAsync(new VehicleListQuery(WarningsOnly: true), now, PlusOneHour, registration, inspection, later, neither);

        Assert.Equal(kept ? ["AA 1-AA", "BB 1-BB"] : [], list.Items.Select(item => item.Plate));
        Assert.Equal(kept ? 2 : 0, list.TotalCount);
    }

    // 23:30 UTC on 19.11 is already 20.11 one hour east: the server's local date decides.
    [Fact]
    public async Task Warning_filter_uses_the_server_local_calendar_date()
    {
        var vehicle = NewVehicle(1, "BG 253-KL");
        vehicle.RegistrationExpiresOn = new DateOnly(2026, 12, 20);
        var now = new DateTimeOffset(2026, 11, 19, 23, 30, 0, TimeSpan.Zero);

        var east = await ListAsync(new VehicleListQuery(WarningsOnly: true), now, PlusOneHour, vehicle);
        var west = await ListAsync(new VehicleListQuery(WarningsOnly: true), now, MinusTwoHours, vehicle);

        Assert.Equal(["BG 253-KL"], east.Items.Select(item => item.Plate));
        Assert.Empty(west.Items);
    }

    private static Vehicle NewVehicle(int id, string plate) => new()
    {
        Id = id,
        RegistrationPlate = plate,
        Make = "Volvo",
        Model = "FH16",
        StartingMileage = 1000,
        Status = new VehicleStatus { Id = 1, Code = VehicleStatusCodes.Available }
    };

    private static Task<VehicleListDto> ListAsync(DateTimeOffset utcNow, TimeZoneInfo localTimeZone, params Vehicle[] vehicles) =>
        ListAsync(new VehicleListQuery(), utcNow, localTimeZone, vehicles);

    private static async Task<VehicleListDto> ListAsync(
        VehicleListQuery query,
        DateTimeOffset utcNow,
        TimeZoneInfo localTimeZone,
        params Vehicle[] vehicles)
    {
        await using var environment = await TestEnvironment.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<TimeProvider>(new MutableTimeProvider(utcNow, localTimeZone));
            services.AddScoped<IVehicleRepository>(_ => new FixedVehicleRepository([.. vehicles]));
        });
        return await environment.Services.GetRequiredService<IVehicleService>().GetVehiclesAsync(query);
    }

    private static string Name(ExpiryWarning warning) => warning switch
    {
        ExpiryWarning.None => "none",
        ExpiryWarning.ExpiringSoon => "expiringSoon",
        ExpiryWarning.Expired => "expired",
        _ => throw new ArgumentOutOfRangeException(nameof(warning))
    };

    private sealed class FixedVehicleRepository(List<Vehicle> vehicles) : IVehicleRepository
    {
        public Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(vehicles.ToList());

        public Task<Vehicle?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Vehicle?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Vehicle?> FindByPlateKeyAsync(string registrationPlateKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Vehicle?> FindByCurrentDriverAsync(int driverId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(Vehicle vehicle) => throw new NotSupportedException();
    }
}
