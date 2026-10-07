using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

public sealed class AuthenticationService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ILogger<AuthenticationService> logger)
    : TransportManager.Api.Services.IServices.IAuthenticationService
{
    public async Task<AuthenticationResult> SignInAsync(
        SignInRequestDto request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var submittedUsername = request.Username.Trim();
        var user = await userManager.FindByNameAsync(submittedUsername);

        if (user is null)
        {
            LogFailure("UnknownUser");
            return AuthenticationResult.Failed;
        }

        if (!user.IsActive)
        {
            LogFailure("InactiveUser", user.Id);
            return AuthenticationResult.Failed;
        }

        var passwordResult = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);

        if (!passwordResult.Succeeded)
        {
            LogFailure(passwordResult.IsLockedOut ? "LockedOut" : "InvalidPassword", user.Id);
            return AuthenticationResult.Failed;
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1)
        {
            LogFailure("InvalidRoleAssignment", user.Id);
            return AuthenticationResult.Failed;
        }

        await signInManager.SignInAsync(
            user,
            new AuthenticationProperties
            {
                AllowRefresh = false,
                IsPersistent = false
            });

        logger.LogInformation("User {UserId} signed in successfully", user.Id);
        return AuthenticationResult.Success(ToSession(user, roles[0]));
    }

    public async Task<CurrentSessionDto?> GetCurrentSessionAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.GetUserAsync(principal);
        if (user is null || !user.IsActive)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        return roles.Count == 1 ? ToSession(user, roles[0]) : null;
    }

    private static CurrentSessionDto ToSession(ApplicationUser user, string role) => new(
        user.UserName!,
        user.FirstName,
        user.LastName,
        role,
        user.MustChangePassword);

    private void LogFailure(string reason, string? userId = null)
    {
        if (userId is null)
        {
            logger.LogWarning("Sign-in failed with reason {Reason}", reason);
            return;
        }

        logger.LogWarning(
            "Sign-in failed for user {UserId} with reason {Reason}",
            userId,
            reason);
    }
}
