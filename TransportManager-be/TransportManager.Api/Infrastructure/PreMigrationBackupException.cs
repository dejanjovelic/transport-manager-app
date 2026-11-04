namespace TransportManager.Api.Infrastructure;

public sealed class PreMigrationBackupException(string message, Exception? innerException)
    : Exception(message, innerException);
