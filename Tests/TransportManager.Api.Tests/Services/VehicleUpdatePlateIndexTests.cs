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
/// The edit checks the plate under the transaction's write lock, so a request can no longer reach
/// the unique index with a taken plate. The guard that maps the index violation to
/// <c>VEHICLE_PLATE_TAKEN</c> is tested by letting the plate check miss once.
/// </summary>
public sealed class VehicleUpdatePlateIndexTests
{
    [Fact]
    public async Task Unique_index_violation_on_the_plate_returns_plate_taken_naming_the_stored_plate_and_changes_nothing()
    {
        await using var environment = await TestEnvironment.CreateAsync(configureServices: services =>
            services.AddScoped<IVehicleRepository>(provider =>
                new FirstPlateLookupMisses(new VehicleRepository(provider.GetRequiredService<AppDbContext>()))));
        await environment.Services.SeedProductionDataAsync();
        var edited = await SeedVehicleAsync(environment, "BG 253-KL");
        await SeedVehicleAsync(environment, "NS 100-AA");
        var service = environment.Services.GetRequiredService<IVehicleService>();

        var exception = await Assert.ThrowsAsync<BadRequestException>(() => service.UpdateVehicleAsync(
            Actor(),
            edited.Id,
            new UpdateVehicleRequestDto
            {
                Plate = "ns-100 aa",
                Make = "Iveco",
                Model = "Daily",
                StartingMileage = 1000,
                Version = 1
            }));

        Assert.Equal("VEHICLE_PLATE_TAKEN", exception.Code);
        Assert.Equal("Vozilo sa registarskom oznakom NS 100-AA već postoji.", exception.Message);
        await using var scope = environment.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Vehicles.AsNoTracking().SingleAsync(vehicle => vehicle.Id == edited.Id);
        Assert.Equal("BG 253-KL", stored.RegistrationPlate);
        Assert.Equal(1, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    private static ClaimsPrincipal Actor() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "korisnik")],
        authenticationType: "Test"));

    private static async Task<Vehicle> SeedVehicleAsync(TestEnvironment environment, string plate)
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
            Status = status
        };
        dbContext.Vehicles.Add(vehicle);
        await dbContext.SaveChangesAsync();
        return vehicle;
    }

    /// <summary>The real repository, except that the first plate lookup finds nothing.</summary>
    private sealed class FirstPlateLookupMisses(VehicleRepository inner) : IVehicleRepository
    {
        private bool missed;

        public Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default) =>
            inner.ListAllAsync(cancellationToken);

        public Task<Vehicle?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindAsync(id, cancellationToken);

        public Task<Vehicle?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindForUpdateAsync(id, cancellationToken);

        public Task<Vehicle?> FindByPlateKeyAsync(string registrationPlateKey, CancellationToken cancellationToken = default)
        {
            if (!missed)
            {
                missed = true;
                return Task.FromResult<Vehicle?>(null);
            }

            return inner.FindByPlateKeyAsync(registrationPlateKey, cancellationToken);
        }

        public Task<Vehicle?> FindByCurrentDriverAsync(int driverId, CancellationToken cancellationToken = default) =>
            inner.FindByCurrentDriverAsync(driverId, cancellationToken);

        public void Add(Vehicle vehicle) => inner.Add(vehicle);
    }
}
