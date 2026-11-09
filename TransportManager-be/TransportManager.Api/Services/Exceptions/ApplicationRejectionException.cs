namespace TransportManager.Api.Services.Exceptions;

/// <summary>
/// An expected rejection of an application operation. It carries a stable, machine-readable
/// code and a Serbian message for the user; the global exception handler chooses the HTTP
/// status from the concrete type. A rejection without a code has an empty response body.
/// </summary>
public abstract class ApplicationRejectionException(string code, string message)
    : Exception(message)
{
    public string Code { get; } = code;

    public bool HasBody => Code.Length > 0;
}
