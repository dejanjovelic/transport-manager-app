namespace TransportManager.Api.Services.Dtos.Authentication;

/// <summary>
/// Remaining session time in whole seconds, measured on the server when the response was
/// produced. The client converts it to local deadlines on receipt.
/// </summary>
public sealed record SessionLifetimeDto(
    int IdleExpiresInSeconds,
    int AbsoluteExpiresInSeconds,
    int WarningLeadSeconds);
