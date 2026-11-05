using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class AdministratorBootstrapServiceTests
{
    private const string ValidPassword = "Privremena1!";

    [Fact]
    public async Task Bootstrap_creates_one_active_administrator_with_one_role_and_hashed_password()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        var result = await service.BootstrapAsync(CreateRequest(ValidPassword));

        Assert.Equal(AdministratorBootstrapResult.Succeeded, result);

        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        var user = Assert.Single(await dbContext.Users.ToListAsync());
        Assert.Equal("administrator", user.UserName);
        Assert.Equal("Petar", user.FirstName);
        Assert.Equal("Petrović", user.LastName);
        Assert.True(user.IsActive);
        Assert.True(user.MustChangePassword);
        Assert.NotNull(user.PasswordHash);
        Assert.NotEqual(ValidPassword, user.PasswordHash);

        var userManager = environment.Services.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await userManager.CheckPasswordAsync(user, ValidPassword));
        Assert.Equal([UserRoles.Administrator], await userManager.GetRolesAsync(user));
        Assert.Single(await dbContext.UserRoles.ToListAsync());
        Assert.Equal(
            [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer],
            (await dbContext.Roles.Select(role => role.Name!).ToListAsync()).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Ab1!xyz")]
    [InlineData("ab1!xyzz")]
    [InlineData("AB1!XYZZ")]
    [InlineData("Abc!xyzz")]
    [InlineData("Abc1xyzz")]
    public async Task Bootstrap_rejects_passwords_that_violate_policy(string invalidPassword)
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        var result = await service.BootstrapAsync(CreateRequest(invalidPassword));

        Assert.Equal(AdministratorBootstrapResult.PasswordPolicyRejected, result);
        Assert.Empty(await environment.Services
            .GetRequiredService<AppDbContext>()
            .Users
            .ToListAsync());
    }

    [Fact]
    public async Task Password_rejection_leaves_no_account_or_role_assignment_and_the_roles_unchanged()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();
        var rolesBefore = await RoleSnapshotAsync(environment);

        var result = await service.BootstrapAsync(CreateRequest("slaba"));

        Assert.Equal(AdministratorBootstrapResult.PasswordPolicyRejected, result);
        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        dbContext.ChangeTracker.Clear();
        Assert.Equal(rolesBefore, await RoleSnapshotAsync(environment));
        Assert.Empty(await dbContext.UserRoles.ToListAsync());
        Assert.Empty(await dbContext.Users.ToListAsync());
        Assert.Null(dbContext.Database.CurrentTransaction);
    }

    [Fact]
    public async Task Bootstrap_creates_no_role_and_no_account_when_the_seed_has_not_run()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        // The Administrator role is missing, so the role assignment cannot succeed.
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            service.BootstrapAsync(CreateRequest(ValidPassword)));

        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        dbContext.ChangeTracker.Clear();
        Assert.Empty(await dbContext.Roles.ToListAsync());
        Assert.Empty(await dbContext.Users.ToListAsync());
        Assert.Empty(await dbContext.UserRoles.ToListAsync());
        Assert.Null(dbContext.Database.CurrentTransaction);
    }

    [Fact]
    public async Task Bootstrap_keeps_the_seeded_roles_unchanged()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();
        var rolesBefore = await RoleSnapshotAsync(environment);

        Assert.Equal(
            AdministratorBootstrapResult.Succeeded,
            await service.BootstrapAsync(CreateRequest(ValidPassword)));

        environment.Services.GetRequiredService<AppDbContext>().ChangeTracker.Clear();
        Assert.Equal(rolesBefore, await RoleSnapshotAsync(environment));
    }

    [Fact]
    public async Task Bootstrap_works_when_users_exist_but_no_administrator_does_with_a_new_username()
    {
        // The recovery command points here when no account holds the Administrator role.
        await using var environment = await CreateSeededEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        Assert.True(await service.CanBootstrapAsync());
        Assert.Equal(
            AdministratorBootstrapResult.UsernameRejected,
            await service.BootstrapAsync(new AdministratorBootstrapRequest(
                "operater", "Petar", "Petrović", ValidPassword)));
        Assert.Equal(
            AdministratorBootstrapResult.Succeeded,
            await service.BootstrapAsync(CreateRequest(ValidPassword)));

        var userManager = environment.Services.GetRequiredService<UserManager<ApplicationUser>>();
        var administrator = Assert.Single(await userManager.GetUsersInRoleAsync(UserRoles.Administrator));
        Assert.Equal("administrator", administrator.UserName);
        Assert.Equal(2, await environment.Services.GetRequiredService<AppDbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task Bootstrap_rejects_blank_profile_data_without_creating_an_account()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();

        var result = await service.BootstrapAsync(
            new AdministratorBootstrapRequest("administrator", " ", "Petrović", ValidPassword));

        Assert.Equal(AdministratorBootstrapResult.InvalidProfile, result);
        Assert.Empty(await environment.Services
            .GetRequiredService<AppDbContext>()
            .Users
            .ToListAsync());
    }

    [Fact]
    public async Task Later_bootstrap_is_rejected_without_modifying_identity_data()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();
        Assert.Equal(
            AdministratorBootstrapResult.Succeeded,
            await service.BootstrapAsync(CreateRequest(ValidPassword)));

        var dbContext = environment.Services.GetRequiredService<AppDbContext>();
        var existingUser = await dbContext.Users.SingleAsync();
        var originalPasswordHash = existingUser.PasswordHash;
        var originalSecurityStamp = existingUser.SecurityStamp;
        var originalUserCount = await dbContext.Users.CountAsync();
        var originalRoleCount = await dbContext.Roles.CountAsync();
        var originalUserRoleCount = await dbContext.UserRoles.CountAsync();

        var result = await service.BootstrapAsync(
            new AdministratorBootstrapRequest(
                "drugi-administrator",
                "Jovan",
                "Jovanović",
                "DrugaLozinka2!"));

        dbContext.ChangeTracker.Clear();
        var unchangedUser = await dbContext.Users.SingleAsync();
        Assert.Equal(AdministratorBootstrapResult.AdministratorAlreadyExists, result);
        Assert.Equal(originalUserCount, await dbContext.Users.CountAsync());
        Assert.Equal(originalRoleCount, await dbContext.Roles.CountAsync());
        Assert.Equal(originalUserRoleCount, await dbContext.UserRoles.CountAsync());
        Assert.Equal(originalPasswordHash, unchangedUser.PasswordHash);
        Assert.Equal(originalSecurityStamp, unchangedUser.SecurityStamp);
    }

    [Fact]
    public async Task Rejected_later_bootstrap_leaves_no_transaction_open()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();
        Assert.Equal(
            AdministratorBootstrapResult.Succeeded,
            await service.BootstrapAsync(CreateRequest(ValidPassword)));

        var result = await service.BootstrapAsync(
            new AdministratorBootstrapRequest(
                "drugi-administrator",
                "Jovan",
                "Jovanović",
                "DrugaLozinka2!"));

        Assert.Equal(AdministratorBootstrapResult.AdministratorAlreadyExists, result);
        Assert.Null(environment.Services
            .GetRequiredService<AppDbContext>()
            .Database
            .CurrentTransaction);
    }

    [Fact]
    public async Task Logs_record_success_and_rejection_without_credentials_or_profile_data()
    {
        await using var environment = await CreateSeededEnvironmentAsync();
        var service = environment.Services.GetRequiredService<IAdministratorBootstrapService>();
        var password = "JedinstvenaLozinka9!";

        Assert.Equal(
            AdministratorBootstrapResult.Succeeded,
            await service.BootstrapAsync(CreateRequest(password)));
        Assert.False(await service.CanBootstrapAsync());

        var logs = string.Join(Environment.NewLine, environment.LoggerProvider.Entries);
        Assert.Contains("completed successfully", logs, StringComparison.Ordinal);
        Assert.Contains("AdministratorAlreadyExists", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(password, logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Petar", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Petrović", logs, StringComparison.Ordinal);
    }

    // The production seed runs before the bootstrap command; the service relies on it.
    private static async Task<TestEnvironment> CreateSeededEnvironmentAsync()
    {
        var environment = await TestEnvironment.CreateAsync();
        await environment.Services.SeedProductionDataAsync();
        return environment;
    }

    private static async Task<List<string>> RoleSnapshotAsync(TestEnvironment environment) =>
        (await environment.Services.GetRequiredService<AppDbContext>().Roles
            .AsNoTracking()
            .Select(role => role.Id + "|" + role.Name + "|" + role.NormalizedName + "|" + role.ConcurrencyStamp)
            .ToListAsync())
        .Order(StringComparer.Ordinal)
        .ToList();

    private static AdministratorBootstrapRequest CreateRequest(string password) => new(
        "administrator",
        "Petar",
        "Petrović",
        password);
}
