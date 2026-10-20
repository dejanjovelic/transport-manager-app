using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Tests.Infrastructure;

public sealed class UnitOfWorkTests
{
    [Fact]
    public async Task Commit_persists_saved_changes()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var unitOfWork = environment.Services.GetRequiredService<IUnitOfWork>();
        var dbContext = environment.Services.GetRequiredService<AppDbContext>();

        await unitOfWork.BeginTransactionAsync();
        dbContext.Roles.Add(CreateRole("Committed"));
        await unitOfWork.SaveAsync();
        await unitOfWork.CommitAsync();

        await using var otherDbContext = CreateSeparateDbContext(environment);
        Assert.True(await otherDbContext.Roles.AnyAsync(role => role.Name == "Committed"));
    }

    [Fact]
    public async Task Rollback_discards_saved_changes()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var unitOfWork = environment.Services.GetRequiredService<IUnitOfWork>();
        var dbContext = environment.Services.GetRequiredService<AppDbContext>();

        await unitOfWork.BeginTransactionAsync();
        dbContext.Roles.Add(CreateRole("RolledBack"));
        await unitOfWork.SaveAsync();
        await unitOfWork.RollbackAsync();

        dbContext.ChangeTracker.Clear();
        Assert.False(await dbContext.Roles.AnyAsync(role => role.Name == "RolledBack"));
    }

    [Fact]
    public async Task DiscardFailedAttempt_ends_open_transaction_and_clears_tracked_entities()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var unitOfWork = environment.Services.GetRequiredService<IUnitOfWork>();
        var dbContext = environment.Services.GetRequiredService<AppDbContext>();

        await unitOfWork.BeginTransactionAsync();
        dbContext.Roles.Add(CreateRole("Discarded"));
        await unitOfWork.SaveAsync();

        unitOfWork.DiscardFailedAttempt();

        Assert.Null(dbContext.Database.CurrentTransaction);
        Assert.Empty(dbContext.ChangeTracker.Entries());
        Assert.False(await dbContext.Roles.AnyAsync(role => role.Name == "Discarded"));

        await unitOfWork.BeginTransactionAsync();
        dbContext.Roles.Add(CreateRole("NextAttempt"));
        await unitOfWork.SaveAsync();
        await unitOfWork.CommitAsync();

        dbContext.ChangeTracker.Clear();
        Assert.True(await dbContext.Roles.AnyAsync(role => role.Name == "NextAttempt"));
    }

    [Fact]
    public async Task Begin_throws_when_a_transaction_is_already_open()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var unitOfWork = environment.Services.GetRequiredService<IUnitOfWork>();

        await unitOfWork.BeginTransactionAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => unitOfWork.BeginTransactionAsync());
    }

    [Fact]
    public async Task Commit_throws_when_no_transaction_is_open()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var unitOfWork = environment.Services.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => unitOfWork.CommitAsync());
    }

    private static IdentityRole CreateRole(string name) => new(name)
    {
        NormalizedName = name.ToUpperInvariant()
    };

    // Unpooled: always a distinct physical connection, and none is left in a pool that
    // the environment does not clear when it deletes its database.
    private static AppDbContext CreateSeparateDbContext(TestEnvironment environment) => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={environment.DatabasePath};Pooling=False")
            .Options);
}
