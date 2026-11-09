namespace TransportManager.Api.Services.Exceptions;

/// <summary>
/// The caller's session is no longer recognized, for example because the acting account was
/// deactivated or its security stamp changed after the request was authenticated. The response
/// has an empty body, like the authorization policies' own <c>401</c>.
/// </summary>
public sealed class UnauthorizedException() : ApplicationRejectionException(string.Empty, string.Empty);
