using TransportManager.Api.Services.Dtos.Authentication;

namespace TransportManager.Api.Services.Models;

public sealed record AuthenticationResult(bool Succeeded, CurrentSessionDto? Session)
{
    public static AuthenticationResult Failed { get; } = new(false, null);

    public static AuthenticationResult Success(CurrentSessionDto session) => new(true, session);
}
