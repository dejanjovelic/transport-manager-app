using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class CityServiceTests
{
    // SQLite returns rows in identifier order, so an API test cannot tell an identifier
    // tie-breaker from none. The repository here returns them in reverse order instead.
    [Fact]
    public async Task Cities_with_the_same_name_are_ordered_by_identifier_whatever_order_the_repository_returns()
    {
        var serbia = new Country { Id = 1, Code = "RS", Name = "Srbija" };
        var cities = Enumerable.Range(1, 30)
            .Reverse()
            .Select(id => new City { Id = id, Name = "Bor", PostalCode = $"{id}", Country = serbia })
            .ToList();
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddScoped<ICityRepository>(_ => new FixedCityRepository(cities)));
        var service = environment.Services.GetRequiredService<ICityService>();

        var first = await service.GetCitiesAsync(page: 1);
        var second = await service.GetCitiesAsync(page: 2);

        Assert.Equal(Enumerable.Range(1, 25), first.Items.Select(item => item.Id));
        Assert.Equal(Enumerable.Range(26, 5), second.Items.Select(item => item.Id));
    }

    private sealed class FixedCityRepository(List<City> cities) : ICityRepository
    {
        public Task<List<City>> ListAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(cities.ToList());

        public Task<City?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<City?> FindByKeysAsync(
            int countryId,
            string postalCodeKey,
            string nameKey,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(City city) => throw new NotSupportedException();
    }
}
