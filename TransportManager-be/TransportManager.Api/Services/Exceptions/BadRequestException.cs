namespace TransportManager.Api.Services.Exceptions;

/// <summary>The request breaks a state or business rule.</summary>
public sealed class BadRequestException(string code, string message)
    : ApplicationRejectionException(code, message);
