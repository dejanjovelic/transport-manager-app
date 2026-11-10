using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

/// <summary>
/// The in-transaction parts of a profile edit that a real HTTP request reaches only through a
/// race: the acting-administrator re-check on stale claims, a write to the account between the
/// stamp check and the update, and a failed audit write.
/// </summary>
public sealed class UserProfileEditServiceTests
{
    private const string TargetUsername = "operater";

    public enum StaleActor
    {
        Missing,
        Deactivated,
        StampChanged,
        WithoutStampClaim
    }

    public enum NonAdministratorActor
    {
        Demoted,
        SecondRole,
        PendingPasswordChange
    }

    [Fact]
    public async Task Fresh_administrator_edits_the_profile()
    {
        await using var environment = await CreateEnvironmentAsync();
        var actor = await CreateAdministratorPrincipalAsync(environment);
        var target = await FindUserAsync(environment, TargetUsername);

        var updated = await UpdateAsync(environment, actor, target);

        Assert.Equal("Novo", updated.FirstName);
        Assert.NotEqual(target.ConcurrencyStamp, updated.ConcurrencyStamp);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    [Theory]
    [InlineData(StaleActor.Missing)]
    [InlineData(StaleActor.Deactivated)]
    [InlineData(StaleActor.StampChanged)]
    [InlineData(StaleActor.WithoutStampClaim)]
    public async Task Unrecognized_acting_administrator_is_unauthorized_and_nothing_is_written(StaleActor stale)
    {
        await using var environment = await CreateEnvironmentAsync();
        var actor = await CreateAdministratorPrincipalAsync(environment);
        await using (var scope = environment.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync("admin");
            switch (stale)
            {
                case StaleActor.Missing:
                    actor = CreatePrincipal(userManager, Guid.NewGuid().ToString(), admin!.SecurityStamp);
                    break;
                case StaleActor.Deactivated:
                    admin!.IsActive = false;
                    Assert.True((await userManager.UpdateAsync(admin)).Succeeded);
                    break;
                case StaleActor.StampChanged:
                    Assert.True((await userManager.UpdateSecurityStampAsync(admin!)).Succeeded);
                    break;
                case StaleActor.WithoutStampClaim:
                    actor = CreatePrincipal(userManager, admin!.Id, securityStamp: null);
                    break;
            }
        }

        var target = await FindUserAsync(environment, TargetUsername);

        await Assert.ThrowsAsync<UnauthorizedException>(() => UpdateAsync(environment, actor, target));

        await AssertUnchangedAsync(environment, target);
    }

    [Theory]
    [InlineData(NonAdministratorActor.Demoted)]
    [InlineData(NonAdministratorActor.SecondRole)]
    [InlineData(NonAdministratorActor.PendingPasswordChange)]
    public async Task Acting_account_that_is_no_longer_a_normal_administrator_is_forbidden_with_an_empty_body(
        NonAdministratorActor change)
    {
        await using var environment = await CreateEnvironmentAsync();
        // The claims say Administrator; only the fresh read inside the transaction says otherwise.
        var actor = await CreateAdministratorPrincipalAsync(environment);
        await using (var scope = environment.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync("admin");
            switch (change)
            {
                case NonAdministratorActor.Demoted:
                    Assert.True((await userManager.RemoveFromRoleAsync(admin!, UserRoles.Administrator)).Succeeded);
                    Assert.True((await userManager.AddToRoleAsync(admin!, UserRoles.Operator)).Succeeded);
                    break;
                case NonAdministratorActor.SecondRole:
                    Assert.True((await userManager.AddToRoleAsync(admin!, UserRoles.Viewer)).Succeeded);
                    break;
                case NonAdministratorActor.PendingPasswordChange:
                    admin!.MustChangePassword = true;
                    Assert.True((await userManager.UpdateAsync(admin)).Succeeded);
                    break;
            }
        }

        var target = await FindUserAsync(environment, TargetUsername);

        var exception = await Assert.ThrowsAsync<ForbiddenException>(() => UpdateAsync(environment, actor, target));

        Assert.False(exception.HasBody);
        await AssertUnchangedAsync(environment, target);
    }

    [Fact]
    public async Task A_write_between_the_stamp_check_and_the_update_is_reported_as_a_version_conflict()
    {
        var injector = new StampChangeInjector();
        await using var environment = await CreateEnvironmentAsync(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(injector)));
        var actor = await CreateAdministratorPrincipalAsync(environment);
        var target = await FindUserAsync(environment, TargetUsername);
        injector.Armed = true;

        var exception = await Assert.ThrowsAsync<ConflictException>(() => UpdateAsync(environment, actor, target));

        Assert.True(injector.Injected);
        Assert.Equal("USER_VERSION_CONFLICT", exception.Code);
        Assert.Equal("Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.", exception.Message);
        // The injected stamp change ran inside the rejected transaction, so it is gone as well.
        await AssertUnchangedAsync(environment, target);
    }

