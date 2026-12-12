namespace TransportManager.Api.Domain.IRepositories;

public interface IDriverRepository
{
    /// <summary>Reads every driver, active and inactive, without change tracking and in no defined order.</summary>
    Task<List<Driver>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads one driver without change tracking; null when no driver has the identifier.</summary>
    Task<Driver?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one driver with change tracking, so changes to it are written by the next save of the
    /// unit of work; null when no driver has the identifier.
    /// </summary>
    Task<Driver?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Adds a new driver; it is written by the next save of the unit of work.</summary>
    void Add(Driver driver);
}
