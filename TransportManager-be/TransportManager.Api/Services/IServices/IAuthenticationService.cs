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

    Task<MandatoryPasswordChangeResult> ReplaceTemporaryPasswordAsync(
        ClaimsPrincipal principal,
        MandatoryPasswordChangeRequestDto request,
        CancellationToken cancellationToken = default);
}
