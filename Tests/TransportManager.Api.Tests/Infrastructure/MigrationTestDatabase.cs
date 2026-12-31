using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TransportManager.Api.Infrastructure;

namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>
/// Creates and inspects SQLite files for migrate-with-backup tests. Every connection here is
/// unpooled, so no handle keeps a test's folder from being deleted.
/// </summary>
internal static class MigrationTestDatabase
{
    public const string InitialMigration = "20260930195404_InitialIdentitySchema";
    public const string AuditMigration = "20261019191007_AddAuditEntries";
    public const string DriversMigration = "20261120115904_AddDrivers";
    public const string VehiclesMigration = "20261212201735_AddVehicles";
    public const string PlateKeyMigration = "20261214164055_AddVehiclePlateKey";
    public const string CurrentDriverMigration = "20261216092816_AddVehicleCurrentDriver";
    public const string ClientsMigration = "20261226075628_AddClients";
    public const string CitiesMigration = "20261229205618_AddCities";
    public const string MarkerRoleName = "PreMigrationMarker";

    /// <summary>
    /// Creates a database at the first migration, behind the current model,
    /// with one marker row that a backup must carry.
    /// </summary>
    public static async Task CreateAtInitialSchemaAsync(string databasePath)
    {
        await MigrateToAsync(UnpooledConnectionString(databasePath), InitialMigration);
        await ExecuteAsync(
            databasePath,
            $"INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp) "
            + $"VALUES ('marker', '{MarkerRoleName}', '{MarkerRoleName.ToUpperInvariant()}', 'stamp');");
    }

    /// <summary>Creates a database with every migration applied and no rows.</summary>
    public static async Task CreateAtCurrentSchemaAsync(string databasePath)
    {
        await using var dbContext = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(UnpooledConnectionString(databasePath)).Options);
        await dbContext.Database.MigrateAsync();
    }

    /// <summary>
    /// Makes every insert into <c>AspNetRoles</c> fail, so a production seed that has to
    /// create a role fails with a non-busy error.
    /// </summary>
    public static Task BlockRoleInsertsAsync(string databasePath) =>
        ExecuteAsync(
            databasePath,
            "CREATE TRIGGER BlockRoleInserts BEFORE INSERT ON AspNetRoles "
            + "BEGIN SELECT RAISE(ABORT, 'Role inserts are blocked by the test.'); END;");

    public static Task InsertRoleAsync(string databasePath, string id, string name, string concurrencyStamp) =>
        ExecuteAsync(
            databasePath,
            "INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp) "
            + $"VALUES ('{id}', '{name}', '{name.ToUpperInvariant()}', '{concurrencyStamp}');");

    /// <summary>Every role as <c>Id|Name|NormalizedName|ConcurrencyStamp</c>, sorted by name.</summary>
    public static async Task<List<string>> RolesAsync(string databasePath)
    {
        await using var connection = await OpenAsync(databasePath);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT Id || '|' || Name || '|' || NormalizedName || '|' || ConcurrencyStamp "
            + "FROM AspNetRoles ORDER BY Name;";
        await using var reader = await command.ExecuteReaderAsync();
        var roles = new List<string>();
        while (await reader.ReadAsync())
        {
            roles.Add(reader.GetString(0));
        }

        return roles;
    }

    public static async Task<List<string>> RoleNamesAsync(string databasePath) =>
        (await RolesAsync(databasePath)).Select(role => role.Split('|')[1]).ToList();

    public static async Task MigrateToAsync(string connectionString, string targetMigration)
    {
        await using var dbContext = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options);
        await dbContext.GetService<IMigrator>().MigrateAsync(targetMigration);
    }

    public static async Task<List<string>> AppliedMigrationsAsync(string databasePath)
    {
        await using var connection = await OpenAsync(databasePath);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId;";
        await using var reader = await command.ExecuteReaderAsync();
        var migrations = new List<string>();
        while (await reader.ReadAsync())
        {
            migrations.Add(reader.GetString(0));
        }

        return migrations;
    }

    public static Task InsertVehicleStatusAsync(string databasePath, int id, string code) =>
        ExecuteAsync(databasePath, $"INSERT INTO VehicleStatuses (Id, Code) VALUES ({id}, '{code}');");

    /// <summary>Every vehicle status as <c>Id|Code</c>, sorted by code.</summary>
    public static async Task<List<string>> VehicleStatusesAsync(string databasePath)
    {
        await using var connection = await OpenAsync(databasePath);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id || '|' || Code FROM VehicleStatuses ORDER BY Code;";
        await using var reader = await command.ExecuteReaderAsync();
        var statuses = new List<string>();
        while (await reader.ReadAsync())
        {
            statuses.Add(reader.GetString(0));
        }

        return statuses;
    }

    public static async Task<List<string>> VehicleStatusCodesAsync(string databasePath) =>
        (await VehicleStatusesAsync(databasePath)).Select(status => status.Split('|')[1]).ToList();

    public static Task InsertCountryAsync(string databasePath, int id, string code, string name) =>
        ExecuteAsync(databasePath, $"INSERT INTO Countries (Id, Code, Name) VALUES ({id}, '{code}', '{name}');");

    /// <summary>Every country as <c>Id|Code|Name</c>, sorted by code.</summary>
    public static async Task<List<string>> CountriesAsync(string databasePath)
    {
        await using var connection = await OpenAsync(databasePath);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id || '|' || Code || '|' || Name FROM Countries ORDER BY Code;";
        await using var reader = await command.ExecuteReaderAsync();
        var countries = new List<string>();
        while (await reader.ReadAsync())
        {
            countries.Add(reader.GetString(0));
        }

        return countries;
    }

    public static Task<long> TableCountAsync(string databasePath, string table) =>
        ScalarAsync(databasePath, $"SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = '{table}';");

    public static Task<long> MarkerRoleCountAsync(string databasePath) =>
        ScalarAsync(databasePath, $"SELECT count(*) FROM AspNetRoles WHERE Name = '{MarkerRoleName}';");

    public static Task<long> UserCountAsync(string databasePath) =>
        ScalarAsync(databasePath, "SELECT count(*) FROM AspNetUsers;");

    public static string UnpooledConnectionString(string databasePath) =>
        $"Data Source={databasePath};Default Timeout=5;Pooling=False";

    private static async Task<long> ScalarAsync(string databasePath, string sql)
    {
        await using var connection = await OpenAsync(databasePath);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task ExecuteAsync(string databasePath, string sql)
    {
        await using var connection = await OpenAsync(databasePath);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<SqliteConnection> OpenAsync(string databasePath)
    {
        // ReadWrite, never ReadWriteCreate: inspecting a missing file must fail, not create it.
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString());
        await connection.OpenAsync();
        return connection;
    }
}

