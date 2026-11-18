using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransportManager.Api.Controllers.ModelBinding;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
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
        [ModelBinder(typeof(EnumNameModelBinder))] UserStatusFilter status = UserStatusFilter.Active,
        [ModelBinder(typeof(EnumNameModelBinder))] UserRoleFilter? role = null,
        [FromQuery] string? search = null,
        [ModelBinder(typeof(EnumNameModelBinder))] UserSort sort = UserSort.LastName,
        CancellationToken cancellationToken = default) =>
        await userManagementService.GetUsersAsync(
            new UserListQuery(page, status, role, search, sort),
            cancellationToken);

    [HttpGet("{id}")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<UserDto>> GetUser(string id, CancellationToken cancellationToken) =>
        await userManagementService.GetUserAsync(id, cancellationToken);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<CreateUserResponseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CreateUserResponseDto>> CreateUser(
        CreateUserRequestDto request,
        CancellationToken cancellationToken)
    {
        var created = await userManagementService.CreateUserAsync(User, request, cancellationToken);
        return CreatedAtAction(nameof(GetUser), new { id = created.User.Id }, created);
    }

    [HttpPut("{id}/profile")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<UserDto>> UpdateUserProfile(
        string id,
        UpdateUserProfileRequestDto request,
        CancellationToken cancellationToken) =>
        await userManagementService.UpdateUserProfileAsync(User, id, request, cancellationToken);

    [HttpPut("{id}/role")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<UserDto>> ChangeUserRole(
        string id,
        ChangeUserRoleRequestDto request,
        CancellationToken cancellationToken) =>
        await userManagementService.ChangeUserRoleAsync(User, id, request, cancellationToken);

    [HttpPost("{id}/deactivate")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<UserDto>> DeactivateUser(string id, CancellationToken cancellationToken) =>
        await userManagementService.DeactivateUserAsync(User, id, cancellationToken);

    [HttpPost("{id}/reactivate")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<CreateUserResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CreateUserResponseDto>> ReactivateUser(string id, CancellationToken cancellationToken) =>
        await userManagementService.ReactivateUserAsync(User, id, cancellationToken);

    [HttpPost("{id}/password-reset")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<CreateUserResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CreateUserResponseDto>> ResetUserPassword(string id, CancellationToken cancellationToken) =>
        await userManagementService.ResetUserPasswordAsync(User, id, cancellationToken);

    [HttpPost("{id}/unlock")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<UserDto>> UnlockUser(string id, CancellationToken cancellationToken) =>
        await userManagementService.UnlockUserAsync(User, id, cancellationToken);
}
