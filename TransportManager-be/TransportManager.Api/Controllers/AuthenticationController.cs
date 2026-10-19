using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthenticationController(
    IAuthenticationService authenticationService,
    IAntiforgery antiforgery) : ControllerBase
{
    private static readonly ApiErrorDto SignInFailed = new(
        "SIGN_IN_FAILED",
        "Prijava nije uspela. Proverite korisničko ime i lozinku.");

    private static readonly ApiErrorDto PasswordConfirmationMismatch = new(
        "PASSWORD_CONFIRMATION_MISMATCH",
        "Nova lozinka i potvrda lozinke se ne podudaraju.");

    private static readonly ApiErrorDto PasswordPolicyViolation = new(
        "PASSWORD_POLICY_VIOLATION",
        "Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.");

    private static readonly ApiErrorDto PasswordReused = new(
        "PASSWORD_REUSED",
        "Nova lozinka mora biti različita od privremene lozinke.");

    private static readonly ApiErrorDto PasswordChangeLocked = new(
        "PASSWORD_CHANGE_LOCKED",
        "Previše neuspešnih pokušaja. Promena lozinke i prijava su privremeno onemogućene. Pokušajte ponovo za 15 minuta.");

    private static readonly ApiErrorDto CurrentPasswordIncorrect = new(
        "CURRENT_PASSWORD_INCORRECT",
        "Trenutna lozinka nije ispravna.");

    private static readonly ApiErrorDto PasswordUnchanged = new(
        "PASSWORD_UNCHANGED",
        "Nova lozinka mora biti različita od trenutne lozinke.");

    [AllowAnonymous]
    [HttpGet("antiforgery")]
    [ProducesResponseType<AntiforgeryTokenDto>(StatusCodes.Status200OK)]
    public ActionResult<AntiforgeryTokenDto> GetAntiforgeryToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new AntiforgeryTokenDto(tokens.RequestToken!));
    }

    [AllowAnonymous]
    [HttpPost("sign-in")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<CurrentSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CurrentSessionDto>> SignIn(
        SignInRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await authenticationService.SignInAsync(request, cancellationToken);
        return result.Succeeded
            ? Ok(result.Session)
            : Unauthorized(SignInFailed);
    }

    [Authorize(Policy = AuthenticationPolicies.RecognizedSession)]
    [HttpGet("session")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<CurrentSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CurrentSessionDto>> GetSession(
        CancellationToken cancellationToken)
    {
        var session = await authenticationService.GetCurrentSessionAsync(
            User,
            cancellationToken);
        return session is null ? Unauthorized() : Ok(session);
    }

    [Authorize(Policy = AuthenticationPolicies.RecognizedSession)]
    [HttpPost("session/activity")]
    [ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<SessionLifetimeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<SessionLifetimeDto>> RenewSession(
        CancellationToken cancellationToken)
    {
        var lifetime = await authenticationService.RenewSessionAsync(User, cancellationToken);
        return lifetime is null ? Unauthorized() : Ok(lifetime);
    }

    [Authorize(Policy = AuthenticationPolicies.RestrictedSession)]
    [HttpPost("mandatory-password-change")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ReplaceTemporaryPassword(
        MandatoryPasswordChangeRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await authenticationService.ReplaceTemporaryPasswordAsync(
            User,
            request,
            cancellationToken);

        return result switch
        {
            MandatoryPasswordChangeResult.Succeeded => NoContent(),
            MandatoryPasswordChangeResult.ConfirmationMismatch => BadRequest(PasswordConfirmationMismatch),
            MandatoryPasswordChangeResult.PolicyViolation => BadRequest(PasswordPolicyViolation),
            MandatoryPasswordChangeResult.PasswordReused => BadRequest(PasswordReused),
            MandatoryPasswordChangeResult.NotRestricted => Forbid(),
            _ => Unauthorized()
        };
    }

    [Authorize(Policy = AuthenticationPolicies.NormalSession)]
    [HttpPost("password-change")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ChangePassword(
        PasswordChangeRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await authenticationService.ChangePasswordAsync(
            User,
            request,
            cancellationToken);

        return result switch
        {
            PasswordChangeResult.Succeeded => NoContent(),
            PasswordChangeResult.ConfirmationMismatch => BadRequest(PasswordConfirmationMismatch),
            PasswordChangeResult.PolicyViolation => BadRequest(PasswordPolicyViolation),
            PasswordChangeResult.ChangeLocked => BadRequest(PasswordChangeLocked),
            PasswordChangeResult.CurrentPasswordIncorrect => BadRequest(CurrentPasswordIncorrect),
            PasswordChangeResult.PasswordUnchanged => BadRequest(PasswordUnchanged),
            PasswordChangeResult.NotNormalSession => Forbid(),
            _ => Unauthorized()
        };
    }

    [Authorize(Policy = AuthenticationPolicies.RecognizedSession)]
    [HttpPost("sign-out")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> SignOutCurrentUser(CancellationToken cancellationToken)
    {
        return await authenticationService.SignOutAsync(User, cancellationToken)
            ? NoContent()
            : Unauthorized();
    }
}
