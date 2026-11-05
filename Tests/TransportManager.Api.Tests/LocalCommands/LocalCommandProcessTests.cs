using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TransportManager.Api.Domain;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.LocalCommands;

/// <summary>
/// Runs the built application as a separate, non-interactive process. These tests never
/// need elevation: a rejected command line or a refused recovery must exit on its own
/// without starting the web server or creating a database.
/// </summary>
public sealed class LocalCommandProcessTests
{
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Recover_command_writes_serbian_characters_as_utf8()
    {
        using var workingDirectory = new TemporaryDirectory();
        var missingDatabase = System.IO.Path.Combine(workingDirectory.Path, "transport-manager.db");

        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            ["--recover-admin"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={missingDatabase};Default Timeout=5"
            });

        Assert.Equal(2, outcome.ExitCode);
        // Not elevated: "... Oporavak nije izvršen."; elevated: "Baza podataka nije pronađena: ...".
        Assert.Contains(
            Environment.IsPrivilegedProcess ? "nije pronađena" : "nije izvršen",
            outcome.StandardError,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bootstrap_command_writes_serbian_characters_as_utf8()
    {
        using var workingDirectory = new TemporaryDirectory();
        await using var environment = await TestEnvironment.CreateAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "administrator", [UserRoles.Administrator]);

        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            ["--bootstrap-admin"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = environment.ConnectionString
            });

