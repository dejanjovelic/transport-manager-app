namespace TransportManager.Api.Services.Dtos.Authentication;

public sealed record CurrentSessionDto(
    string Username,
    string FirstName,
    string LastName,
    string Role,
    bool RequiresPasswordChange,
    int IdleExpiresInSeconds,
    int AbsoluteExpiresInSeconds,
    int WarningLeadSeconds);
