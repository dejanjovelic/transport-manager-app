using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Data.Sqlite;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Tests.Infrastructure;

internal sealed class TestEnvironment : IAsyncDisposable
{
    private readonly ServiceProvider serviceProvider;

    private TestEnvironment(ServiceProvider serviceProvider, ListLoggerProvider loggerProvider)
    {
        this.serviceProvider = serviceProvider;
        LoggerProvider = loggerProvider;
        Scope = serviceProvider.CreateAsyncScope();
    }

    public AsyncServiceScope Scope { get; }

    public IServiceProvider Services => Scope.ServiceProvider;

    public ListLoggerProvider LoggerProvider { get; }

    public string DatabasePath { get; private init; } = string.Empty;

    public static async Task<TestEnvironment> CreateAsync(int busyTimeoutSeconds = 5)
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"transport-manager-tests-{Guid.NewGuid():N}.db");
        var loggerProvider = new ListLoggerProvider();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    $"Data Source={databasePath};Default Timeout={busyTimeoutSeconds}"
            })
            .Build();
        var services = new ServiceCollection();

        services.AddLogging(builder => builder.AddProvider(loggerProvider));
        services.AddTransportManager(configuration);

        var environment = new TestEnvironment(
            services.BuildServiceProvider(validateScopes: true),
            loggerProvider)
        {
            DatabasePath = databasePath
        };

        await environment.Services.MigrateDatabaseAsync();
        return environment;
    }

    public async ValueTask DisposeAsync()
    {
        await Scope.DisposeAsync();
        await serviceProvider.DisposeAsync();
        SqliteConnection.ClearAllPools();

        DeleteIfExists(DatabasePath);
        DeleteIfExists($"{DatabasePath}-shm");
        DeleteIfExists($"{DatabasePath}-wal");
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
