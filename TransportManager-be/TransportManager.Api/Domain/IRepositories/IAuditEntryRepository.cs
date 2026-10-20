namespace TransportManager.Api.Domain.IRepositories;

/// <summary>
/// Audit entries are append-only: there is intentionally no update or delete operation.
/// </summary>
public interface IAuditEntryRepository
{
    void Add(AuditEntry entry);
}
