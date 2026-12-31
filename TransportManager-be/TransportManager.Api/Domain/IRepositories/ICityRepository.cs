namespace TransportManager.Api.Domain.IRepositories;

/// <summary>Every read includes the city's country.</summary>
public interface ICityRepository
{
    /// <summary>Reads every city, active and inactive, without change tracking and in no defined order.</summary>
    Task<List<City>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads one city without change tracking; null when no city has the identifier.</summary>
    Task<City?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the city, active or inactive, in the given country whose postal code and name
    /// comparison values both equal the given ones, without change tracking.
    /// </summary>
    Task<City?> FindByKeysAsync(
        int countryId,
        string postalCodeKey,
        string nameKey,
        CancellationToken cancellationToken = default);

    /// <summary>Adds a new city; it is written by the next save of the unit of work.</summary>
    void Add(City city);
}
