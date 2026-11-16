namespace TransportManager.Api.Domain;

/// <summary>
/// The system must always keep at least one active administrator: an account with
/// <c>IsActive = true</c> whose only role is <c>Administrator</c>. A temporarily locked account
/// and an account with a pending password change count; a deactivated account and an account
/// with no role or several roles do not.
/// </summary>
public static class ActiveAdministrators
{
    /// <summary>Whether an account counts as an active administrator.</summary>
    public static bool Counts(bool isActive, IList<string> roles) =>
        isActive
        && UserRoles.TryGetSingleRole(roles, out var role)
        && role == UserRoles.Administrator;

    /// <summary>
    /// Whether giving the target the new role would leave no active administrator. Only a
    /// target that counts now and would stop counting can trigger it, so correcting an account
    /// without exactly one role or changing an operator's role never does.
    /// </summary>
    /// <param name="targetCounts">Whether the target counts as an active administrator now.</param>
    /// <param name="newRole">The canonical role the target would have.</param>
    /// <param name="otherActiveAdministrators">Active administrators other than the target.</param>
    public static bool WouldLeaveNone(bool targetCounts, string newRole, int otherActiveAdministrators) =>
        targetCounts
        && newRole != UserRoles.Administrator
        && otherActiveAdministrators == 0;

    /// <summary>
    /// Whether deactivating the target would leave no active administrator. Only a target that
    /// counts now can trigger it, so deactivating an operator or an account without exactly one
    /// role never does.
    /// </summary>
    /// <param name="targetCounts">Whether the target counts as an active administrator now.</param>
    /// <param name="otherActiveAdministrators">Active administrators other than the target.</param>
    public static bool WouldDeactivationLeaveNone(bool targetCounts, int otherActiveAdministrators) =>
        targetCounts && otherActiveAdministrators == 0;
}
