using Microsoft.Extensions.Logging;
using TransportManager.Api.Domain;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Tests.Infrastructure;

public sealed class ProductionSeedTests
{
    private static readonly string[] SeededRoles =
        [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer];

    // Sorted by code, as MigrationTestDatabase reads them.
    private static readonly string[] SeededVehicleStatuses =
        [VehicleStatusCodes.Available, VehicleStatusCodes.InService, VehicleStatusCodes.OnTrip];

    [Fact]
    public async Task Seed_on_a_migrated_empty_database_creates_exactly_the_three_roles()
    {
        await using var environment = await TestEnvironment.CreateAsync();

        await environment.Services.SeedProductionDataAsync();

        Assert.Equal(SeededRoles, await MigrationTestDatabase.RoleNamesAsync(environment.DatabasePath));
        var created = Assert.Single(
            environment.LoggerProvider.Records,
            record => record.Message.StartsWith("Production seed created roles", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, created.Level);
    }

    [Fact]
    public async Task Seeding_twice_leaves_exactly_the_three_roles_unchanged()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        await environment.Services.SeedProductionDataAsync();
        var afterFirst = await MigrationTestDatabase.RolesAsync(environment.DatabasePath);

        await environment.Services.SeedProductionDataAsync();

        Assert.Equal(afterFirst, await MigrationTestDatabase.RolesAsync(environment.DatabasePath));
        Assert.Equal(SeededRoles, await MigrationTestDatabase.RoleNamesAsync(environment.DatabasePath));
        Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.StartsWith("Production seed created roles", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Existing_administrator_role_with_a_random_id_is_kept_and_not_duplicated()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var randomId = Guid.NewGuid().ToString();
        await MigrationTestDatabase.InsertRoleAsync(
            environment.DatabasePath, randomId, UserRoles.Administrator, "administrator-stamp");
        var existing = Assert.Single(await MigrationTestDatabase.RolesAsync(environment.DatabasePath));

        await environment.Services.SeedProductionDataAsync();

        var roles = await MigrationTestDatabase.RolesAsync(environment.DatabasePath);
        Assert.Equal(SeededRoles, await MigrationTestDatabase.RoleNamesAsync(environment.DatabasePath));
        Assert.Equal(existing, Assert.Single(roles, role => role.Split('|')[1] == UserRoles.Administrator));
        Assert.StartsWith($"{randomId}|", existing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_never_renames_changes_or_removes_an_existing_role()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        await MigrationTestDatabase.InsertRoleAsync(environment.DatabasePath, "operator-id", UserRoles.Operator, "operator-stamp");
        await MigrationTestDatabase.InsertRoleAsync(environment.DatabasePath, "legacy-id", "Legacy", "legacy-stamp");
        var before = await MigrationTestDatabase.RolesAsync(environment.DatabasePath);

        await environment.Services.SeedProductionDataAsync();

        var after = await MigrationTestDatabase.RolesAsync(environment.DatabasePath);
        Assert.Equal(
            [UserRoles.Administrator, "Legacy", UserRoles.Operator, UserRoles.Viewer],
            await MigrationTestDatabase.RoleNamesAsync(environment.DatabasePath));
        Assert.All(before, role => Assert.Contains(role, after));
        var created = Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.StartsWith("Production seed created roles", StringComparison.Ordinal));
        Assert.DoesNotContain(UserRoles.Operator, created, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_on_a_migrated_empty_database_creates_exactly_the_three_vehicle_statuses()
    {
        await using var environment = await TestEnvironment.CreateAsync();

        await environment.Services.SeedProductionDataAsync();

        Assert.Equal(SeededVehicleStatuses, await MigrationTestDatabase.VehicleStatusCodesAsync(environment.DatabasePath));
        var created = Assert.Single(
            environment.LoggerProvider.Records,
            record => record.Message.StartsWith("Production seed created vehicle statuses", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, created.Level);
    }

    [Fact]
    public async Task Seeding_twice_leaves_exactly_the_three_vehicle_statuses_unchanged()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        await environment.Services.SeedProductionDataAsync();
        var afterFirst = await MigrationTestDatabase.VehicleStatusesAsync(environment.DatabasePath);

        await environment.Services.SeedProductionDataAsync();

        Assert.Equal(afterFirst, await MigrationTestDatabase.VehicleStatusesAsync(environment.DatabasePath));
        Assert.Equal(SeededVehicleStatuses, await MigrationTestDatabase.VehicleStatusCodesAsync(environment.DatabasePath));
        Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.StartsWith("Production seed created vehicle statuses", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Seed_keeps_an_existing_vehicle_status_and_any_other_status_and_adds_only_the_missing_ones()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        // Identifiers the seed would never choose itself, so a replaced row is visible.
        await MigrationTestDatabase.InsertVehicleStatusAsync(environment.DatabasePath, 42, VehicleStatusCodes.InService);
        await MigrationTestDatabase.InsertVehicleStatusAsync(environment.DatabasePath, 77, "LEGACY");

        await environment.Services.SeedProductionDataAsync();

        var statuses = await MigrationTestDatabase.VehicleStatusesAsync(environment.DatabasePath);
        Assert.Equal(
            [VehicleStatusCodes.Available, VehicleStatusCodes.InService, "LEGACY", VehicleStatusCodes.OnTrip],
            statuses.Select(status => status.Split('|')[1]));
        Assert.Contains($"42|{VehicleStatusCodes.InService}", statuses);
        Assert.Contains("77|LEGACY", statuses);
        var created = Assert.Single(
            environment.LoggerProvider.Entries,
            entry => entry.StartsWith("Production seed created vehicle statuses", StringComparison.Ordinal));
        Assert.DoesNotContain(VehicleStatusCodes.InService, created, StringComparison.Ordinal);
    }
}
