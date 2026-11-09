namespace TransportManager.Api.Services.Dtos.Users;

/// <summary>
/// One user account as returned by the single-user read and by user-management writes. It has
/// the list row's fields plus the version token that later writes send back. The security stamp
/// is never part of it.
/// </summary>
/// <param name="Role">The account's only role, or null when it has no role or several roles.</param>
/// <param name="IsLockedOut">Whether a lockout is running at the time of the read.</param>
/// <param name="MustChangePassword">Whether a mandatory password change is pending.</param>
/// <param name="ConcurrencyStamp">Identity's version token; it changes with every write to the account.</param>
public sealed record UserDto(
    string Id,
    string Username,
    string FirstName,
    string LastName,
    string? Role,
    bool IsActive,
    string? Email,
    string? PhoneNumber,
    bool IsLockedOut,
    bool MustChangePassword,
    string ConcurrencyStamp);
