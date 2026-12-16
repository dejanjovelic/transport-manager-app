using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Infrastructure.Repositories;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

/// <summary>
/// The assignment checks the driver under the transaction's write lock, so two requests can no
/// longer reach the unique index with one driver. The guard that maps the index violation to
/// <c>DRIVER_ALREADY_ASSIGNED</c> is tested by letting the "driver on another vehicle" check miss once.
/// </summary>
public sealed class VehicleDriverAssignmentIndexTests
{
    [Fact]
    public async Task Unique_index_violation_on_the_current_driver_returns_driver_already_assigned_and_changes_nothing()
    {
        await using var environment = await TestEnvironment.CreateAsync(configureServices: services =>
            services.AddScoped<IVehicleRepository>(provider =>
                new FirstDriverLookupMisses(new VehicleRepository(provider.GetRequiredService<AppDbContext>()))));
        await environment.Services.SeedProductionDataAsync();
        var driver = await SeedDriverAsync(environment);
        await SeedVehicleAsync(environment, "BG 253-KL", driver.Id);
        var target = await SeedVehicleAsync(environment, "NS 100-AA", currentDriverId: null);
        var service = environment.Services.GetRequiredService<IVehicleService>();

        var exception = await Assert.ThrowsAsync<BadRequestException>(() => service.AssignDriverAsync(
            Actor(),
            target.Id,
            new AssignVehicleDriverRequestDto { DriverId = driver.Id, Version = 1 }));

        Assert.Equal("DRIVER_ALREADY_ASSIGNED", exception.Code);
        Assert.Equal("Vozač je već dodeljen vozilu BG 253-KL.", exception.Message);
        await using var scope = environment.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Vehicles.AsNoTracking().SingleAsync(vehicle => vehicle.Id == target.Id);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(1, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    private static ClaimsPrincipal Actor() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "korisnik")],
        authenticationType: "Test"));

    private static async Task<Driver> SeedDriverAsync(TestEnvironment environment)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver { FirstName = "Marko", LastName = "Petrović" };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    private static async Task<Vehicle> SeedVehicleAsync(TestEnvironment environment, string plate, int? currentDriverId)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == VehicleStatusCodes.Available);
        var vehicle = new Vehicle
        {
            RegistrationPlate = plate,
            Make = "Iveco",
            Model = "Daily",
            StartingMileage = 1000,
            Status = status,
            CurrentDriverId = currentDriverId
        };
        dbContext.Vehicles.Add(vehicle);
        await dbContext.SaveChangesAsync();
        return vehicle;
    }

    /// <summary>The real repository, except that the first lookup of a driver's vehicle finds nothing.</summary>
    private sealed class FirstDriverLookupMisses(VehicleRepository inner) : IVehicleRepository
    {
        private bool missed;

        public Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default) =>
            inner.ListAllAsync(cancellationToken);

        public Task<Vehicle?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindAsync(id, cancellationToken);

        public Task<Vehicle?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindForUpdateAsync(id, cancellationToken);

        public Task<Vehicle?> FindByPlateKeyAsync(string registrationPlateKey, CancellationToken cancellationToken = default) =>
            inner.FindByPlateKeyAsync(registrationPlateKey, cancellationToken);

        public Task<Vehicle?> FindByCurrentDriverAsync(int driverId, CancellationToken cancellationToken = default)
        {
            if (!missed)
            {
                missed = true;
                return Task.FromResult<Vehicle?>(null);
            }

            return inner.FindByCurrentDriverAsync(driverId, cancellationToken);
        }

        public void Add(Vehicle vehicle) => inner.Add(vehicle);
    }
}
