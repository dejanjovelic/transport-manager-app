using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class AuditEntryRepository(AppDbContext dbContext) : IAuditEntryRepository
{
    public void Add(AuditEntry entry) => dbContext.AuditEntries.Add(entry);
}
