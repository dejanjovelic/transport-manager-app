using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = AuthenticationPolicies.Administrator)]
public sealed class UsersController(IUserManagementService userManagementService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<UserListDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<UserListDto>> GetUsers(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "Broj stranice mora biti najmanje 1.")]
        int page = 1,
        CancellationToken cancellationToken = default) =>
        await userManagementService.GetUsersAsync(page, cancellationToken);
}
