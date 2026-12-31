using TransportManager.Api.Domain;

namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>A normal server start runs the production seed before it takes requests.</summary>
public sealed class StartupProductionSeedTests
{
    private static readonly string[] SeededRoles =
        [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer];

    [Fact]
    public async Task Normal_start_creates_exactly_the_three_roles_before_the_first_request()
    {
        using var factory = new AuthenticationWebApplicationFactory();

        // Starting the host runs Program up to the point where it takes requests.
        _ = factory.Server;

        Assert.Equal(SeededRoles, await MigrationTestDatabase.RoleNamesAsync(factory.DatabasePath));
    }

    [Fact]
    public async Task Starting_twice_leaves_exactly_the_three_roles_unchanged()
    {
        using var factory = new AuthenticationWebApplicationFactory();
        _ = factory.Server;
        var afterFirstStart = await MigrationTestDatabase.RolesAsync(factory.DatabasePath);

        // A second host with the same configuration starts on the same database file.
        using var secondStart = factory.WithWebHostBuilder(_ => { });
        _ = secondStart.Server;

        Assert.Equal(afterFirstStart, await MigrationTestDatabase.RolesAsync(factory.DatabasePath));
        Assert.Equal(SeededRoles, await MigrationTestDatabase.RoleNamesAsync(factory.DatabasePath));
    }

    [Fact]
    public async Task Starting_twice_leaves_exactly_the_47_countries_and_an_existing_one_unchanged()
    {
        using var factory = new AuthenticationWebApplicationFactory();
        await MigrationTestDatabase.CreateAtCurrentSchemaAsync(factory.DatabasePath);
        await MigrationTestDatabase.InsertCountryAsync(factory.DatabasePath, 420, "RS", "Republika Srbija");
        _ = factory.Server;
        var afterFirstStart = await MigrationTestDatabase.CountriesAsync(factory.DatabasePath);

        // A second host with the same configuration starts on the same database file.
        using var secondStart = factory.WithWebHostBuilder(_ => { });
        _ = secondStart.Server;

        Assert.Equal(47, afterFirstStart.Count);
        Assert.Contains("420|RS|Republika Srbija", afterFirstStart);
        Assert.Equal(afterFirstStart, await MigrationTestDatabase.CountriesAsync(factory.DatabasePath));
    }

    [Fact]
    public async Task Normal_start_keeps_an_existing_administrator_role_with_a_random_id()
    {
        using var factory = new AuthenticationWebApplicationFactory();
        var randomId = Guid.NewGuid().ToString();
        await MigrationTestDatabase.CreateAtCurrentSchemaAsync(factory.DatabasePath);
        await MigrationTestDatabase.InsertRoleAsync(
            factory.DatabasePath, randomId, UserRoles.Administrator, "administrator-stamp");
        var existing = Assert.Single(await MigrationTestDatabase.RolesAsync(factory.DatabasePath));

        _ = factory.Server;

        var roles = await MigrationTestDatabase.RolesAsync(factory.DatabasePath);
        Assert.Equal(SeededRoles, await MigrationTestDatabase.RoleNamesAsync(factory.DatabasePath));
        Assert.Equal(existing, Assert.Single(roles, role => role.Split('|')[1] == UserRoles.Administrator));
        Assert.StartsWith($"{randomId}|", existing, StringComparison.Ordinal);
    }
}