        Assert.Equal(2, outcome.ExitCode);
        Assert.Contains("Administrator već postoji", outcome.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mistyped_command_exits_with_a_message_without_starting_the_server()
    {
        using var workingDirectory = new TemporaryDirectory();

        var outcome = await RunApplicationAsync(workingDirectory.Path, ["--bootstrap-admn"]);

        Assert.Equal(2, outcome.ExitCode);
        Assert.Contains("--bootstrap-admn", outcome.StandardError, StringComparison.Ordinal);
        Assert.Contains("Veb server nije pokrenut", outcome.StandardError, StringComparison.Ordinal);
        workingDirectory.AssertNoDatabaseFiles();
    }

    [Fact]
    public async Task Single_dash_switch_is_rejected_instead_of_crashing_with_the_argument_in_the_log()
    {
        using var workingDirectory = new TemporaryDirectory();

        var outcome = await RunApplicationAsync(workingDirectory.Path, ["-recover-admin=Tajna1!x"]);

        Assert.Equal(2, outcome.ExitCode);
        Assert.Contains("Nepoznat ili neispravan argument", outcome.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("FormatException", outcome.StandardOutput + outcome.StandardError, StringComparison.Ordinal);
        workingDirectory.AssertNoDatabaseFiles();
    }

    [Fact]
    public async Task Rejected_argument_value_reaches_neither_standard_output_nor_the_log_file()
    {
        using var workingDirectory = new TemporaryDirectory();
        const string Secret = "Tajna1!x";
        var logsBefore = SnapshotLogFiles();

        var outcome = await RunApplicationAsync(workingDirectory.Path, [$"--recover-admn={Secret}"]);

        Assert.Equal(2, outcome.ExitCode);
        // The Serilog console sink writes the same events to standard output as to the file.
        Assert.Contains("Command-line arguments rejected", outcome.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, outcome.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("--recover-admn=", outcome.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, outcome.StandardError, StringComparison.Ordinal);

        var loggedByThisRun = ReadLogTextWrittenSince(logsBefore);
        Assert.Contains(
            loggedByThisRun.Split('\n'),
            line => line.Contains("Command-line arguments rejected", StringComparison.Ordinal)
                && line.Contains("MistypedLocalCommand", StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, loggedByThisRun, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Recover_command_with_another_argument_is_rejected_without_echoing_it()
    {
        using var workingDirectory = new TemporaryDirectory();

        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            ["--recover-admin", "--password=Tajna1!x"]);

        Assert.Equal(2, outcome.ExitCode);
        Assert.Contains("mora biti jedini argument", outcome.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("Tajna1!x", outcome.StandardOutput + outcome.StandardError, StringComparison.Ordinal);
        workingDirectory.AssertNoDatabaseFiles();
    }

    [Fact]
    public async Task Recover_command_refuses_without_prompting_starting_the_server_or_creating_a_database()
    {
        using var workingDirectory = new TemporaryDirectory();
        var missingDatabase = System.IO.Path.Combine(workingDirectory.Path, "transport-manager.db");

        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            ["--recover-admin"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={missingDatabase};Default Timeout=5"
            });

        Assert.Equal(2, outcome.ExitCode);
        if (Environment.IsPrivilegedProcess)
        {
            // An elevated test runner passes the elevation check and stops at the missing file.
            Assert.Contains(missingDatabase, outcome.StandardError, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("administratorskim pravima", outcome.StandardError, StringComparison.Ordinal);
            Assert.DoesNotContain("Baza podataka:", outcome.StandardOutput, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Korisničko ime", outcome.StandardOutput, StringComparison.Ordinal);
        workingDirectory.AssertNoDatabaseFiles();
    }

    [Fact]
    public async Task Normal_start_with_a_missing_backup_folder_logs_the_folder_and_exits_without_serving()
    {
        using var workingDirectory = new TemporaryDirectory();
        var databasePath = System.IO.Path.Combine(workingDirectory.Path, "transport-manager.db");
        var backupFolder = System.IO.Path.Combine(workingDirectory.Path, "pre-migration-backups");
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(databasePath);

        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            [],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={databasePath};Default Timeout=5"
            });

        Assert.Equal(1, outcome.ExitCode);
        Assert.Contains(
            outcome.StandardOutput.Split('\n'),
            line => line.Contains(" ERR] ", StringComparison.Ordinal)
                && line.Contains($"in folder {backupFolder} with reason missing", StringComparison.Ordinal));
        Assert.Contains("the server was not started", outcome.StandardOutput, StringComparison.Ordinal);
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(databasePath));
        Assert.False(Directory.Exists(backupFolder));
    }

    [Fact]
    public async Task Bootstrap_command_with_a_missing_backup_folder_exits_without_prompting_or_creating_an_account()
    {
        using var workingDirectory = new TemporaryDirectory();
        var databasePath = System.IO.Path.Combine(workingDirectory.Path, "transport-manager.db");
        var backupFolder = System.IO.Path.Combine(workingDirectory.Path, "pre-migration-backups");
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(databasePath);

        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            ["--bootstrap-admin"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={databasePath};Default Timeout=5"
            });

        Assert.NotEqual(0, outcome.ExitCode);
        Assert.Contains($"in folder {backupFolder} with reason missing", outcome.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("Korisničko ime", outcome.StandardOutput, StringComparison.Ordinal);
        Assert.Equal(0, await MigrationTestDatabase.UserCountAsync(databasePath));
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(databasePath));
        Assert.False(Directory.Exists(backupFolder));
    }

    [Theory]
    [InlineData(new string[0], "the server was not started")]
    [InlineData(new[] { "--bootstrap-admin" }, "the administrator bootstrap was not run")]
    public async Task Backup_failure_with_an_underlying_exception_logs_that_exception_once(
        string[] arguments,
        string consequence)
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            // root ignores Unix folder permissions, so the denial cannot be set up there.
            return;
        }

        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await MigrationTestDatabase.CreateAtInitialSchemaAsync(folder.DatabasePath);
        folder.DenyWritingBackups();

        var outcome = await RunApplicationAsync(
            folder.Path,
            arguments,
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={folder.DatabasePath};Default Timeout=5"
            });

        Assert.Equal(1, outcome.ExitCode);
        var lines = outcome.StandardOutput.Split('\n');
        Assert.Contains(
            lines,
            line => line.Contains(" ERR] ", StringComparison.Ordinal)
                && line.Contains($"in folder {folder.BackupFolderPath} with reason access denied", StringComparison.Ordinal));
        Assert.Contains(
            lines,
            line => line.Contains(" ERR] ", StringComparison.Ordinal)
                && line.Contains(consequence, StringComparison.Ordinal));
        // The Serilog console sink writes each logged exception with its stack trace; the
        // denial must appear in exactly one of them.
        Assert.Equal(1, CountOccurrences(outcome.StandardOutput, nameof(UnauthorizedAccessException)));
        Assert.DoesNotContain("Korisničko ime", outcome.StandardOutput, StringComparison.Ordinal);
        Assert.Equal([MigrationTestDatabase.InitialMigration], await MigrationTestDatabase.AppliedMigrationsAsync(folder.DatabasePath));
    }

    [Fact]
    public async Task Normal_start_migration_failure_that_is_not_a_backup_failure_logs_its_exception_at_error()
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await File.WriteAllTextAsync(folder.DatabasePath, "This file is not a SQLite database.");

        var outcome = await RunApplicationAsync(
            folder.Path,
            [],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={folder.DatabasePath};Default Timeout=5"
            });

