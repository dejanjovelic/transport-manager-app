using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class DriverServiceTests
{
    // SQLite returns rows in identifier order, so an API test cannot tell an identifier
    // tie-breaker from none. The repository here returns them in reverse order instead.
    [Theory]
    [InlineData(DriverSort.LastName)]
    [InlineData(DriverSort.FirstName)]
    [InlineData(DriverSort.VehiclePlate)]
    public async Task Drivers_with_the_same_name_are_ordered_by_identifier_whatever_order_the_repository_returns(DriverSort sort)
    {
        var drivers = Enumerable.Range(1, 30)
            .Reverse()
            .Select(id => new Driver { Id = id, FirstName = "Marko", LastName = "Marković" })
            .ToList();
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddScoped<IDriverRepository>(_ => new FixedDriverRepository(drivers)));
        var service = environment.Services.GetRequiredService<IDriverService>();

        var first = await service.GetDriversAsync(new DriverListQuery(Page: 1, Sort: sort));
        var second = await service.GetDriversAsync(new DriverListQuery(Page: 2, Sort: sort));

        Assert.Equal(Enumerable.Range(1, 25), first.Items.Select(item => item.Id));
        Assert.Equal(Enumerable.Range(26, 5), second.Items.Select(item => item.Id));
    }

    private sealed class FixedDriverRepository(List<Driver> drivers) : IDriverRepository
    {
        public Task<List<Driver>> ListAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(drivers.ToList());

        public Task<Driver?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Driver?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(Driver driver) => throw new NotSupportedException();
    }
}
