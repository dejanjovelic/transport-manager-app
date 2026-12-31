using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>The migrate-with-backup step shared by a normal start and both local commands.</summary>
public sealed class DatabaseMigrationTests
{
    // Single-digit month, day, hour, minute, and second show the zero padding of the name.
    private static readonly DateTimeOffset Now = new(2026, 1, 4, 8, 5, 9, TimeSpan.Zero);

    [Fact]
    public async Task Pending_migration_writes_a_named_backup_of_the_old_database_and_then_migrates()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        var applied = await MigrateAsync(services);

        Assert.Equal([MigrationTestDatabase.AuditMigration, MigrationTestDatabase.DriversMigration, MigrationTestDatabase.VehiclesMigration, MigrationTestDatabase.PlateKeyMigration, MigrationTestDatabase.CurrentDriverMigration, MigrationTestDatabase.ClientsMigration, MigrationTestDatabase.CitiesMigration], applied);
        var backup = Assert.Single(folder.BackupFiles());
        Assert.Equal(
            Path.Combine(
                folder.BackupFolderPath,
                $"transport-manager-20260104-080509Z-{MigrationTestDatabase.InitialMigration}.db"),
            backup);
        // The backup is a SQLite database with the pre-migration schema and data.
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(backup));
        Assert.Equal(0, await MigrationTestDatabase.TableCountAsync(backup, "AuditEntries"));
        Assert.Equal(1, await MigrationTestDatabase.MarkerRoleCountAsync(backup));
        // The database itself is migrated and keeps its data.
        Assert.Equal(
            [MigrationTestDatabase.InitialMigration, MigrationTestDatabase.AuditMigration, MigrationTestDatabase.DriversMigration, MigrationTestDatabase.VehiclesMigration, MigrationTestDatabase.PlateKeyMigration, MigrationTestDatabase.CurrentDriverMigration, MigrationTestDatabase.ClientsMigration, MigrationTestDatabase.CitiesMigration],
            await MigrationTestDatabase.AppliedMigrationsAsync(folder.DatabasePath));
        Assert.Equal(1, await MigrationTestDatabase.MarkerRoleCountAsync(folder.DatabasePath));

        var information = Assert.Single(logs.Entries, entry => entry.Message.Contains("backup written", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, information.Level);
        Assert.Contains(backup, information.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(logs.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Up_to_date_database_creates_no_backup()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        await MigrationTestDatabase.MigrateToAsync(
            MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath),
            MigrationTestDatabase.CitiesMigration);
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        var applied = await MigrateAsync(services);

        Assert.Empty(applied);
        Assert.Empty(folder.BackupFiles());
        Assert.DoesNotContain(logs.Entries, entry => entry.Message.Contains("backup", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Database_without_applied_migrations_is_migrated_without_a_backup_or_the_folder()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: false);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        // Reverting every migration leaves an existing file with an empty history.
        await MigrationTestDatabase.MigrateToAsync(
            MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath),
            Microsoft.EntityFrameworkCore.Migrations.Migration.InitialDatabase);
        Assert.Empty(await MigrationTestDatabase.AppliedMigrationsAsync(folder.DatabasePath));
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        var applied = await MigrateAsync(services);

        Assert.Equal([MigrationTestDatabase.InitialMigration, MigrationTestDatabase.AuditMigration, MigrationTestDatabase.DriversMigration, MigrationTestDatabase.VehiclesMigration, MigrationTestDatabase.PlateKeyMigration, MigrationTestDatabase.CurrentDriverMigration, MigrationTestDatabase.ClientsMigration, MigrationTestDatabase.CitiesMigration], applied);
        Assert.Equal(1, await MigrationTestDatabase.TableCountAsync(folder.DatabasePath, "AuditEntries"));
        Assert.Equal(1, await MigrationTestDatabase.TableCountAsync(folder.DatabasePath, "Drivers"));
        Assert.False(Directory.Exists(folder.BackupFolderPath));
        Assert.DoesNotContain(logs.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Missing_database_file_is_created_and_migrated_without_a_backup()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: false);
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        await MigrateAsync(services);

        Assert.Equal(1, await MigrationTestDatabase.TableCountAsync(folder.DatabasePath, "AuditEntries"));
        Assert.False(Directory.Exists(folder.BackupFolderPath));
    }

    [Fact]
    public async Task Data_source_that_is_not_a_file_skips_the_backup_logs_the_skip_and_migrates()
    {
        // A shared in-memory database lives while one connection to it stays open.
        var connectionString = $"Data Source=tm-migration-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        await using var keepAlive = new SqliteConnection(connectionString);
        await keepAlive.OpenAsync();
        await MigrationTestDatabase.MigrateToAsync(connectionString, MigrationTestDatabase.InitialMigration);
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(connectionString, logs);

        var applied = await MigrateAsync(services);

        Assert.Equal([MigrationTestDatabase.AuditMigration, MigrationTestDatabase.DriversMigration, MigrationTestDatabase.VehiclesMigration, MigrationTestDatabase.PlateKeyMigration, MigrationTestDatabase.CurrentDriverMigration, MigrationTestDatabase.ClientsMigration, MigrationTestDatabase.CitiesMigration], applied);
        await using var command = keepAlive.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'AuditEntries';";
        Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync()));
        var skip = Assert.Single(logs.Entries, entry => entry.Level >= LogLevel.Information
            && entry.Message.Contains("backup", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(LogLevel.Warning, skip.Level);
        Assert.Contains("backup skipped", skip.Message, StringComparison.Ordinal);
        Assert.Contains("not a plain file path", skip.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_backup_folder_applies_no_migration_logs_the_full_folder_path_and_never_creates_it()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: false);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        await Assert.ThrowsAsync<PreMigrationBackupException>(() =>
            MigrateAsync(services));

        await AssertNotMigratedAsync(folder);
        Assert.False(Directory.Exists(folder.BackupFolderPath));
        AssertSingleBackupError(logs, folder.BackupFolderPath, "missing");
    }

    [Fact]
    public async Task Backup_folder_without_write_access_applies_no_migration_and_logs_access_denied()
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            // root ignores Unix folder permissions, so the denial cannot be set up there.
            return;
        }

        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        folder.DenyWritingBackups();
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        await Assert.ThrowsAsync<PreMigrationBackupException>(() =>
            MigrateAsync(services));

        await AssertNotMigratedAsync(folder);
        Assert.Empty(folder.BackupFiles());
        AssertSingleBackupError(logs, folder.BackupFolderPath, "access denied");
    }

    [Fact]
    public async Task Existing_backup_with_the_same_name_is_not_overwritten_and_nothing_is_migrated()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        var existing = Path.Combine(
            folder.BackupFolderPath,
            $"transport-manager-20260104-080509Z-{MigrationTestDatabase.InitialMigration}.db");
        await File.WriteAllTextAsync(existing, "earlier backup");
        var logs = new LevelLoggerProvider();
        await using var services = CreateServices(MigrationTestDatabase.UnpooledConnectionString(folder.DatabasePath), logs);

        await Assert.ThrowsAsync<PreMigrationBackupException>(() =>
            MigrateAsync(services));

        Assert.Equal("earlier backup", await File.ReadAllTextAsync(existing));
        await AssertNotMigratedAsync(folder);
        AssertSingleBackupError(logs, folder.BackupFolderPath, "the backup file could not be created");
    }

    private static async Task<IReadOnlyList<string>> MigrateAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.MigrateDatabaseAsync();
    }

    private static async Task AssertNotMigratedAsync(MigrationTestFolder folder)
    {
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(folder.DatabasePath));
        Assert.Equal(0, await MigrationTestDatabase.TableCountAsync(folder.DatabasePath, "AuditEntries"));
    }

    private static void AssertSingleBackupError(LevelLoggerProvider logs, string folderPath, string reason)
    {
        var error = Assert.Single(logs.Entries, entry => entry.Level >= LogLevel.Error);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Contains($"in folder {folderPath} ", error.Message, StringComparison.Ordinal);
        Assert.Contains($"with reason {reason}", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(logs.Entries, entry => entry.Message.Contains("backup written", StringComparison.Ordinal));
    }

    private static ServiceProvider CreateServices(string connectionString, LevelLoggerProvider logs)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
        services.AddTransportManager(configuration);
        services.AddSingleton<TimeProvider>(new MutableTimeProvider(Now));
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed record LogEntry(LogLevel Level, string Message);

    private sealed class LevelLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> entries = new();

        // EF Core's own command and migration messages are not part of these assertions.
        public IReadOnlyCollection<LogEntry> Entries => entries.ToArray();

        public ILogger CreateLogger(string categoryName) =>
            categoryName == typeof(DatabaseMigrator).FullName ? new Logger(entries) : NullLogger.Instance;

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                entries.Enqueue(new LogEntry(logLevel, formatter(state, exception)));
        }

        private sealed class NullLogger : ILogger
        {
            public static readonly NullLogger Instance = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => false;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
            }
        }
    }
}
