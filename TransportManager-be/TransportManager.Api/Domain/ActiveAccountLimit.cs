namespace TransportManager.Api.Domain;

/// <summary>
/// The LAN edition permits at most six active accounts. Every account with
/// <c>IsActive = true</c> counts, whatever its roles.
/// </summary>
public static class ActiveAccountLimit
{
    public const int Maximum = 6;

    /// <summary>Whether more accounts are active than the limit permits.</summary>
    public static bool IsExceeded(int activeAccountCount) => activeAccountCount > Maximum;

    /// <summary>
    /// Whether no further account may become active: creation and reactivation are rejected
    /// while this many or more accounts are active.
    /// </summary>
    public static bool IsReached(int activeAccountCount) => activeAccountCount >= Maximum;
}
