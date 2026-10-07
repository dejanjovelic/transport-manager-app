using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.IServices;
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
}
