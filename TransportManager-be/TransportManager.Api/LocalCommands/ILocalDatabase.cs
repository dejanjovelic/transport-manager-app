using TransportManager.Api.LocalCommands.Models;

namespace TransportManager.Api.LocalCommands;

public interface ILocalDatabase
{
    /// <summary>Locates the configured database file without opening or creating it.</summary>
    LocalDatabaseFile Locate();

    /// <summary>Applies pending migrations and returns their names.</summary>
    Task<IReadOnlyList<string>> ApplyPendingMigrationsAsync(CancellationToken cancellationToken = default);
}
