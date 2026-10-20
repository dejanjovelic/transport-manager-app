namespace TransportManager.Api.LocalCommands.Models;

public sealed record LocalDatabaseFile(LocalDatabaseFileStatus Status, string? FullPath);
