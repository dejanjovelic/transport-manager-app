using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Tests.Infrastructure;

public sealed class SqliteContentionTests
{
    private const string ValidPassword = "Privremena1!";

    [Fact]
    public async Task Bootstrap_retries_the_complete_transaction_and_succeeds_after_lock_release()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await environment.Services.SeedProductionDataAsync();
        await using var lockingConnection = await AcquireWriteLockAsync(environment.DatabasePath);
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        var bootstrapTask = Task.Run(() => service.BootstrapAsync(CreateRequest()));
        await WaitForLogAsync(environment, "retrying (1/2)");
        await RollbackLockAsync(lockingConnection);

        var result = await bootstrapTask;

        Assert.Equal(AdministratorBootstrapResult.Succeeded, result);
        Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.Contains("AdministratorBootstrapTransaction", StringComparison.Ordinal)
                && entry.Contains("retrying", StringComparison.Ordinal));

        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        Assert.Single(await dbContext.Users.ToListAsync());
        Assert.Equal(3, await dbContext.Roles.CountAsync());
        Assert.Single(await dbContext.UserRoles.ToListAsync());
        AssertNoCredentialsInLogs(environment);
    }

    [Fact]
    public async Task Bootstrap_stops_after_two_retries_and_persists_no_partial_identity_state()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await environment.Services.SeedProductionDataAsync();
        await using var lockingConnection = await AcquireWriteLockAsync(environment.DatabasePath);
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        var exception = await Assert.ThrowsAnyAsync<Exception>(() =>
            service.BootstrapAsync(CreateRequest()));

        Assert.True(ContainsBusySqliteException(exception));
        Assert.Equal(
            2,
            environment.LoggerProvider.Entries.Count(entry =>
                entry.Contains("AdministratorBootstrapTransaction", StringComparison.Ordinal)
                && entry.Contains("retrying", StringComparison.Ordinal)));
        Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.Contains("AdministratorBootstrapTransaction", StringComparison.Ordinal)
                && entry.Contains("exhausted", StringComparison.Ordinal));

        await RollbackLockAsync(lockingConnection);

        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        Assert.Empty(await dbContext.Users.ToListAsync());
        Assert.Equal(3, await dbContext.Roles.CountAsync());
        Assert.Empty(await dbContext.UserRoles.ToListAsync());
        AssertNoCredentialsInLogs(environment);
    }

    [Fact]
    public async Task Availability_read_retries_the_complete_read_after_real_lock_contention()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await using var lockingConnection = await AcquireExclusiveRollbackJournalLockAsync(environment);
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        var availabilityTask = Task.Run(() => service.CanBootstrapAsync());
        await WaitForLogAsync(environment, "AdministratorBootstrapAvailabilityRead");
        await RollbackLockAsync(lockingConnection);

        Assert.True(await availabilityTask);
        Assert.Contains(
            environment.LoggerProvider.Entries,
            entry => entry.Contains("AdministratorBootstrapAvailabilityRead", StringComparison.Ordinal)
                && entry.Contains("retrying", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Retry_policy_recognizes_real_wrapped_ef_core_busy_failure()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await using var lockingConnection = await AcquireWriteLockAsync(environment.DatabasePath);
        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        var retryPolicy = environment.Services.GetRequiredService<SqliteBusyRetryPolicy>();

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
            retryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
                "WrappedEfCoreWrite",
                async cancellationToken =>
                {
                    dbContext.Roles.Add(new IdentityRole("ContentionTestRole"));
                    await dbContext.SaveChangesAsync(cancellationToken);
                    return true;
                },
                dbContext.ChangeTracker.Clear));

        Assert.True(ContainsBusySqliteException(exception));
        Assert.Equal(
            2,
            environment.LoggerProvider.Entries.Count(entry =>
                entry.Contains("WrappedEfCoreWrite", StringComparison.Ordinal)
                && entry.Contains("retrying", StringComparison.Ordinal)));

        await RollbackLockAsync(lockingConnection);
    }

    [Fact]
    public async Task Production_seed_retries_the_complete_transaction_and_succeeds_after_lock_release()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await using var lockingConnection = await AcquireWriteLockAsync(environment.DatabasePath);

        var seedTask = Task.Run(() => environment.Services.SeedProductionDataAsync());
        await WaitForLogAsync(environment, "retrying (1/2)");
        await RollbackLockAsync(lockingConnection);

        await seedTask;

        Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.Contains("ProductionSeedTransaction", StringComparison.Ordinal)
                && entry.Contains("retrying", StringComparison.Ordinal));
        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        Assert.Equal(
            [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer],
            (await dbContext.Roles.AsNoTracking().Select(role => role.Name!).ToListAsync())
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Production_seed_stops_after_two_retries_and_persists_no_role()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await using var lockingConnection = await AcquireWriteLockAsync(environment.DatabasePath);

        var exception = await Assert.ThrowsAnyAsync<Exception>(() =>
            environment.Services.SeedProductionDataAsync());

        Assert.True(ContainsBusySqliteException(exception));
        Assert.Equal(
            2,
            environment.LoggerProvider.Entries.Count(entry =>
                entry.Contains("ProductionSeedTransaction", StringComparison.Ordinal)
                && entry.Contains("retrying", StringComparison.Ordinal)));
        Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.Contains("ProductionSeedTransaction", StringComparison.Ordinal)
                && entry.Contains("exhausted", StringComparison.Ordinal));

        await RollbackLockAsync(lockingConnection);

        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        Assert.Empty(await dbContext.Roles.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Migration_contention_is_not_retried_by_the_bootstrap_retry_policy()
    {
        await using var environment = await TestEnvironment.CreateAsync(busyTimeoutSeconds: 1);
        await using var lockingConnection = await AcquireWriteLockAsync(environment.DatabasePath);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        var exception = await Assert.ThrowsAnyAsync<Exception>(() =>
            environment.Services.MigrateDatabaseAsync(timeout.Token));

        Assert.True(
            exception is OperationCanceledException || ContainsBusySqliteException(exception));
        Assert.DoesNotContain(
            environment.LoggerProvider.Entries,
            entry => entry.Contains("retrying", StringComparison.Ordinal));

        await RollbackLockAsync(lockingConnection);
    }

    private static AdministratorBootstrapRequest CreateRequest() => new(
        "administrator",
        "Petar",
        "Petrović",
        ValidPassword);

    private static async Task<SqliteConnection> AcquireWriteLockAsync(string databasePath)
    {
        var connection = new SqliteConnection(
            $"Data Source={databasePath};Default Timeout=0;Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(connection, "BEGIN IMMEDIATE;");
        return connection;
    }

    private static async Task<SqliteConnection> AcquireExclusiveRollbackJournalLockAsync(
        TestEnvironment environment)
    {
        // Changing the journal mode needs no other open connection to this database, so
        // this environment's idle pooled connections are closed first.
        SqlitePool.Clear(environment.ConnectionString);

        var connection = new SqliteConnection(
            $"Data Source={environment.DatabasePath};Default Timeout=0;Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(connection, "PRAGMA journal_mode=DELETE;");
        await ExecuteAsync(connection, "BEGIN EXCLUSIVE;");
        return connection;
    }

    private static Task RollbackLockAsync(SqliteConnection connection) =>
        ExecuteAsync(connection, "ROLLBACK;");

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static bool ContainsBusySqliteException(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqliteException sqliteException
                && (sqliteException.SqliteErrorCode == 5
                    || (sqliteException.SqliteExtendedErrorCode & 0xFF) == 5))
            {
                return true;
            }
        }

        return false;
    }

    private static void AssertNoCredentialsInLogs(TestEnvironment environment)
    {
        var logs = string.Join(Environment.NewLine, environment.LoggerProvider.Entries);
        Assert.DoesNotContain(ValidPassword, logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Petar", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Petrović", logs, StringComparison.Ordinal);
    }

    private static async Task WaitForLogAsync(TestEnvironment environment, string fragment)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        while (!environment.LoggerProvider.Entries.Any(entry =>
                   entry.Contains(fragment, StringComparison.Ordinal)))
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
