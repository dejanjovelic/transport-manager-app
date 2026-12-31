namespace TransportManager.Api.Domain.IRepositories;

public interface ICountryRepository
{
    /// <summary>Reads every country without change tracking and in no defined order.</summary>
    Task<List<Country>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one country, tracked, so that a new city can reference it without the country being
    /// inserted again; null when no country has the identifier.
    /// </summary>
    Task<Country?> FindForReferenceAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Adds a new country; it is written by the next save of the unit of work.</summary>
    void Add(Country country);
}
