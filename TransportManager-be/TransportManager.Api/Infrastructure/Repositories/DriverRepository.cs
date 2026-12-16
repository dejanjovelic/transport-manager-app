using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class DriverRepository(AppDbContext dbContext) : IDriverRepository
{
    public Task<List<Driver>> ListAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Drivers.AsNoTracking().Include(driver => driver.CurrentVehicle).ToListAsync(cancellationToken);

    public Task<Driver?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Drivers.AsNoTracking()
            .Include(driver => driver.CurrentVehicle)
            .FirstOrDefaultAsync(driver => driver.Id == id, cancellationToken);

    public Task<Driver?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Drivers.Include(driver => driver.CurrentVehicle).FirstOrDefaultAsync(driver => driver.Id == id, cancellationToken);

    public void Add(Driver driver) => dbContext.Drivers.Add(driver);
}
