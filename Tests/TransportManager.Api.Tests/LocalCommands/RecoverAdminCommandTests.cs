using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.LocalCommands;
using TransportManager.Api.LocalCommands.Models;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.LocalCommands;

public sealed class RecoverAdminCommandTests
{
    private const string Username = "administrator";
    private const string NotEligibleMessage = "Izabrani nalog nije administrator koji može biti oporavljen.";
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Not_elevated_run_reads_nothing_and_touches_neither_console_nor_database()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        var console = new ScriptedLocalConsole([Username], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);
        var database = new SpyLocalDatabase(environment.Services.GetRequiredService<ILocalDatabase>());

        var exitCode = await CreateCommand(environment, console, isElevated: false, database).ExecuteAsync();

        Assert.NotEqual(0, exitCode);
        Assert.Contains(console.Errors, error => error.Contains("administratorskim pravima", StringComparison.Ordinal));
        Assert.Equal(0, console.LineReadCount);
        Assert.Equal(0, console.SecretReadCount);
        Assert.Equal(0, database.LocateCount);
        Assert.Equal(0, database.MigrationCount);
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        AssertSingleWarning(environment, "NotElevated");
    }

    [Fact]
    public async Task Elevated_run_prints_database_path_recovers_selected_administrator_and_hides_password()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        var console = new ScriptedLocalConsole([Username], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(0, exitCode);
        Assert.Equal(2, console.SecretReadCount);
        var pathLine = Assert.Single(console.Output, line => line.StartsWith("Baza podataka: ", StringComparison.Ordinal));
        Assert.Equal($"Baza podataka: {Path.GetFullPath(environment.DatabasePath)}", pathLine);
        Assert.True(
            console.Output.IndexOf(pathLine) < console.Output.IndexOf("Administratori koji mogu biti oporavljeni:"),
            "The database path must be shown before the account list.");
        Assert.Contains(console.Output, line => line.Contains($"Administrator {Username} je oporavljen", StringComparison.Ordinal));
        Assert.DoesNotContain(RecoveryTestData.RecoveryPassword, console.AllOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(
            RecoveryTestData.RecoveryPassword,
            string.Join(Environment.NewLine, environment.LoggerProvider.Entries),
            StringComparison.Ordinal);

        var after = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        Assert.True(after.IsActive);
        Assert.Null(after.LockoutEnd);
        Assert.True(after.MustChangePassword);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Equal(FakeProcessIdentity.AccountName, entry.ActorName);
    }

    [Fact]
    public async Task List_shows_only_eligible_administrators_sorted_ordinally_with_username_and_status_only()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "zeta", [UserRoles.Administrator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "Alfa", [UserRoles.Administrator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "beta", [UserRoles.Administrator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "visestruki", [UserRoles.Administrator, UserRoles.Operator]);
        var console = new ScriptedLocalConsole([""], []);

        await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(
            ["  Alfa (aktivan)", "  beta (aktivan)", "  zeta (aktivan)"],
            ListedAccounts(console));
        Assert.DoesNotContain("Ime-", console.AllOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("Prezime-", console.AllOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_uses_injected_time_with_exact_lockout_boundaries()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "a-lockout-now", [UserRoles.Administrator], lockoutEnd: Now);
        await RecoveryTestData.SeedUserAsync(environment.Services, "b-lockout-tick", [UserRoles.Administrator], lockoutEnd: Now.AddTicks(1));
        await RecoveryTestData.SeedUserAsync(environment.Services, "c-lockout-null", [UserRoles.Administrator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "d-inactive", [UserRoles.Administrator], isActive: false);
        await RecoveryTestData.SeedUserAsync(
            environment.Services, "e-inactive-locked", [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        var console = new ScriptedLocalConsole([""], []);

        await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(
            [
                "  a-lockout-now (aktivan)",
                "  b-lockout-tick (aktivan, zaključan)",
                "  c-lockout-null (aktivan)",
                "  d-inactive (neaktivan)",
                "  e-inactive-locked (neaktivan, zaključan)"
            ],
            ListedAccounts(console));
    }

    [Fact]
    public async Task Username_lookup_uses_sign_in_normalization()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "petar.admin", [UserRoles.Administrator]);
        var console = new ScriptedLocalConsole(["  PETAR.ADMIN "], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(0, exitCode);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(
            environment.Services, "petar.admin", RecoveryTestData.RecoveryPassword));
        Assert.Equal(1, await RecoveryTestData.CountAsync<ApplicationUser>(environment.Services));
    }

    [Theory]
    [InlineData("nepostojeci")]
    [InlineData("operater")]
    [InlineData("visestruki")]
    [InlineData("")]
    public async Task Ineligible_selection_gets_the_same_message_without_asking_again_or_changing_anything(string typed)
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator], isActive: false);
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator], isActive: false);
        await RecoveryTestData.SeedUserAsync(
            environment.Services, "visestruki", [UserRoles.Administrator, UserRoles.Operator], isActive: false);
        var before = await SnapshotAllAsync(environment);
        var console = new ScriptedLocalConsole([typed], []);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(2, exitCode);
        Assert.Equal([$"{NotEligibleMessage} Oporavak nije izvršen."], console.Errors);
        Assert.Equal(1, console.LineReadCount);
        Assert.Equal(0, console.SecretReadCount);
        Assert.Equal(before, await SnapshotAllAsync(environment));
        Assert.Equal(3, await RecoveryTestData.CountAsync<ApplicationUser>(environment.Services));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        AssertSingleWarning(environment, "NotEligible");
        if (typed.Length > 0)
        {
            Assert.DoesNotContain(
                environment.LoggerProvider.Entries,
                log => log.Contains(typed, StringComparison.Ordinal));
        }
    }

    public enum RaceChange
    {
        AdministratorRoleRemoved,
        SecondRoleAdded
    }

    [Theory]
    [InlineData(RaceChange.AdministratorRoleRemoved)]
    [InlineData(RaceChange.SecondRoleAdded)]
    public async Task Eligibility_change_after_the_list_is_caught_inside_the_transaction(RaceChange change)
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        // Also creates the Operator role used by the second-role case.
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        var console = new ScriptedLocalConsole(
            [Username],
            [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword])
        {
            // After the username was accepted, before the recovery transaction starts.
            OnReadSecret = async secretNumber =>
            {
                if (secretNumber == 2)
                {
                    await ChangeRolesAsync(environment, change);
                }
            }
        };
        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(2, exitCode);
        Assert.Equal(2, console.SecretReadCount);
        Assert.Contains(console.Errors, error => error.StartsWith(NotEligibleMessage, StringComparison.Ordinal));
        var after = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        Assert.False(after.IsActive);
        Assert.NotNull(after.LockoutEnd);
        Assert.False(after.MustChangePassword);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(
            environment.Services, Username, RecoveryTestData.OriginalPassword));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains("with reason NotEligible", StringComparison.Ordinal));
    }

    [Fact]
    public async Task No_administrator_points_to_bootstrap_without_prompting()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        var console = new ScriptedLocalConsole([], []);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(2, exitCode);
        var error = Assert.Single(console.Errors);
        Assert.Contains("Ne postoji nijedan administrator", error, StringComparison.Ordinal);
        Assert.Contains("--bootstrap-admin", error, StringComparison.Ordinal);
        Assert.Equal(0, console.LineReadCount);
        AssertSingleWarning(environment, "NoAdministrators");
    }

    [Fact]
    public async Task Only_multi_role_administrators_is_refused_without_prompting_or_pointing_to_bootstrap()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, "visestruki", [UserRoles.Administrator, UserRoles.Operator]);
        var console = new ScriptedLocalConsole([], []);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(2, exitCode);
        var error = Assert.Single(console.Errors);
        Assert.Contains("Nijedan administrator ne može biti oporavljen", error, StringComparison.Ordinal);
        Assert.DoesNotContain("--bootstrap-admin", error, StringComparison.Ordinal);
        Assert.Equal(0, console.LineReadCount);
        AssertSingleWarning(environment, "NoEligibleAdministrators");
    }

    [Theory]
    [InlineData("Oporavak7#Lozinka", "Oporavak7#Lozinkb", "ne podudaraju", "PasswordConfirmationMismatch")]
    [InlineData("slaba", "slaba", "najmanje 8 znakova", "PasswordPolicyRejected")]
    public async Task Invalid_password_input_changes_nothing(
        string password,
        string confirmation,
        string expectedMessage,
        string expectedReason)
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        var console = new ScriptedLocalConsole([Username], [password, confirmation]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(2, exitCode);
        Assert.Contains(console.Errors, error => error.Contains(expectedMessage, StringComparison.Ordinal));
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains($"with reason {expectedReason}", StringComparison.Ordinal)
                && log.Contains(FakeProcessIdentity.AccountName, StringComparison.Ordinal));
        Assert.DoesNotContain(password, string.Join(Environment.NewLine, environment.LoggerProvider.Entries), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_database_file_is_refused_with_full_path_and_is_not_created()
    {
        await using var environment = await CreateEnvironmentAsync();
        var missingPath = Path.Combine(Path.GetTempPath(), $"transport-manager-missing-{Guid.NewGuid():N}.db");
        var database = new LocalSqliteDatabase($"Data Source={missingPath};Default Timeout=5", environment.Services);
        var console = new ScriptedLocalConsole([], []);

        var exitCode = await CreateCommand(environment, console, database: database).ExecuteAsync();

        Assert.Equal(2, exitCode);
        var error = Assert.Single(console.Errors);
        Assert.Contains(missingPath, error, StringComparison.Ordinal);
        Assert.DoesNotContain("--bootstrap-admin", error, StringComparison.Ordinal);
        Assert.False(File.Exists(missingPath));
        Assert.Equal(0, console.LineReadCount);
        AssertSingleWarning(environment, "DatabaseNotFound");
    }

    [Theory]
    [InlineData("Data Source=:memory:")]
    [InlineData("Data Source=shared;Mode=Memory")]
    [InlineData("Data Source=file:baza.db?mode=rw")]
    public async Task Data_source_that_is_not_a_file_is_refused(string connectionString)
    {
        await using var environment = await CreateEnvironmentAsync();
        var console = new ScriptedLocalConsole([], []);

        var exitCode = await CreateCommand(
            environment,
            console,
            database: new LocalSqliteDatabase(connectionString, environment.Services)).ExecuteAsync();

        Assert.Equal(2, exitCode);
        Assert.Contains("nije putanja do SQLite datoteke", Assert.Single(console.Errors), StringComparison.Ordinal);
        Assert.Equal(0, console.LineReadCount);
        AssertSingleWarning(environment, "UnsupportedDataSource");
    }

    [Fact]
    public async Task Migration_failure_stops_before_any_prompt_or_change()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        var database = new SpyLocalDatabase(
            environment.Services.GetRequiredService<ILocalDatabase>(),
            failMigration: true);
        var console = new ScriptedLocalConsole([Username], []);

        var exitCode = await CreateCommand(environment, console, database: database).ExecuteAsync();

        Assert.NotEqual(0, exitCode);
        Assert.Contains("Ažuriranje šeme baze podataka nije uspelo", Assert.Single(console.Errors), StringComparison.Ordinal);
        Assert.Equal(0, console.LineReadCount);
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains("with reason MigrationFailed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Database_without_the_audit_migration_is_migrated_and_recovered()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await using var environment = await CreateEnvironmentAsync(folder.Path);
        await environment.Services.GetRequiredService<AppDbContext>()
            .GetService<IMigrator>()
            .MigrateAsync("20260930195404_InitialIdentitySchema");
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator]);
        var console = new ScriptedLocalConsole([Username], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(0, exitCode);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Single(
            environment.LoggerProvider.Entries,
            log => log.Contains("Applied pending database migrations", StringComparison.Ordinal)
                && log.Contains("AddAuditEntries", StringComparison.Ordinal));
        // The shared migrate-with-backup step copied the database before migrating it.
        var backup = Assert.Single(folder.BackupFiles());
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(backup));
    }

    [Fact]
    public async Task Backup_failure_ends_the_command_before_any_prompt_without_migrating_or_changing_accounts()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: false);
        await using var environment = await CreateEnvironmentAsync(folder.Path);
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false);
        await environment.Services.GetRequiredService<AppDbContext>()
            .GetService<IMigrator>()
            .MigrateAsync(MigrationTestDatabase.InitialMigration);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        var console = new ScriptedLocalConsole([Username], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.NotEqual(0, exitCode);
        Assert.Contains("Ažuriranje šeme baze podataka nije uspelo", Assert.Single(console.Errors), StringComparison.Ordinal);
        Assert.Equal(0, console.LineReadCount);
        Assert.Equal(0, console.SecretReadCount);
        Assert.DoesNotContain("Administratori koji mogu biti oporavljeni:", console.Output);
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Equal(
            [MigrationTestDatabase.InitialMigration],
            await MigrationTestDatabase.AppliedMigrationsAsync(environment.DatabasePath));
        Assert.False(Directory.Exists(folder.BackupFolderPath));
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains($"in folder {folder.BackupFolderPath} with reason missing", StringComparison.Ordinal));
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains("with reason MigrationFailed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Backup_failure_with_an_underlying_exception_logs_that_exception_once()
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            // root ignores Unix folder permissions, so the denial cannot be set up there.
            return;
        }

        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await using var environment = await CreateEnvironmentAsync(folder.Path);
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator]);
        await environment.Services.GetRequiredService<AppDbContext>()
            .GetService<IMigrator>()
            .MigrateAsync(MigrationTestDatabase.InitialMigration);
        folder.DenyWritingBackups();
        var console = new ScriptedLocalConsole([Username], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(1, exitCode);
        Assert.Contains("Ažuriranje šeme baze podataka nije uspelo", Assert.Single(console.Errors), StringComparison.Ordinal);
        Assert.Equal(0, console.LineReadCount);
        Assert.Equal(
            [MigrationTestDatabase.InitialMigration],
            await MigrationTestDatabase.AppliedMigrationsAsync(environment.DatabasePath));
        Assert.Contains(
            environment.LoggerProvider.Records,
            record => record.Level == LogLevel.Error
                && record.Message.Contains($"in folder {folder.BackupFolderPath} with reason access denied", StringComparison.Ordinal));
        Assert.Contains(
            environment.LoggerProvider.Records,
            record => record.Level == LogLevel.Error
                && record.Message.Contains("with reason MigrationFailed", StringComparison.Ordinal));
        // The stack trace of the denial appears in exactly one log entry.
        Assert.Single(
            environment.LoggerProvider.Records,
            record => ExceptionChain(record.Exception).Any(exception => exception is UnauthorizedAccessException));
    }

    [Fact]
    public async Task Migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator]);
        var database = new SpyLocalDatabase(
            environment.Services.GetRequiredService<ILocalDatabase>(),
            failMigration: true);
        var console = new ScriptedLocalConsole([Username], []);

        var exitCode = await CreateCommand(environment, console, database: database).ExecuteAsync();

        Assert.Equal(1, exitCode);
        var logged = Assert.Single(environment.LoggerProvider.Records, record => record.Exception is not null);
        Assert.Equal(LogLevel.Error, logged.Level);
        Assert.Contains("with reason MigrationFailed", logged.Message, StringComparison.Ordinal);
        Assert.Equal(SpyLocalDatabase.InjectedFailureMessage, Assert.IsType<InvalidOperationException>(logged.Exception).Message);
    }

    [Fact]
    public async Task Up_to_date_database_applies_and_logs_no_migration()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator]);
        var console = new ScriptedLocalConsole([Username], [RecoveryTestData.RecoveryPassword, RecoveryTestData.RecoveryPassword]);

        var exitCode = await CreateCommand(environment, console).ExecuteAsync();

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain(
            environment.LoggerProvider.Entries,
            log => log.Contains("Applied pending database migrations", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Production_registrations_use_the_real_process_checks()
    {
        await using var environment = await TestEnvironment.CreateAsync();

        Assert.IsType<ProcessElevation>(environment.Services.GetRequiredService<IProcessElevation>());
        Assert.IsType<ProcessIdentity>(environment.Services.GetRequiredService<IProcessIdentity>());
        Assert.IsType<LocalSqliteDatabase>(environment.Services.GetRequiredService<ILocalDatabase>());
        Assert.IsType<SystemLocalConsole>(environment.Services.GetRequiredService<ILocalConsole>());
        Assert.NotNull(environment.Services.GetRequiredService<RecoverAdminCommand>());
    }

    private static Task<TestEnvironment> CreateEnvironmentAsync(string? databaseDirectory = null) =>
        TestEnvironment.CreateAsync(
            configureServices: services => services.AddSingleton<TimeProvider>(new MutableTimeProvider(Now)),
            databaseDirectory: databaseDirectory);

    private static RecoverAdminCommand CreateCommand(
        TestEnvironment environment,
        ScriptedLocalConsole console,
        bool isElevated = true,
        ILocalDatabase? database = null) =>
        new(
            new FakeProcessElevation(isElevated),
            new FakeProcessIdentity(),
            database ?? environment.Services.GetRequiredService<ILocalDatabase>(),
            environment.Services.GetRequiredService<IAdministratorRecoveryService>(),
            console,
            environment.Services.GetRequiredService<ILogger<RecoverAdminCommand>>());

    private static string[] ListedAccounts(ScriptedLocalConsole console) =>
        console.Output.Where(line => line.StartsWith("  ", StringComparison.Ordinal)).ToArray();

    private static void AssertSingleWarning(TestEnvironment environment, string reason)
    {
        var entry = Assert.Single(
            environment.LoggerProvider.Entries,
            log => log.Contains("Administrator recovery refused", StringComparison.Ordinal));
        Assert.Contains($"with reason {reason}", entry, StringComparison.Ordinal);
        Assert.Contains(FakeProcessIdentity.AccountName, entry, StringComparison.Ordinal);
    }

    private static async Task<List<AccountSnapshot>> SnapshotAllAsync(TestEnvironment environment) =>
    [
        await RecoveryTestData.SnapshotAsync(environment.Services, Username),
        await RecoveryTestData.SnapshotAsync(environment.Services, "operater"),
        await RecoveryTestData.SnapshotAsync(environment.Services, "visestruki")
    ];

    private static async Task ChangeRolesAsync(TestEnvironment environment, RaceChange change)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(Username);
        Assert.NotNull(user);
        var result = change == RaceChange.AdministratorRoleRemoved
            ? await userManager.RemoveFromRoleAsync(user, UserRoles.Administrator)
            : await userManager.AddToRoleAsync(user, UserRoles.Operator);
        Assert.True(result.Succeeded);
    }

    private static IEnumerable<Exception> ExceptionChain(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }

    private sealed class SpyLocalDatabase(ILocalDatabase inner, bool failMigration = false) : ILocalDatabase
    {
        public const string InjectedFailureMessage = "Injected migration failure.";

        public int LocateCount { get; private set; }

        public int MigrationCount { get; private set; }

        public LocalDatabaseFile Locate()
        {
            LocateCount++;
            return inner.Locate();
        }

        public Task<IReadOnlyList<string>> ApplyPendingMigrationsAsync(CancellationToken cancellationToken = default)
        {
            MigrationCount++;
            return failMigration
                ? throw new InvalidOperationException(InjectedFailureMessage)
                : inner.ApplyPendingMigrationsAsync(cancellationToken);
        }
    }
}
