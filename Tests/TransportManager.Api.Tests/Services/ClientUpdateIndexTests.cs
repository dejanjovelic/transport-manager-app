using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Infrastructure.Repositories;
using TransportManager.Api.Services.Dtos.Clients;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

/// <summary>
/// The edit checks the name and tax number under the transaction's write lock, so a request can no
/// longer reach the unique indexes with a taken value. The guard that maps the index violation is
/// tested by letting the first lookup of each value miss.
/// </summary>
public sealed class ClientUpdateIndexTests
{
    [Theory]
    [InlineData("metalac", "300", "CLIENT_NAME_TAKEN", "Klijent Metalac već postoji.")]
    [InlineData("Novi", "200", "CLIENT_TAX_NUMBER_TAKEN", "Klijent sa PIB-om 2-00 već postoji: Metalac.")]
    public async Task Unique_index_violation_returns_the_matching_code_and_changes_nothing(
        string name,
        string taxNumber,
        string expectedCode,
        string expectedMessage)
    {
        await using var environment = await TestEnvironment.CreateAsync(configureServices: services =>
            services.AddScoped<IClientRepository>(provider =>
                new FirstLookupsMiss(new ClientRepository(provider.GetRequiredService<AppDbContext>()))));
        int editedId;
        await using (var scope = environment.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var edited = new Client { Name = "Bor Trans", TaxNumber = "100", City = "Bor" };
            dbContext.Clients.AddRange(edited, new Client { Name = "Metalac", TaxNumber = "2-00", City = "Beograd" });
            await dbContext.SaveChangesAsync();
            editedId = edited.Id;
        }

        var service = environment.Services.GetRequiredService<IClientService>();
        var actor = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "korisnik")],
            authenticationType: "Test"));

        var exception = await Assert.ThrowsAsync<BadRequestException>(() => service.UpdateClientAsync(
            actor,
            editedId,
            new UpdateClientRequestDto { Name = name, TaxNumber = taxNumber, City = "Niš", Version = 1 }));

        Assert.Equal(expectedCode, exception.Code);
        Assert.Equal(expectedMessage, exception.Message);
        await using var readScope = environment.Services.CreateAsyncScope();
        var stored = await readScope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Clients.AsNoTracking().SingleAsync(client => client.Id == editedId);
        Assert.Equal("Bor Trans", stored.Name);
        Assert.Equal("100", stored.TaxNumber);
        Assert.Equal("Bor", stored.City);
        Assert.Equal(1, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    /// <summary>The real repository, except that the first lookup by each comparison value finds nothing.</summary>
    private sealed class FirstLookupsMiss(ClientRepository inner) : IClientRepository
    {
        private bool nameMissed;
        private bool taxNumberMissed;

        public Task<List<Client>> ListAllAsync(CancellationToken cancellationToken = default) =>
            inner.ListAllAsync(cancellationToken);

        public Task<Client?> FindAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindAsync(id, cancellationToken);

        public Task<Client?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindForUpdateAsync(id, cancellationToken);

        public Task<Client?> FindByNameKeyAsync(string nameKey, CancellationToken cancellationToken = default)
        {
            if (!nameMissed)
            {
                nameMissed = true;
                return Task.FromResult<Client?>(null);
            }

            return inner.FindByNameKeyAsync(nameKey, cancellationToken);
        }

        public Task<Client?> FindByTaxNumberKeyAsync(string taxNumberKey, CancellationToken cancellationToken = default)
        {
            if (!taxNumberMissed)
            {
                taxNumberMissed = true;
                return Task.FromResult<Client?>(null);
            }

            return inner.FindByTaxNumberKeyAsync(taxNumberKey, cancellationToken);
        }

        public void Add(Client client) => inner.Add(client);
    }
}