        Assert.Equal(1, outcome.ExitCode);
        var output = outcome.StandardOutput;
        var failure = output.IndexOf("Database migration failed; the server was not started", StringComparison.Ordinal);
        Assert.True(failure >= 0, output);
        Assert.Contains(" ERR] ", output[output.LastIndexOf('\n', failure)..failure], StringComparison.Ordinal);
        // The exception follows the message line of the same entry.
        Assert.Contains("SqliteException", output[failure..], StringComparison.Ordinal);
        Assert.Empty(folder.BackupFiles());
    }

    [Theory]
    [InlineData(new string[0], "the server was not started")]
    [InlineData(new[] { "--bootstrap-admin" }, "the administrator bootstrap was not run")]
    public async Task Production_seed_failure_is_logged_at_error_and_exits_before_any_account_is_read(
        string[] arguments,
        string consequence)
    {
        using var folder = new MigrationTestFolder(withBackupFolder: true);
        await MigrationTestDatabase.CreateAtCurrentSchemaAsync(folder.DatabasePath);
        await MigrationTestDatabase.BlockRoleInsertsAsync(folder.DatabasePath);

        var outcome = await RunApplicationAsync(
            folder.Path,
            arguments,
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={folder.DatabasePath};Default Timeout=5"
            });

        Assert.Equal(1, outcome.ExitCode);
        var output = outcome.StandardOutput;
        var failure = output.IndexOf($"Production seed failed; {consequence}", StringComparison.Ordinal);
        Assert.True(failure >= 0, output);
        Assert.Contains(" ERR] ", output[output.LastIndexOf('\n', failure)..failure], StringComparison.Ordinal);
        // The exception follows the message line of the same entry. The application logs the
        // failure once; EF Core's own Error entries for the failed save also appear above it.
        Assert.Contains("Role inserts are blocked by the test.", output[failure..], StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(output, "Production seed failed"));
        // An account read would prompt for the username or report an existing administrator.
        Assert.DoesNotContain("Korisničko ime", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Administrator već postoji", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Administrator bootstrap", output, StringComparison.Ordinal);
        Assert.Equal(0, await MigrationTestDatabase.UserCountAsync(folder.DatabasePath));
        Assert.Empty(await MigrationTestDatabase.RolesAsync(folder.DatabasePath));
    }

    [Fact]
    public async Task Bootstrap_command_on_an_empty_database_seeds_the_three_roles_before_prompting()
    {
        using var workingDirectory = new TemporaryDirectory();
        var databasePath = System.IO.Path.Combine(workingDirectory.Path, "transport-manager.db");

        // Standard input is closed, so the command stops at the hidden password prompt (a
        // redirected console cannot read keys); the seed has already run by then.
        var outcome = await RunApplicationAsync(
            workingDirectory.Path,
            ["--bootstrap-admin"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__DefaultConnection"] = $"Data Source={databasePath};Default Timeout=5"
            });

        Assert.NotEqual(0, outcome.ExitCode);
        var output = outcome.StandardOutput;
        var seeded = output.IndexOf("Production seed created roles", StringComparison.Ordinal);
        var prompt = output.IndexOf("Korisničko ime", StringComparison.Ordinal);
        Assert.True(seeded >= 0 && prompt > seeded, output);
        Assert.Equal(
            [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer],
            await MigrationTestDatabase.RoleNamesAsync(databasePath));
        Assert.Equal(0, await MigrationTestDatabase.UserCountAsync(databasePath));
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal);
             index >= 0;
             index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static async Task<ProcessOutcome> RunApplicationAsync(
        string workingDirectory,
        string[] arguments,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var startInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // Read as UTF-8 so a wrongly encoded Serbian character is visible to the tests.
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(System.IO.Path.Combine(AppContext.BaseDirectory, "TransportManager.Api.dll"));
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // If the server started despite the arguments, it would listen only on a free
        // loopback port and the timeout below would fail the test.
        startInfo.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{GetFreePort()}";
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["ConnectionStrings__DefaultConnection"] =
            $"Data Source={System.IO.Path.Combine(workingDirectory, "unused.db")};Default Timeout=5";
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The application process did not start.");
        process.StandardInput.Close();
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(ExitTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.Fail(
                $"The application did not exit within {ExitTimeout}; it may have started the web server or waited for input.");
        }

        return new ProcessOutcome(process.ExitCode, await standardOutput, await standardError);
    }

    // Program writes its Serilog file under the application's base directory. In-process
    // host tests write to the same daily file, and Serilog moves to a numbered file when it
    // is locked, so every byte appended to any log file during the run is inspected.
    private static string LogDirectory => System.IO.Path.Combine(AppContext.BaseDirectory, "Logs");

    private static Dictionary<string, long> SnapshotLogFiles() =>
        Directory.Exists(LogDirectory)
            ? Directory.GetFiles(LogDirectory).ToDictionary(file => file, file => new FileInfo(file).Length)
            : [];

    private static string ReadLogTextWrittenSince(Dictionary<string, long> before)
    {
        var text = new System.Text.StringBuilder();
        foreach (var file in Directory.GetFiles(LogDirectory))
        {
            var start = before.GetValueOrDefault(file, 0);
            using var stream = new FileStream(
                file,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= start)
            {
                continue;
            }

            stream.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            text.Append(reader.ReadToEnd());
        }

        return text.ToString();
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed record ProcessOutcome(int ExitCode, string StandardOutput, string StandardError);

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"tm-process-{Guid.NewGuid():N}");

        public void AssertNoDatabaseFiles() =>
            Assert.Empty(Directory.GetFiles(Path, "*.db*", SearchOption.AllDirectories));

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
