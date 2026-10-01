using Microsoft.Extensions.Logging.Abstractions;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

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
