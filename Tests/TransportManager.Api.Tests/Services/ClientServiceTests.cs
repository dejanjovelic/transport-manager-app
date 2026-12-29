using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class ClientServiceTests
{
    // SQLite returns rows in identifier order, so an API test cannot tell an identifier
    // tie-breaker from none. The repository here returns them in reverse order instead.
    [Theory]
    [InlineData(ClientSort.Name)]
    [InlineData(ClientSort.City)]
    public async Task Clients_with_an_equal_sort_value_are_ordered_by_identifier_whatever_order_the_repository_returns(ClientSort sort)
    {
        var clients = Enumerable.Range(1, 30)
            .Reverse()
            .Select(id => new Client { Id = id, Name = "Metalac", TaxNumber = $"{id}", City = "Beograd" })
            .ToList();
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddScoped<IClientRepository>(_ => new FixedClientRepository(clients)));
        var service = environment.Services.GetRequiredService<IClientService>();

        var first = await service.GetClientsAsync(new ClientListQuery(Page: 1, Sort: sort));
        var second = await service.GetClientsAsync(new ClientListQuery(Page: 2, Sort: sort));

        Assert.Equal(Enumerable.Range(1, 25), first.Items.Select(item => item.Id));
        Assert.Equal(Enumerable.Range(26, 5), second.Items.Select(item => item.Id));
    }

    private sealed class FixedClientRepository(List<Client> clients) : IClientRepository
    {
        public Task<List<Client>> ListAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(clients.ToList());

        public Task<Client?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Client?> FindByNameKeyAsync(string nameKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Client?> FindByTaxNumberKeyAsync(string taxNumberKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Client?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(Client client) => throw new NotSupportedException();
    }
}
