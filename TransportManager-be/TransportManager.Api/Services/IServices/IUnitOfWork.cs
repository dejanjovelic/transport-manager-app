namespace TransportManager.Api.Services.IServices;

public interface IUnitOfWork
{
    Task<int> SaveAsync(CancellationToken cancellationToken = default);

    Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    Task CommitAsync(CancellationToken cancellationToken = default);

    Task RollbackAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards a failed attempt by disposing any open transaction and clearing
    /// tracked changes, so that a retry starts from a clean state.
    /// </summary>
    void DiscardFailedAttempt();
}
