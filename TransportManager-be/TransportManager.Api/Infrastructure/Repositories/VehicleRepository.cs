using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class VehicleRepository(AppDbContext dbContext) : IVehicleRepository
{
    public Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Vehicles.AsNoTracking().Include(vehicle => vehicle.Status).ToListAsync(cancellationToken);
}
