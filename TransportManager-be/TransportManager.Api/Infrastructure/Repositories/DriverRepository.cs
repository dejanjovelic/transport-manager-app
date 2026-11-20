using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class DriverRepository(AppDbContext dbContext) : IDriverRepository
{
    public Task<List<Driver>> ListAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Drivers.AsNoTracking().ToListAsync(cancellationToken);
}