    [Fact]
    public async Task Failed_audit_write_rolls_the_profile_change_back()
    {
        var failure = new FailingAuditInsertInterceptor();
        await using var environment = await CreateEnvironmentAsync(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(failure)));
        var actor = await CreateAdministratorPrincipalAsync(environment);
        var target = await FindUserAsync(environment, TargetUsername);
        failure.Armed = true;

        await Assert.ThrowsAnyAsync<Exception>(() => UpdateAsync(environment, actor, target));

        Assert.True(failure.Failed);
        await AssertUnchangedAsync(environment, target);
    }

    private static async Task<UserDto> UpdateAsync(TestEnvironment environment, ClaimsPrincipal actor, ApplicationUser target)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IUserManagementService>().UpdateUserProfileAsync(
            actor,
            target.Id,
            new UpdateUserProfileRequestDto
            {
                FirstName = "Novo",
                LastName = target.LastName,
                Email = target.Email,
                PhoneNumber = target.PhoneNumber,
                ConcurrencyStamp = target.ConcurrencyStamp!
            });
    }

    private static async Task<TestEnvironment> CreateEnvironmentAsync(Action<IServiceCollection>? configureServices = null)
    {
        var environment = await TestEnvironment.CreateAsync(configureServices: configureServices);
        await RecoveryTestData.SeedUserAsync(environment.Services, "admin", [UserRoles.Administrator]);
        await using (var scope = environment.Services.CreateAsyncScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in new[] { UserRoles.Operator, UserRoles.Viewer })
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
                }
            }
        }

        await RecoveryTestData.SeedUserAsync(environment.Services, TargetUsername, [UserRoles.Operator]);
        return environment;
    }

    /// <summary>The claims a signed-in administrator's request carries, built by the real factory.</summary>
    private static async Task<ClaimsPrincipal> CreateAdministratorPrincipalAsync(TestEnvironment environment)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByNameAsync("admin");
        return await scope.ServiceProvider
            .GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>()
            .CreateAsync(admin!);
    }

    private static ClaimsPrincipal CreatePrincipal(
        UserManager<ApplicationUser> userManager,
        string userId,
        string? securityStamp)
    {
        var claims = new List<Claim>
        {
            new(userManager.Options.ClaimsIdentity.UserIdClaimType, userId),
            new(ClaimTypes.Role, UserRoles.Administrator)
        };
        if (securityStamp is not null)
        {
            claims.Add(new Claim(userManager.Options.ClaimsIdentity.SecurityStampClaimType, securityStamp));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
    }

    private static async Task<ApplicationUser> FindUserAsync(TestEnvironment environment, string username)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(username);
        Assert.NotNull(user);
        return user;
    }

    private static async Task AssertUnchangedAsync(TestEnvironment environment, ApplicationUser expected)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .AsNoTracking()
            .SingleAsync(user => user.Id == expected.Id);
        Assert.Equal(expected.FirstName, stored.FirstName);
        Assert.Equal(expected.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Equal(expected.SecurityStamp, stored.SecurityStamp);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    /// <summary>
    /// Changes the target's stored stamp on the service's own connection and transaction right
    /// before the profile update, as if another write had committed after the stamp check.
    /// </summary>
    private sealed class StampChangeInjector : DbCommandInterceptor
    {
        public bool Armed { get; set; }

        public bool Injected { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            await InjectBeforeUserUpdateAsync(command, cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await InjectBeforeUserUpdateAsync(command, cancellationToken);
            return result;
        }

        private async Task InjectBeforeUserUpdateAsync(DbCommand command, CancellationToken cancellationToken)
        {
            if (!Armed || Injected || !command.CommandText.Contains("UPDATE \"AspNetUsers\"", StringComparison.Ordinal))
            {
                return;
            }

            Injected = true;
            await using var update = command.Connection!.CreateCommand();
            update.Transaction = command.Transaction;
            update.CommandText = "UPDATE \"AspNetUsers\" SET \"ConcurrencyStamp\" = 'changed-elsewhere' WHERE \"UserName\" = 'operater';";
            Assert.Equal(1, await update.ExecuteNonQueryAsync(cancellationToken));
        }
    }

    /// <summary>Fails the audit insert with an error that is not SQLITE_BUSY, so nothing retries it.</summary>
    private sealed class FailingAuditInsertInterceptor : DbCommandInterceptor
    {
        public bool Armed { get; set; }

        public bool Failed { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            FailOnAuditInsert(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            FailOnAuditInsert(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void FailOnAuditInsert(DbCommand command)
        {
            if (Armed && command.CommandText.Contains("INSERT INTO \"AuditEntries\"", StringComparison.Ordinal))
            {
                Failed = true;
                throw new InvalidOperationException("Simulated audit write failure.");
            }
        }
    }
}
