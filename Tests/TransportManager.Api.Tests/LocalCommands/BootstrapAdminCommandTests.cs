using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TransportManager.Api.Domain;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.LocalCommands;

public sealed class BootstrapAdminCommandTests
{
    [Fact]
    public async Task Command_reads_password_and_confirmation_as_secrets()
    {
        var service = new FakeBootstrapService();
        var console = new FakeLocalConsole(
            ["administrator", "Petar", "Petrović"],
            ["Privremena1!", "Privremena1!"]);
        var command = new BootstrapAdminCommand(
            service,
            console,
            NullLogger<BootstrapAdminCommand>.Instance);

        var exitCode = await command.ExecuteAsync();

        Assert.Equal(0, exitCode);
        Assert.Equal(2, console.SecretReadCount);
        Assert.NotNull(service.Request);
        Assert.Equal("Privremena1!", service.Request.TemporaryPassword);
    }

    [Fact]
    public async Task Mismatched_confirmation_is_rejected_without_creating_an_account()
    {
        var service = new FakeBootstrapService();
        var console = new FakeLocalConsole(
            ["administrator", "Petar", "Petrović"],
            ["Privremena1!", "Razlicita2!"]);
        var command = new BootstrapAdminCommand(
            service,
            console,
            NullLogger<BootstrapAdminCommand>.Instance);

        var exitCode = await command.ExecuteAsync();

        Assert.Equal(2, exitCode);
        Assert.Equal(2, console.SecretReadCount);
        Assert.Null(service.Request);
        Assert.Contains(
            console.Output,
            value => value.Contains("ne podudaraju", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Existing_administrator_is_rejected_before_credentials_are_collected()
    {
        var service = new FakeBootstrapService { CanBootstrap = false };
        var console = new FakeLocalConsole([], []);
        var command = new BootstrapAdminCommand(
            service,
            console,
            NullLogger<BootstrapAdminCommand>.Instance);

        var exitCode = await command.ExecuteAsync();

        Assert.Equal(2, exitCode);
        Assert.Equal(0, console.SecretReadCount);
        Assert.Null(service.Request);
    }

    [Fact]
    public async Task Bootstrap_on_an_empty_database_creates_the_three_roles_and_an_administrator_with_the_administrator_role()
    {
        var console = new ScriptedLocalConsole(
            ["administrator", "Petar", "Petrović"],
            ["Privremena1!", "Privremena1!"]);
        // The environment migrates a database file that does not exist yet, as a first
        // bootstrap does; Program then runs the seed and the command in this order.
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddSingleton<ILocalConsole>(console));
        await environment.Services.SeedProductionDataAsync();

        var exitCode = await environment.Services.GetRequiredService<BootstrapAdminCommand>().ExecuteAsync();

        Assert.Equal(0, exitCode);
        Assert.Equal(
            [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer],
            await MigrationTestDatabase.RoleNamesAsync(environment.DatabasePath));
        var userManager = environment.Services.GetRequiredService<UserManager<ApplicationUser>>();
        var administrator = await userManager.FindByNameAsync("administrator");
        Assert.NotNull(administrator);
        Assert.Equal([UserRoles.Administrator], await userManager.GetRolesAsync(administrator));
    }

    private sealed class FakeBootstrapService : IAdministratorBootstrapService
    {
        public bool CanBootstrap { get; init; } = true;

        public AdministratorBootstrapRequest? Request { get; private set; }

        public Task<bool> CanBootstrapAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CanBootstrap);

        public Task<AdministratorBootstrapResult> BootstrapAsync(
            AdministratorBootstrapRequest request,
            CancellationToken cancellationToken = default)
        {
            Request = request;
            return Task.FromResult(AdministratorBootstrapResult.Succeeded);
        }
    }

    private sealed class FakeLocalConsole(
        IEnumerable<string> lineValues,
        IEnumerable<string> secretValues) : ILocalConsole
    {
        private readonly Queue<string> lines = new(lineValues);
        private readonly Queue<string> secrets = new(secretValues);

        public List<string> Output { get; } = [];

        public int SecretReadCount { get; private set; }

        public string? ReadLine() => lines.Dequeue();

        public string ReadSecret()
        {
            SecretReadCount++;
            return secrets.Dequeue();
        }

        public void Write(string value) => Output.Add(value);

        public void WriteLine(string value) => Output.Add(value);
    }
}
