using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.LocalCommands;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection
{
    public const string Name = "Process environment";
}

/// <summary>
/// Changes a process-wide environment variable, so it runs alone and restores it.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class RecoverAdminEnvironmentVariableTests
{
    private const string VariableName = "ConnectionStrings__DefaultConnection";

    [Fact]
    public async Task Environment_variable_selects_the_database_and_the_printed_path_matches_it()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"tm-env-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={databasePath};Default Timeout=5";
        var original = Environment.GetEnvironmentVariable(VariableName);
        try
        {
            Environment.SetEnvironmentVariable(VariableName, connectionString);

            // Composed the way Program composes recovery mode: no command-line arguments.
            var builder = WebApplication.CreateBuilder(Array.Empty<string>());
            builder.Services.AddTransportManager(builder.Configuration);
            var console = new ScriptedLocalConsole([], []);
            builder.Services.Replace(ServiceDescriptor.Singleton<IProcessElevation>(new FakeProcessElevation(true)));
            builder.Services.Replace(ServiceDescriptor.Singleton<ILocalConsole>(console));
            await using var app = builder.Build();

            await using (var setupScope = app.Services.CreateAsyncScope())
            {
                await setupScope.ServiceProvider.MigrateDatabaseAsync();
            }

            await using var scope = app.Services.CreateAsyncScope();
            var exitCode = await scope.ServiceProvider.GetRequiredService<RecoverAdminCommand>().ExecuteAsync();

            // An empty database: the path is printed first, then recovery is refused.
            Assert.Equal(2, exitCode);
            Assert.Equal($"Baza podataka: {Path.GetFullPath(databasePath)}", console.Output[0]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(VariableName, original);
            SqlitePool.Clear(connectionString);
            foreach (var path in new[] { databasePath, $"{databasePath}-shm", $"{databasePath}-wal" })
            {
                File.Delete(path);
            }
        }
    }
}
