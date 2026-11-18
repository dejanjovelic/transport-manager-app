using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IUserManagementService
{
    /// <summary>
    /// Reads one page of the user list after the query's status, role, and search filters, in
    /// the query's order. The active-account count ignores the filters.
    /// </summary>
    Task<UserListDto> GetUsersAsync(UserListQuery query, CancellationToken cancellationToken = default);

    /// <summary>Reads one account; throws <c>USER_NOT_FOUND</c> when no account has this id.</summary>
    Task<UserDto> GetUserAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an active account with the requested role, a pending password change, and a
    /// server-generated temporary password, together with its audit entry, in one transaction.
    /// The acting administrator is re-checked inside that transaction.
    /// </summary>
    Task<CreateUserResponseDto> CreateUserAsync(
        ClaimsPrincipal actor,
        CreateUserRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an active account's first name, last name, email, and phone when the sent
    /// <c>ConcurrencyStamp</c> is still current, with its audit entry, in one transaction. Saving
    /// the same values is a no-op without a write or an audit entry. No session ends.
    /// </summary>
    Task<UserDto> UpdateUserProfileAsync(
        ClaimsPrincipal actor,
        string id,
        UpdateUserProfileRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces all roles of another administrator's active account with exactly the requested
    /// role when the sent <c>ConcurrencyStamp</c> is still current, unless that would leave no
    /// active administrator. A change rotates the security stamp, so every session of that user
    /// ends, and adds its audit entry, in one transaction. Saving the same single role is a no-op
    /// without a write, an audit entry, or an ended session.
    /// </summary>
    Task<UserDto> ChangeUserRoleAsync(
        ClaimsPrincipal actor,
        string id,
        ChangeUserRoleRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deactivates another administrator's active account, unless that would leave no active
    /// administrator. It rotates the security stamp, so every session of that user ends, and adds
    /// its audit entry without a reason, in one transaction. No version is used: the state is
    /// checked on data read inside the transaction.
    /// </summary>
    Task<UserDto> DeactivateUserAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reactivates a deactivated account while fewer than six accounts are active. It replaces the
    /// password with a server-generated temporary password that must be changed at the next
    /// sign-in, clears the lockout and the failed-access count, rotates the security stamp, and
    /// adds its audit entry, in one transaction. No version is used: the state is checked on data
    /// read inside the transaction.
    /// </summary>
    Task<CreateUserResponseDto> ReactivateUserAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resets the password of another active account. It replaces the password with a
    /// server-generated temporary password that must be changed at the next sign-in, clears the
    /// lockout and the failed-access count, rotates the security stamp so that every session of
    /// the user ends, and adds its audit entry, in one transaction. No version is used: the state
    /// is checked on data read inside the transaction, and a repeated reset runs again.
    /// </summary>
    Task<CreateUserResponseDto> ResetUserPasswordAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends the running lockout of another active account: it clears the lockout and the
    /// failed-access count and adds its audit entry, in one transaction. The password and the
    /// security stamp stay unchanged, so no session ends. An account that is not locked is
    /// returned unchanged, without a write or an audit entry. No version is used: the state is
    /// checked on data read inside the transaction.
    /// </summary>
    Task<UserDto> UnlockUserAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default);
}
