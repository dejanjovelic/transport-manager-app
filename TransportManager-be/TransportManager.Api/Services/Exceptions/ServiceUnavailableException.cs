namespace TransportManager.Api.Services.Exceptions;

/// <summary>The operation could not run now and nothing was committed; it may be tried again.</summary>
public sealed class ServiceUnavailableException(string code, string message)
    : ApplicationRejectionException(code, message);
