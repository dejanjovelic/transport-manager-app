using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class CountryRepository(AppDbContext dbContext) : ICountryRepository
{
    public Task<List<Country>> ListAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Countries.AsNoTracking().ToListAsync(cancellationToken);

    public Task<Country?> FindForReferenceAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Countries.FirstOrDefaultAsync(country => country.Id == id, cancellationToken);

    public void Add(Country country) => dbContext.Countries.Add(country);
}
