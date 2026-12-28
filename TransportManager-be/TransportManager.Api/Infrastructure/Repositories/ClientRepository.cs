using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class ClientRepository(AppDbContext dbContext) : IClientRepository
{
    public Task<List<Client>> ListAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Clients.AsNoTracking().ToListAsync(cancellationToken);

    public Task<Client?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Clients.AsNoTracking().FirstOrDefaultAsync(client => client.Id == id, cancellationToken);

    public Task<Client?> FindByNameKeyAsync(string nameKey, CancellationToken cancellationToken = default) =>
        dbContext.Clients.AsNoTracking().FirstOrDefaultAsync(client => client.NameKey == nameKey, cancellationToken);

    public Task<Client?> FindByTaxNumberKeyAsync(string taxNumberKey, CancellationToken cancellationToken = default) =>
        dbContext.Clients.AsNoTracking()
            .FirstOrDefaultAsync(client => client.TaxNumberKey == taxNumberKey, cancellationToken);

    public Task<Client?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Clients.FirstOrDefaultAsync(client => client.Id == id, cancellationToken);

    public void Add(Client client) => dbContext.Clients.Add(client);
}
