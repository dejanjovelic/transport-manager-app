using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IAuthenticationService
{
    Task<AuthenticationResult> SignInAsync(
        SignInRequestDto request,
        CancellationToken cancellationToken = default);

    Task<CurrentSessionDto?> GetCurrentSessionAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Renews the idle period of the current session after genuine user activity, capped at
    /// the session's absolute deadline. Returns <see langword="null"/> when the session is no
    /// longer valid; no new session is created in that case.
    /// </summary>
    Task<SessionLifetimeDto?> RenewSessionAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default);

    Task<MandatoryPasswordChangeResult> ReplaceTemporaryPasswordAsync(
        ClaimsPrincipal principal,
        MandatoryPasswordChangeRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the password of a user in a normal session after verifying the current
    /// password, and ends every session of that user on success.
    /// </summary>
    Task<PasswordChangeResult> ChangePasswordAsync(
        ClaimsPrincipal principal,
        PasswordChangeRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends every session of the signed-in user. Returns <see langword="false"/> when the
    /// principal does not identify an existing user.
    /// </summary>
    Task<bool> SignOutAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default);
}
