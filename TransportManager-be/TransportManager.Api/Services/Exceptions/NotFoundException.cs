namespace TransportManager.Api.Services.Exceptions;

/// <summary>The requested entity does not exist.</summary>
public sealed class NotFoundException(string code, string message)
    : ApplicationRejectionException(code, message);
