namespace TransportManager.Api.Services.Models;

public sealed record RecoverableAdministrator(
    string Username,
    bool IsActive,
    bool IsLockedOut);
