using TransportManager.Api.LocalCommands;
using TransportManager.Api.LocalCommands.Models;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Infrastructure;

public sealed class LocalSqliteDatabase(string connectionString, IServiceProvider services)
    : ILocalDatabase
{
    public LocalDatabaseFile Locate()
    {
        var fullPath = SqliteDatabaseFile.Resolve(connectionString, Directory.GetCurrentDirectory());
        if (fullPath is null)
        {
            return new LocalDatabaseFile(LocalDatabaseFileStatus.Unsupported, null);
        }

        return new LocalDatabaseFile(
            File.Exists(fullPath) ? LocalDatabaseFileStatus.Present : LocalDatabaseFileStatus.Missing,
            fullPath);
    }

    public Task<IReadOnlyList<string>> ApplyPendingMigrationsAsync(
        CancellationToken cancellationToken = default) =>
        services.MigrateDatabaseAsync(cancellationToken);

    public Task ApplyProductionSeedAsync(CancellationToken cancellationToken = default) =>
        services.SeedProductionDataAsync(cancellationToken);
}
