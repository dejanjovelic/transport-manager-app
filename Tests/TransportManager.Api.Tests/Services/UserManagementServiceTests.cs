using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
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
