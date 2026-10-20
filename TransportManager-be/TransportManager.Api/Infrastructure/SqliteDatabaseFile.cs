using Microsoft.Data.Sqlite;

namespace TransportManager.Api.Infrastructure;

public static class SqliteDatabaseFile
{
    /// <summary>
    /// Resolves the configured SQLite data source to a full file path the way SQLite opens
    /// it: a relative path is relative to the current directory. Returns null for any data
    /// source that is not a plain file path (in-memory, URI, |DataDirectory|, or empty), so
    /// the caller refuses instead of guessing.
    /// </summary>
    public static string? Resolve(string connectionString, string baseDirectory)
    {
        SqliteConnectionStringBuilder builder;
        try
        {
            builder = new SqliteConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            return null;
        }

        var dataSource = builder.DataSource;
        if (string.IsNullOrWhiteSpace(dataSource)
            || builder.Mode == SqliteOpenMode.Memory
            || string.Equals(dataSource, ":memory:", StringComparison.Ordinal)
            || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            || dataSource.Contains("|DataDirectory|", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Path.GetFullPath(dataSource, baseDirectory);
    }
}
