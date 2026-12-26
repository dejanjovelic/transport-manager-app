using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Services;

/// <summary>Runs a database operation with the busy retry; when the retries run out, throws <c>DATABASE_BUSY</c>.</summary>
internal static class DatabaseBusyRetry
{
    public static async Task<T> ExecuteOrThrowBusyAsync<T>(
        this SqliteBusyRetryPolicy retryPolicy,
        IUnitOfWork unitOfWork,
        string operationName,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await retryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
                operationName,
                operation,
                unitOfWork.DiscardFailedAttempt,
                cancellationToken);
        }
        catch (Exception exception) when (SqliteBusyRetryPolicy.IsBusy(exception))
        {
            throw new ServiceUnavailableException(
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }
    }
}