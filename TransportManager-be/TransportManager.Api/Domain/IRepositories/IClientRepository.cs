namespace TransportManager.Api.Domain.IRepositories;

public interface IClientRepository
{
    /// <summary>Reads every client, active and inactive, without change tracking and in no defined order.</summary>
    Task<List<Client>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads one client without change tracking; null when no client has the identifier.</summary>
    Task<Client?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the client, active or inactive, whose name comparison value equals
    /// <paramref name="nameKey"/>, without change tracking.
    /// </summary>
    Task<Client?> FindByNameKeyAsync(string nameKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the client, active or inactive, whose tax number comparison value equals
    /// <paramref name="taxNumberKey"/>, without change tracking.
    /// </summary>
    Task<Client?> FindByTaxNumberKeyAsync(string taxNumberKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one client with change tracking, so changes to it are written by the next save of the
    /// unit of work; null when no client has the identifier.
    /// </summary>
    Task<Client?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Adds a new client; it is written by the next save of the unit of work.</summary>
    void Add(Client client);
}
