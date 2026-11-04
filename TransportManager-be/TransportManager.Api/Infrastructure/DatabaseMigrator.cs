using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Api.Infrastructure;

/// <summary>
/// The one migrate-with-backup step used by a normal start, <c>--bootstrap-admin</c>, and
/// <c>--recover-admin</c>. Before pending migrations change a database that already has
/// applied migrations, a consistent copy is written to the <c>pre-migration-backups</c>
/// folder next to the database file. When that copy cannot be made, no migration runs.
/// Migrations are deliberately not wrapped in the SQLite busy retry policy.
/// </summary>
public sealed class DatabaseMigrator(
    AppDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<DatabaseMigrator> logger)
{
    public const string BackupFolderName = "pre-migration-backups";

    /// <summary>Applies pending migrations and returns the names of those applied.</summary>
    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken = default)
    {
        var database = dbContext.Database;
        var pendingMigrations = (await database.GetPendingMigrationsAsync(cancellationToken)).ToList();

        if (pendingMigrations.Count > 0)
        {
            // Empty for a database with no applied migrations, such as the empty database
            // of a first bootstrap: there is nothing to back up.
            var lastAppliedMigration = (await database.GetAppliedMigrationsAsync(cancellationToken))
                .LastOrDefault();
            if (lastAppliedMigration is not null)
            {
                await BackUpAsync(database.GetConnectionString(), lastAppliedMigration, cancellationToken);
            }
        }

        await database.MigrateAsync(cancellationToken);
        return pendingMigrations;
    }

    private async Task BackUpAsync(
        string? connectionString,
        string lastAppliedMigration,
        CancellationToken cancellationToken)
    {
        var databasePath = connectionString is null
            ? null
            : SqliteDatabaseFile.Resolve(connectionString, Directory.GetCurrentDirectory());
        if (databasePath is null)
        {
            logger.LogWarning(
                "Pre-migration database backup skipped because the data source is not a plain file path; "
                + "pending migrations are applied without a backup");
            return;
        }

        // The folder is created by the installation with the service identity's access;
        // the application never creates it.
        var folderPath = Path.Combine(Path.GetDirectoryName(databasePath)!, BackupFolderName);
        if (!Directory.Exists(folderPath))
        {
            throw Fail(folderPath, "missing", exception: null);
        }

        var timestamp = timeProvider.GetUtcNow().UtcDateTime
            .ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var backupPath = Path.Combine(
            folderPath,
            $"{Path.GetFileNameWithoutExtension(databasePath)}-{timestamp}Z-{lastAppliedMigration}.db");

        try
        {
            // CreateNew never overwrites an earlier backup and reports a denied folder.
            await using (new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write))
            {
            }
        }
        catch (UnauthorizedAccessException exception)
        {
            throw Fail(folderPath, "access denied", exception);
        }
        catch (DirectoryNotFoundException exception)
        {
            throw Fail(folderPath, "missing", exception);
        }
        catch (IOException exception)
        {
            throw Fail(folderPath, "the backup file could not be created", exception);
        }

        try
        {
            await using var source = new SqliteConnection(connectionString);
            await source.OpenAsync(cancellationToken);
            await using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString());
            await destination.OpenAsync(cancellationToken);
            source.BackupDatabase(destination);
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            TryDelete(backupPath);
            throw Fail(folderPath, "the backup could not be written", exception);
        }

        logger.LogInformation("Pre-migration database backup written to {BackupPath}", backupPath);
    }

    // The caller logs the returned exception, which carries the cause and its stack trace,
    // together with the consequence; this entry adds the folder and the reason without it.
    private PreMigrationBackupException Fail(string folderPath, string reason, Exception? exception)
    {
        logger.LogError(
            "Pre-migration database backup failed in folder {BackupFolderPath} with reason {Reason}; no migration was applied",
            folderPath,
            reason);
        return new PreMigrationBackupException(
            $"Pre-migration database backup failed in folder {folderPath}: {reason}.",
            exception);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The failure is already reported; a leftover empty file is harmless.
        }
    }
}
