namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>A normal server start runs the migrate-with-backup step before it takes requests.</summary>
public sealed class StartupMigrationTests
{
    [Fact]
    public async Task Normal_start_backs_up_and_migrates_an_outdated_database_before_the_first_request()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        using var factory = new AuthenticationWebApplicationFactory(databaseDirectory: folder.Path);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(factory.DatabasePath);

        // Starting the host runs Program up to the point where it takes requests.
        _ = factory.Server;

        // No request has been sent yet, and the schema is already current.
        Assert.Equal(
            [MigrationTestDatabase.InitialMigration, MigrationTestDatabase.AuditMigration, MigrationTestDatabase.DriversMigration, MigrationTestDatabase.VehiclesMigration, MigrationTestDatabase.PlateKeyMigration, MigrationTestDatabase.CurrentDriverMigration, MigrationTestDatabase.ClientsMigration, MigrationTestDatabase.CitiesMigration],
            await MigrationTestDatabase.AppliedMigrationsAsync(factory.DatabasePath));
        var backup = Assert.Single(folder.BackupFiles());
        Assert.EndsWith($"-{MigrationTestDatabase.InitialMigration}.db", backup, StringComparison.Ordinal);
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(backup));
        Assert.Equal(1, await MigrationTestDatabase.MarkerRoleCountAsync(backup));
        Assert.Equal(0, await MigrationTestDatabase.TableCountAsync(backup, "AuditEntries"));
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.Contains($"backup written to {backup}", StringComparison.Ordinal));

        using var client = factory.CreateHttpsClient();
        var response = await client.GetAsync("/api/auth/session");
        Assert.True((int)response.StatusCode < 500, $"The first request failed with {response.StatusCode}.");
    }
}
