using TransportManager.Api.LocalCommands.Models;

namespace TransportManager.Api.LocalCommands;

public interface ILocalDatabase
{
    /// <summary>Locates the configured database file without opening or creating it.</summary>
    LocalDatabaseFile Locate();

    /// <summary>Applies pending migrations and returns their names.</summary>
    Task<IReadOnlyList<string>> ApplyPendingMigrationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs the production seed; called after the pending migrations are applied.</summary>
    Task ApplyProductionSeedAsync(CancellationToken cancellationToken = default);
}
