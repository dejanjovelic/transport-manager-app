using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class CityRepository(AppDbContext dbContext) : ICityRepository
{
    public Task<List<City>> ListAllAsync(CancellationToken cancellationToken = default) =>
        CitiesWithCountry().ToListAsync(cancellationToken);

    public Task<City?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        CitiesWithCountry().FirstOrDefaultAsync(city => city.Id == id, cancellationToken);

    public Task<City?> FindByKeysAsync(
        int countryId,
        string postalCodeKey,
        string nameKey,
        CancellationToken cancellationToken = default) =>
        CitiesWithCountry().FirstOrDefaultAsync(
            city => city.CountryId == countryId && city.PostalCodeKey == postalCodeKey && city.NameKey == nameKey,
            cancellationToken);

    public void Add(City city) => dbContext.Cities.Add(city);

    private IQueryable<City> CitiesWithCountry() => dbContext.Cities.AsNoTracking().Include(city => city.Country);
}
