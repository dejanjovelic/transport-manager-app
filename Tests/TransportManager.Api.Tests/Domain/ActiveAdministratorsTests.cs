using TransportManager.Api.Domain;

namespace TransportManager.Api.Tests.Domain;

/// <summary>
/// The last-active-administrator rule. Through the API it cannot return its rejection: the acting
/// administrator is re-checked first and is an active administrator other than the target, so
/// the rule is tested here (see the Slice 06 implementation record).
/// </summary>
public sealed class ActiveAdministratorsTests
{
    [Theory]
    [InlineData(true, new[] { UserRoles.Administrator }, true)]
    [InlineData(false, new[] { UserRoles.Administrator }, false)]
    [InlineData(true, new string[0], false)]
    [InlineData(true, new[] { UserRoles.Administrator, UserRoles.Viewer }, false)]
    [InlineData(true, new[] { UserRoles.Operator }, false)]
    [InlineData(true, new[] { UserRoles.Viewer }, false)]
    public void Only_an_active_account_whose_only_role_is_administrator_counts(bool isActive, string[] roles, bool counts) =>
        Assert.Equal(counts, ActiveAdministrators.Counts(isActive, roles));

    [Fact]
    public void Locked_and_pending_password_change_administrators_count_because_only_activity_and_role_decide()
    {
        // Lockout and a pending password change are not inputs of the rule: an active account
        // whose only role is Administrator counts whatever those flags are.
        Assert.True(ActiveAdministrators.Counts(isActive: true, [UserRoles.Administrator]));
        Assert.False(ActiveAdministrators.WouldLeaveNone(targetCounts: true, UserRoles.Operator, otherActiveAdministrators: 1));
    }

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public void Demoting_the_only_active_administrator_would_leave_none(string newRole) =>
        Assert.True(ActiveAdministrators.WouldLeaveNone(targetCounts: true, newRole, otherActiveAdministrators: 0));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Demoting_one_of_several_active_administrators_is_allowed(int others) =>
        Assert.False(ActiveAdministrators.WouldLeaveNone(targetCounts: true, UserRoles.Viewer, others));

    [Fact]
    public void Keeping_the_administrator_role_never_triggers_the_rule() =>
        Assert.False(ActiveAdministrators.WouldLeaveNone(targetCounts: true, UserRoles.Administrator, otherActiveAdministrators: 0));

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    [InlineData(UserRoles.Administrator)]
    public void A_target_that_does_not_count_never_triggers_the_rule(string newRole)
    {
        // An operator, a deactivated account, or a Neispravna uloga account (no role or several
        // roles), even when no other active administrator exists.
        Assert.False(ActiveAdministrators.WouldLeaveNone(targetCounts: false, newRole, otherActiveAdministrators: 0));
    }

    [Fact]
    public void Deactivating_the_only_active_administrator_would_leave_none() =>
        Assert.True(ActiveAdministrators.WouldDeactivationLeaveNone(targetCounts: true, otherActiveAdministrators: 0));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Deactivating_one_of_several_active_administrators_is_allowed(int others) =>
        Assert.False(ActiveAdministrators.WouldDeactivationLeaveNone(targetCounts: true, others));

    [Theory]
    [InlineData("")]
    [InlineData("Administrator,Viewer")]
    [InlineData("Operator")]
    [InlineData("Viewer")]
    public void Deactivating_an_operator_or_an_invalid_role_account_never_triggers_the_rule(string roleList) =>
        Assert.False(ActiveAdministrators.WouldDeactivationLeaveNone(
            ActiveAdministrators.Counts(isActive: true, roleList.Split(',', StringSplitOptions.RemoveEmptyEntries)),
            otherActiveAdministrators: 0));

    [Theory]
    [InlineData("")]
    [InlineData("Administrator,Viewer")]
    [InlineData("Operator")]
    public void Correcting_an_invalid_role_account_or_changing_an_operator_is_skipped(string roleList) =>
        Assert.False(ActiveAdministrators.WouldLeaveNone(
            ActiveAdministrators.Counts(isActive: true, roleList.Split(',', StringSplitOptions.RemoveEmptyEntries)),
            UserRoles.Viewer,
            otherActiveAdministrators: 0));
}
