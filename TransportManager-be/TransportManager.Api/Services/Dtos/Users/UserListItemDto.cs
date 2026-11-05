namespace TransportManager.Api.Services.Dtos.Users;

/// <param name="Role">The account's only role, or null when it has no role or several roles.</param>
/// <param name="IsLockedOut">Whether a lockout is running at the time of the read.</param>
/// <param name="MustChangePassword">Whether a mandatory password change is pending.</param>
public sealed record UserListItemDto(
    string Id,
    string Username,
    string FirstName,
    string LastName,
    string? Role,
    bool IsActive,
    string? Email,
    string? PhoneNumber,
    bool IsLockedOut,
    bool MustChangePassword);
