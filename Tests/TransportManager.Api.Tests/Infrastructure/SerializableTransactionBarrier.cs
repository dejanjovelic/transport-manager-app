using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>
/// Holds serializable transactions before <c>BEGIN</c> runs until a set number of them has
/// arrived, so concurrent requests are proven to have passed their pre-transaction checks
/// before any of them commits. The barrier is one-shot: after the release, every later
/// transaction (including a retried attempt) passes through without waiting.
/// </summary>
internal sealed class SerializableTransactionBarrier : DbTransactionInterceptor
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(10);
    private const string TimeoutMessage = "Not every expected transaction reached the barrier in time.";

    private readonly Lock gate = new();
    private int participants;
    private int arrived;
    private TaskCompletionSource? release;

    /// <summary>True once every armed participant has arrived and been released.</summary>
    public bool Released => release?.Task.IsCompletedSuccessfully == true;

    public void Arm(int participantCount)
    {
        lock (gate)
        {
            participants = participantCount;
            arrived = 0;
            release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default)
    {
        var wait = Arrive(eventData.IsolationLevel);
        if (wait is not null)
        {
            // A broken barrier fails the test instead of hanging it.
            try
            {
                await wait.WaitAsync(WaitTimeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException(TimeoutMessage);
            }
        }

        return result;
    }

    public override InterceptionResult<DbTransaction> TransactionStarting(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result)
    {
        var wait = Arrive(eventData.IsolationLevel);
        if (wait is not null && !wait.Wait(WaitTimeout))
        {
            throw new TimeoutException(TimeoutMessage);
        }

        return result;
    }

    private Task? Arrive(IsolationLevel isolationLevel)
    {
        if (isolationLevel != IsolationLevel.Serializable)
        {
            return null;
        }

        lock (gate)
        {
            if (release is null || release.Task.IsCompleted)
            {
                return null;
            }

            arrived++;
            if (arrived == participants)
            {
                release.SetResult();
            }

            return release.Task;
        }
    }
}
