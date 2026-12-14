using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class VehicleStatusRepository(AppDbContext dbContext) : IVehicleStatusRepository
{
    public Task<List<string>> ListCodesAsync(CancellationToken cancellationToken = default) =>
        dbContext.VehicleStatuses.AsNoTracking().Select(status => status.Code).ToListAsync(cancellationToken);

    public void Add(VehicleStatus status) => dbContext.VehicleStatuses.Add(status);
}
