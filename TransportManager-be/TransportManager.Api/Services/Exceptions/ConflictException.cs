namespace TransportManager.Api.Services.Exceptions;

/// <summary>The request conflicts with the current state, for example a stale version.</summary>
public sealed class ConflictException(string code, string message)
    : ApplicationRejectionException(code, message);
