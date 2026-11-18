using Microsoft.Data.Sqlite;

namespace TransportManager.Api.Tests.Infrastructure;

/// <summary>
/// Makes the audit insert for one user fail, but only after that user's row already shows a
/// completed password replacement inside the same transaction: a new password hash, a required
/// password change, no lockout, and no failed attempts. A workflow that wrote the audit entry
/// before replacing the password would not trip it, so the request would succeed and the test
/// would fail. The trigger lives in the test's own database file, which no other test uses.
/// </summary>
internal static class AuditWriteFailure
{
    public const string Message = "Injected audit write failure after the password replacement.";

    public static async Task InstallAfterPasswordReplacementAsync(
        string databasePath,
        string userId,
        string originalPasswordHash)
    {
        // Ids are GUIDs and hashes are Base64, so neither can contain a quote.
        Assert.DoesNotContain('\'', userId);
        Assert.DoesNotContain('\'', originalPasswordHash);

        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "CREATE TRIGGER FailAuditAfterPasswordReplacement BEFORE INSERT ON AuditEntries "
            + $"WHEN NEW.EntityId = '{userId}' AND EXISTS (SELECT 1 FROM AspNetUsers WHERE Id = '{userId}' "
            + $"AND PasswordHash IS NOT '{originalPasswordHash}' AND MustChangePassword = 1 "
            + "AND LockoutEnd IS NULL AND AccessFailedCount = 0) "
            + $"BEGIN SELECT RAISE(ABORT, '{Message}'); END;";
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Whether a logged exception, or one of its inner exceptions, is the injected failure.</summary>
    public static bool WasLogged(ListLoggerProvider loggerProvider) =>
        loggerProvider.Records.Any(record =>
        {
            for (var exception = record.Exception; exception is not null; exception = exception.InnerException)
            {
                if (exception.Message.Contains(Message, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        });
}
