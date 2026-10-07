using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

[ApiController]
[Route("api/application")]
[Authorize(Policy = AuthenticationPolicies.NormalSession)]
public sealed class ApplicationAccessController : ControllerBase
{
    [HttpGet("access")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult VerifyAccess() => NoContent();
}
