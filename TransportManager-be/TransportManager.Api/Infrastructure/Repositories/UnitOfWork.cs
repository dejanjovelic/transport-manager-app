using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Infrastructure.Repositories;

public sealed class UnitOfWork(AppDbContext dbContext) : IUnitOfWork
{
    private IDbContextTransaction? transaction;

    public Task<int> SaveAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (transaction is not null)
        {
            throw new InvalidOperationException("A transaction is already in progress.");
        }

        transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        var current = transaction
            ?? throw new InvalidOperationException("No transaction is in progress.");

        await current.CommitAsync(cancellationToken);
        transaction = null;
        await current.DisposeAsync();
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        var current = transaction
            ?? throw new InvalidOperationException("No transaction is in progress.");

        await current.RollbackAsync(cancellationToken);
        transaction = null;
        await current.DisposeAsync();
    }

    public void DiscardFailedAttempt()
    {
        var current = transaction;
        transaction = null;
        current?.Dispose();
        dbContext.ChangeTracker.Clear();
    }
}
