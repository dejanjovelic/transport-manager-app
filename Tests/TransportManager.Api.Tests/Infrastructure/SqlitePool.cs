using Microsoft.Data.Sqlite;

namespace TransportManager.Api.Tests.Infrastructure;

internal static class SqlitePool
{
    /// <summary>
    /// Clears only the pool of the given connection string. Tests run in parallel, and
    /// <see cref="SqliteConnection.ClearAllPools"/> would also dispose the pooled connections
    /// other tests are renting or returning at that moment.
    /// </summary>
    public static void Clear(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
    }
}
