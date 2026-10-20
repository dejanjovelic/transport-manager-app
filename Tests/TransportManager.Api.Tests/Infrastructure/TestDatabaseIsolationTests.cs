using Microsoft.Data.Sqlite;

namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>
/// Tests run in parallel, each with its own database. Disposing one test's database must
/// not dispose the pooled connections of another: a pool cleared while another test rents
/// or returns a connection fails that test with an ObjectDisposedException.
/// </summary>
public sealed class TestDatabaseIsolationTests
{
    [Fact]
    public async Task Disposing_a_test_environment_keeps_the_pooled_connections_of_another()
    {
        await using var mine = await TestEnvironment.CreateAsync();
        var connectionString = $"Data Source={mine.DatabasePath};Default Timeout=5";
        await CreateMarkerOnTheOnlyPooledConnectionAsync(connectionString);

        var other = await TestEnvironment.CreateAsync();
        await other.DisposeAsync();

        Assert.True(
            await MarkerSurvivesAsync(connectionString),
            "Disposing another test environment destroyed this environment's pooled connection.");
    }

    [Fact]
    public async Task Disposing_a_web_application_factory_keeps_the_pooled_connections_of_another_test()
    {
        await using var mine = await TestEnvironment.CreateAsync();
        var connectionString = $"Data Source={mine.DatabasePath};Default Timeout=5";
        await CreateMarkerOnTheOnlyPooledConnectionAsync(connectionString);

        var other = new AuthenticationWebApplicationFactory();
        await other.InitializeDatabaseAsync();
        other.Dispose();

        Assert.True(
            await MarkerSurvivesAsync(connectionString),
            "Disposing a web application factory destroyed another test's pooled connection.");
    }

    // A TEMP table exists only on the physical SQLite connection that created it, so it
    // identifies that connection after it went back to the pool.
    private static async Task CreateMarkerOnTheOnlyPooledConnectionAsync(string connectionString)
    {
        await using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
        await connection.OpenAsync();
        await ExecuteAsync(connection, "CREATE TEMP TABLE pool_marker(x);");
    }

    private static async Task<bool> MarkerSurvivesAsync(string connectionString)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM temp.sqlite_master WHERE name = 'pool_marker';";
        return Convert.ToInt64(await command.ExecuteScalarAsync()) == 1;
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