/// <summary>A temporary folder owned by one test, optionally with the backup folder.</summary>
internal sealed class MigrationTestFolder : IDisposable
{
    private bool writeDenied;

    public MigrationTestFolder(bool withBackupFolder)
    {
        Directory.CreateDirectory(Path);
        if (withBackupFolder)
        {
            Directory.CreateDirectory(BackupFolderPath);
        }
    }

    public string Path { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(),
        $"tm-migration-{Guid.NewGuid():N}");

    public string BackupFolderPath => System.IO.Path.Combine(Path, DatabaseMigrator.BackupFolderName);

    public string DatabasePath => System.IO.Path.Combine(Path, "transport-manager.db");

    public string[] BackupFiles() => Directory.GetFiles(BackupFolderPath);

    /// <summary>Denies creating files in the backup folder to the current user.</summary>
    public void DenyWritingBackups()
    {
        if (OperatingSystem.IsWindows())
        {
            ChangeWindowsDenyRule(add: true);
        }
        else
        {
            File.SetUnixFileMode(BackupFolderPath, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        writeDenied = true;
    }

    public void Dispose()
    {
        if (writeDenied)
        {
            if (OperatingSystem.IsWindows())
            {
                ChangeWindowsDenyRule(add: false);
            }
            else
            {
                File.SetUnixFileMode(
                    BackupFolderPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Directory.Delete(Path, recursive: true);
    }

    [SupportedOSPlatform("windows")]
    private void ChangeWindowsDenyRule(bool add)
    {
        var folder = new DirectoryInfo(BackupFolderPath);
        var security = folder.GetAccessControl();
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories,
            AccessControlType.Deny);
        if (add)
        {
            security.AddAccessRule(rule);
        }
        else
        {
            security.RemoveAccessRule(rule);
        }

        folder.SetAccessControl(security);
    }
}
