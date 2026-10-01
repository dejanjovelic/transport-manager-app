using Microsoft.Data.Sqlite;

namespace TransportManager.Api.Infrastructure;

public sealed class SqliteBusyRetryPolicy(ILogger<SqliteBusyRetryPolicy> logger)
{
    private const int MaxRetryAttempts = 2;
    private const int MinimumDelayMilliseconds = 100;
    private const int MaximumDelayMilliseconds = 250;

    public async Task<T> ExecuteWhenFailureGuaranteesNoCommitAsync<T>(
        string operationName,
        Func<CancellationToken, Task<T>> operation,
        Action? resetStateAfterBusyFailure = null,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation(cancellationToken);
            }
            catch (Exception exception) when (IsBusy(exception))
            {
                resetStateAfterBusyFailure?.Invoke();

                if (attempt > MaxRetryAttempts)
                {
                    logger.LogError(
                        "SQLite operation {OperationName} exhausted its retry budget after {AttemptCount} attempts",
                        operationName,
                        attempt);
                    throw;
                }

                var delayMilliseconds = Random.Shared.Next(
                    MinimumDelayMilliseconds,
                    MaximumDelayMilliseconds + 1);

                logger.LogWarning(
                    "SQLite operation {OperationName} was busy on attempt {AttemptNumber}; retrying ({RetryAttempt}/{MaxRetryAttempts}) after {DelayMilliseconds} ms",
                    operationName,
                    attempt,
                    attempt,
                    MaxRetryAttempts,
                    delayMilliseconds);

                await Task.Delay(delayMilliseconds, cancellationToken);
            }
        }
    }

    internal static bool IsBusy(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqliteException sqliteException
                && (sqliteException.SqliteErrorCode == 5
                    || (sqliteException.SqliteExtendedErrorCode & 0xFF) == 5))
            {
                return true;
            }
        }

        return false;
    }
}
