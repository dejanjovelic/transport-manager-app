namespace TransportManager.Api.Services.Exceptions;

/// <summary>The caller is not allowed to perform the operation.</summary>
public sealed class ForbiddenException(string code, string message)
    : ApplicationRejectionException(code, message);
