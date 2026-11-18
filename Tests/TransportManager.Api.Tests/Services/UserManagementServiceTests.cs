using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Controllers;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class UserManagementServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Lockout_flag_uses_the_injected_time_with_exact_boundaries()
    {
        var clock = new MutableTimeProvider(Now);
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        await RecoveryTestData.SeedUserAsync(environment.Services, "proslo", [UserRoles.Operator], lockoutEnd: Now.AddSeconds(-1));
        await RecoveryTestData.SeedUserAsync(environment.Services, "sada", [UserRoles.Operator], lockoutEnd: Now);
        await RecoveryTestData.SeedUserAsync(environment.Services, "sekunda", [UserRoles.Operator], lockoutEnd: Now.AddSeconds(1));
        await RecoveryTestData.SeedUserAsync(environment.Services, "bez", [UserRoles.Operator]);

        var before = await ReadLockoutFlagsAsync(environment);

        Assert.False(before["proslo"]);
        Assert.False(before["sada"]);
        Assert.True(before["sekunda"]);
        Assert.False(before["bez"]);

        clock.Advance(TimeSpan.FromSeconds(1));
        var after = await ReadLockoutFlagsAsync(environment);

        Assert.False(after["sekunda"]);
    }

    // The web host's service clock is the system clock, so the exact lockout boundary of a
    // reactivation is tested here with the injected clock.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Reactivation_records_a_cleared_lockout_only_while_it_is_still_running(int secondsBeforeEnd, bool wasLockedOut)
    {
        var clock = new MutableTimeProvider(Now);
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var administrator = await RecoveryTestData.SeedUserAsync(environment.Services, "admin", [UserRoles.Administrator]);
        // Locked for 15 minutes; the clock then moves to the given distance before the lockout end.
        var lockoutEnd = Now.AddMinutes(15);
        var target = await RecoveryTestData.SeedUserAsync(
            environment.Services, "povratnik", [UserRoles.Operator], isActive: false, lockoutEnd: lockoutEnd, accessFailedCount: 5);
        clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(secondsBeforeEnd));

        await using var scope = environment.Services.CreateAsyncScope();
        var actor = await scope.ServiceProvider
            .GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>()
            .CreateAsync(administrator);
        var result = await scope.ServiceProvider.GetRequiredService<IUserManagementService>()
            .ReactivateUserAsync(actor, target.Id);

        Assert.False(result.User.IsLockedOut);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Equal(lockoutEnd.AddSeconds(-secondsBeforeEnd).UtcDateTime, entry.OccurredAtUtc);
        UserReactivationTests.AssertReactivationChanges(
            entry.Changes,
            wasLockedOut: wasLockedOut,
            previousLockoutEnd: lockoutEnd,
            previousAccessFailedCount: 5,
            previousMustChangePassword: false);
    }

    // The same exact lockout boundary for a password reset, with the injected clock.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Password_reset_records_a_cleared_lockout_only_while_it_is_still_running(int secondsBeforeEnd, bool lockoutCleared)
    {
        var clock = new MutableTimeProvider(Now);
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var administrator = await RecoveryTestData.SeedUserAsync(environment.Services, "admin", [UserRoles.Administrator]);
        // Locked for 15 minutes; the clock then moves to the given distance before the lockout end.
        var lockoutEnd = Now.AddMinutes(15);
        var target = await RecoveryTestData.SeedUserAsync(
            environment.Services, "zaboravni", [UserRoles.Operator], lockoutEnd: lockoutEnd, accessFailedCount: 5);
        clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(secondsBeforeEnd));

        await using var scope = environment.Services.CreateAsyncScope();
        var actor = await scope.ServiceProvider
            .GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>()
            .CreateAsync(administrator);
        var result = await scope.ServiceProvider.GetRequiredService<IUserManagementService>()
            .ResetUserPasswordAsync(actor, target.Id);

        Assert.False(result.User.IsLockedOut);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Equal(lockoutEnd.AddSeconds(-secondsBeforeEnd).UtcDateTime, entry.OccurredAtUtc);
        UserPasswordResetTests.AssertResetChanges(entry.Changes, lockoutCleared);
    }

    // The exact lockout boundary for an unlock, with the injected clock: a lockout that ends now or
    // earlier is not running, so the unlock is a no-op without a write or an audit entry.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Unlock_writes_and_audits_only_while_the_lockout_is_still_running(int secondsBeforeEnd, bool unlocks)
    {
        var clock = new MutableTimeProvider(Now);
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var administrator = await RecoveryTestData.SeedUserAsync(environment.Services, "admin", [UserRoles.Administrator]);
        // Locked for 15 minutes; the clock then moves to the given distance before the lockout end.
        var lockoutEnd = Now.AddMinutes(15);
        var target = await RecoveryTestData.SeedUserAsync(
            environment.Services, "zakljucani", [UserRoles.Operator], lockoutEnd: lockoutEnd, accessFailedCount: 2);
        var snapshot = await RecoveryTestData.SnapshotAsync(environment.Services, "zakljucani");
        clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(secondsBeforeEnd));

        await using var scope = environment.Services.CreateAsyncScope();
        var actor = await scope.ServiceProvider
            .GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>()
            .CreateAsync(administrator);
        var result = await scope.ServiceProvider.GetRequiredService<IUserManagementService>()
            .UnlockUserAsync(actor, target.Id);

        Assert.False(result.IsLockedOut);
        var stored = await RecoveryTestData.SnapshotAsync(environment.Services, "zakljucani");
        var entries = await RecoveryTestData.AuditEntriesAsync(environment.Services);
        if (unlocks)
        {
            Assert.Equal(snapshot with { LockoutEnd = null, AccessFailedCount = 0 }, stored);
            var entry = Assert.Single(entries);
            Assert.Equal(AuditOperations.UserUnlocked, entry.Operation);
            Assert.Equal(lockoutEnd.AddSeconds(-secondsBeforeEnd).UtcDateTime, entry.OccurredAtUtc);
        }
        else
        {
            Assert.Equal(snapshot, stored);
            Assert.Empty(entries);
        }
    }

    [Fact]
    public async Task Exhausted_busy_retries_become_database_busy()
    {
        var interceptor = new BusyUserReadInterceptor();
        await using var environment = await TestEnvironment.CreateAsync(
            configureServices: services =>
                services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor)));
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        interceptor.Armed = true;

        await using var scope = environment.Services.CreateAsyncScope();
        var exception = await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
            scope.ServiceProvider.GetRequiredService<IUserManagementService>().GetUsersAsync(new UserListQuery()));

        Assert.Equal("DATABASE_BUSY", exception.Code);
        Assert.Equal("Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.", exception.Message);
        // The initial attempt and two retries.
        Assert.Equal(3, interceptor.FailedCount);
    }

    private static async Task<Dictionary<string, bool>> ReadLockoutFlagsAsync(TestEnvironment environment)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var list = await scope.ServiceProvider.GetRequiredService<IUserManagementService>().GetUsersAsync(new UserListQuery());
        return list.Items.ToDictionary(item => item.Username, item => item.IsLockedOut);
    }

    /// <summary>Answers every user read with SQLITE_BUSY while armed.</summary>
    private sealed class BusyUserReadInterceptor : DbCommandInterceptor
    {
        public bool Armed { get; set; }

        public int FailedCount { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Armed && command.CommandText.Contains("AspNetUsers", StringComparison.Ordinal))
            {
                FailedCount++;
                throw new SqliteException("database is locked", 5);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
