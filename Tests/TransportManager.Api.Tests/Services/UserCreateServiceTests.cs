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
/// The in-transaction parts of account creation that a real HTTP request reaches only through a
/// race: the acting-administrator re-check on stale claims, a username taken between the check
/// and the insert, and a failed audit write.
/// </summary>
public sealed class UserCreateServiceTests
{
    private const string NewUsername = "novi.korisnik";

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

    public enum ConflictPoint
    {
        // After the service's own check, before Identity's user validator looks the name up.
        BeforeIdentityValidation,
        // After every lookup, immediately before the user row is inserted.
        BeforeInsert
    }

    [Fact]
    public async Task Fresh_administrator_creates_the_account()
    {
        await using var environment = await CreateEnvironmentAsync();
        var actor = await CreateAdministratorPrincipalAsync(environment);

        var created = await CreateAsync(environment, actor);

        Assert.Equal(NewUsername, created.User.Username);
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

        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateAsync(environment, actor));

        await AssertNothingWrittenAsync(environment);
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

            // None of these changes rotates the security stamp, so the 401 check passes.
            Assert.Equal(
                actor.FindFirstValue(userManager.Options.ClaimsIdentity.SecurityStampClaimType),
                (await userManager.FindByNameAsync("admin"))!.SecurityStamp);
        }

        var exception = await Assert.ThrowsAsync<ForbiddenException>(() => CreateAsync(environment, actor));

        Assert.False(exception.HasBody);
        await AssertNothingWrittenAsync(environment);
    }

    [Theory]
    [InlineData(ConflictPoint.BeforeIdentityValidation)]
    [InlineData(ConflictPoint.BeforeInsert)]
    public async Task Username_taken_after_the_check_is_reported_as_username_taken(ConflictPoint point)
    {
        var injector = new UsernameConflictInjector(point);
        await using var environment = await CreateEnvironmentAsync(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(injector)));
        var actor = await CreateAdministratorPrincipalAsync(environment);
        injector.Armed = true;

        var exception = await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(environment, actor));

        Assert.True(injector.Injected);
        Assert.Equal("USERNAME_TAKEN", exception.Code);
        Assert.Equal("Korisničko ime je već zauzeto.", exception.Message);
        // The injected row was written inside the rejected transaction, so it is gone as well.
        await AssertNothingWrittenAsync(environment);
    }

    [Fact]
    public async Task Failed_audit_write_rolls_the_account_back()
    {
        var failure = new FailingAuditInsertInterceptor();
        await using var environment = await CreateEnvironmentAsync(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(failure)));
        var actor = await CreateAdministratorPrincipalAsync(environment);
        var usersBefore = await RecoveryTestData.CountAsync<ApplicationUser>(environment.Services);
        failure.Armed = true;

        await Assert.ThrowsAnyAsync<Exception>(() => CreateAsync(environment, actor));

        Assert.True(failure.Failed);
        Assert.Equal(usersBefore, await RecoveryTestData.CountAsync<ApplicationUser>(environment.Services));
        await AssertNothingWrittenAsync(environment);
    }

    private static async Task<CreateUserResponseDto> CreateAsync(TestEnvironment environment, ClaimsPrincipal actor)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IUserManagementService>().CreateUserAsync(
            actor,
            new CreateUserRequestDto
            {
                Username = NewUsername,
                FirstName = "Marko",
                LastName = "Marković",
                Role = UserRoles.Operator
            });
    }

    private static async Task<TestEnvironment> CreateEnvironmentAsync(Action<IServiceCollection>? configureServices = null)
    {
        var environment = await TestEnvironment.CreateAsync(configureServices: configureServices);
        await RecoveryTestData.SeedUserAsync(environment.Services, "admin", [UserRoles.Administrator]);
        await using var scope = environment.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { UserRoles.Operator, UserRoles.Viewer })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
            }
        }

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

    private static async Task AssertNothingWrittenAsync(TestEnvironment environment)
    {
        await using var scope = environment.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await dbContext.Users.AnyAsync(user => user.NormalizedUserName == NewUsername.ToUpperInvariant()));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    /// <summary>
    /// Writes a user with the same normalized name on the service's own connection and
    /// transaction at the chosen point, as if another create had committed it in between.
    /// </summary>
    private sealed class UsernameConflictInjector(ConflictPoint point) : DbCommandInterceptor
    {
        private int usernameLookups;

        public bool Armed { get; set; }

        public bool Injected { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Armed && !Injected && IsConflictPoint(command.CommandText))
            {
                await InsertConflictingUserAsync(command, cancellationToken);
            }

            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Armed && !Injected && IsConflictPoint(command.CommandText))
            {
                await InsertConflictingUserAsync(command, cancellationToken);
            }

            return result;
        }

        private bool IsConflictPoint(string sql)
        {
            if (point == ConflictPoint.BeforeInsert)
            {
                return sql.Contains("INSERT INTO \"AspNetUsers\"", StringComparison.Ordinal);
            }

            // The first lookup by name is the service's check, the second Identity's validator.
            return sql.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal)
                && sql.Contains("\"NormalizedUserName\" =", StringComparison.Ordinal)
                && ++usernameLookups == 2;
        }

        private async Task InsertConflictingUserAsync(DbCommand command, CancellationToken cancellationToken)
        {
            Injected = true;
            await using var insert = command.Connection!.CreateCommand();
            insert.Transaction = command.Transaction;
            insert.CommandText = """
                INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "FirstName", "LastName",
                    "IsActive", "MustChangePassword", "EmailConfirmed", "PhoneNumberConfirmed",
                    "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount", "SecurityStamp", "ConcurrencyStamp")
                VALUES ($id, 'Novi.Korisnik', 'NOVI.KORISNIK', 'Drugi', 'Administrator', 1, 1, 0, 0, 0, 1, 0, 'stamp', 'version');
                """;
            var id = insert.CreateParameter();
            id.ParameterName = "$id";
            id.Value = Guid.NewGuid().ToString();
            insert.Parameters.Add(id);
            await insert.ExecuteNonQueryAsync(cancellationToken);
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
