using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class VehicleRepository(AppDbContext dbContext) : IVehicleRepository
{
    public Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Vehicles.AsNoTracking()
            .Include(vehicle => vehicle.Status)
            .Include(vehicle => vehicle.CurrentDriver)
            .ToListAsync(cancellationToken);

    public Task<Vehicle?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Vehicles.AsNoTracking()
            .Include(vehicle => vehicle.Status)
            .Include(vehicle => vehicle.CurrentDriver)
            .FirstOrDefaultAsync(vehicle => vehicle.Id == id, cancellationToken);

    public Task<Vehicle?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Vehicles
            .Include(vehicle => vehicle.Status)
            .Include(vehicle => vehicle.CurrentDriver)
            .FirstOrDefaultAsync(vehicle => vehicle.Id == id, cancellationToken);

    public Task<Vehicle?> FindByPlateKeyAsync(string registrationPlateKey, CancellationToken cancellationToken = default) =>
        dbContext.Vehicles.AsNoTracking()
            .FirstOrDefaultAsync(vehicle => vehicle.RegistrationPlateKey == registrationPlateKey, cancellationToken);

    public Task<Vehicle?> FindByCurrentDriverAsync(int driverId, CancellationToken cancellationToken = default) =>
        dbContext.Vehicles.AsNoTracking()
            .FirstOrDefaultAsync(vehicle => vehicle.CurrentDriverId == driverId, cancellationToken);

    public void Add(Vehicle vehicle) => dbContext.Vehicles.Add(vehicle);
}
