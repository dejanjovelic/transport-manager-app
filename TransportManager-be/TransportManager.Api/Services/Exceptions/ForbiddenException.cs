namespace TransportManager.Api.Services.Exceptions;

/// <summary>
/// The caller is not allowed to perform the operation. Created without a code, it produces an
/// empty <c>403</c>, like the authorization policies' own response.
/// </summary>
public sealed class ForbiddenException(string code, string message)
    : ApplicationRejectionException(code, message)
{
    public ForbiddenException()
        : this(string.Empty, string.Empty)
    {
    }
}
