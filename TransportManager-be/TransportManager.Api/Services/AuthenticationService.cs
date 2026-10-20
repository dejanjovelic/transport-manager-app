using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

public sealed class AuthenticationService(
    IUnitOfWork unitOfWork,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IOptions<SessionLifetimeOptions> sessionLifetimeOptions,
    IOptionsMonitor<CookieAuthenticationOptions> cookieOptions,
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
        if (!UserRoles.TryGetSingleRole(roles, out var role))
        {
            LogFailure("InvalidRoleAssignment", user.Id);
            return AuthenticationResult.Failed;
        }

        var now = GetUtcNow();
        var properties = SessionLifetime.CreateSignInProperties(sessionLifetimeOptions.Value, now);
        await signInManager.SignInAsync(user, properties);

        logger.LogInformation("User {UserId} signed in successfully", user.Id);
        return AuthenticationResult.Success(ToSession(
            user,
            role,
            SessionLifetime.Describe(properties, sessionLifetimeOptions.Value, now)));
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

        var properties = await AuthenticateCurrentTicketAsync();
        if (properties is null)
        {
            return null;
        }

        // Reading the session is passive: the ticket and its idle deadline are left unchanged.
        var roles = await userManager.GetRolesAsync(user);
        return UserRoles.TryGetSingleRole(roles, out var role)
            ? ToSession(
                user,
                role,
                SessionLifetime.Describe(properties, sessionLifetimeOptions.Value, GetUtcNow()))
            : null;
    }

    public async Task<SessionLifetimeDto?> RenewSessionAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.GetUserAsync(principal);
        if (user is null || !user.IsActive)
        {
            return null;
        }

        var properties = await AuthenticateCurrentTicketAsync();
        var now = GetUtcNow();
        if (properties is null
            || !SessionLifetime.TryRenewIdlePeriod(properties, sessionLifetimeOptions.Value, now))
        {
            return null;
        }

        // Reissues the same principal with the same absolute deadline; only the idle
        // deadline moves.
        await signInManager.Context.SignInAsync(
            IdentityConstants.ApplicationScheme,
            principal,
            properties);

        logger.LogDebug("Session idle period renewed for user {UserId}", user.Id);
        return SessionLifetime.Describe(properties, sessionLifetimeOptions.Value, now);
    }

    private async Task<AuthenticationProperties?> AuthenticateCurrentTicketAsync()
    {
        // The cookie handler caches its result per request, so this does not validate twice.
        var authentication = await signInManager.Context.AuthenticateAsync(
            IdentityConstants.ApplicationScheme);
        return authentication.Succeeded ? authentication.Properties : null;
    }

    // The same clock the cookie handler uses to validate ticket expiry.
    private DateTimeOffset GetUtcNow() =>
        (cookieOptions.Get(IdentityConstants.ApplicationScheme).TimeProvider ?? TimeProvider.System)
        .GetUtcNow();

    public async Task<MandatoryPasswordChangeResult> ReplaceTemporaryPasswordAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        MandatoryPasswordChangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.GetUserAsync(principal);
        if (user is null || !user.IsActive)
        {
            return RejectPasswordChange(MandatoryPasswordChangeResult.SessionNotRecognized, user?.Id);
        }

        if (!user.MustChangePassword)
        {
            return RejectPasswordChange(MandatoryPasswordChangeResult.NotRestricted, user.Id);
        }

        if (!string.Equals(request.NewPassword, request.ConfirmNewPassword, StringComparison.Ordinal))
        {
            return RejectPasswordChange(MandatoryPasswordChangeResult.ConfirmationMismatch, user.Id);
        }

        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, request.NewPassword);
            if (!validation.Succeeded)
            {
                return RejectPasswordChange(MandatoryPasswordChangeResult.PolicyViolation, user.Id);
            }
        }

        if (await userManager.CheckPasswordAsync(user, request.NewPassword))
        {
            return RejectPasswordChange(MandatoryPasswordChangeResult.PasswordReused, user.Id);
        }

        var userId = user.Id;
        var result = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "TemporaryPasswordReplacementTransaction",
            retryCancellationToken => ReplaceTemporaryPasswordOnceAsync(
                userId,
                request.NewPassword,
                retryCancellationToken),
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

        if (result != MandatoryPasswordChangeResult.Succeeded)
        {
            return RejectPasswordChange(result, userId);
        }

        await signInManager.SignOutAsync();
        logger.LogInformation("User {UserId} replaced the temporary password", userId);
        return result;
    }

    private async Task<MandatoryPasswordChangeResult> ReplaceTemporaryPasswordOnceAsync(
        string userId,
        string newPassword,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: the user entity
        // loaded by the security stamp validator is dropped and the read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var user = await userManager.FindByIdAsync(userId);
            if (user is null || !user.IsActive || !user.MustChangePassword)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return user is { IsActive: true }
                    ? MandatoryPasswordChangeResult.NotRestricted
                    : MandatoryPasswordChangeResult.SessionNotRecognized;
            }

            // Both password operations rotate the security stamp, which revokes every
            // existing session of this user on its next request.
            EnsureSucceeded(await userManager.RemovePasswordAsync(user));
            EnsureSucceeded(await userManager.AddPasswordAsync(user, newPassword));

            user.MustChangePassword = false;
            EnsureSucceeded(await userManager.UpdateAsync(user));

            await unitOfWork.CommitAsync(cancellationToken);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }

        // No SQLite operation follows the successful commit, so a busy exception
        // escaping this attempt necessarily occurred before commit completed.
        return MandatoryPasswordChangeResult.Succeeded;
    }

    public async Task<PasswordChangeResult> ChangePasswordAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        PasswordChangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.GetUserAsync(principal);
        var sessionStamp = principal.FindFirst(
            userManager.Options.ClaimsIdentity.SecurityStampClaimType)?.Value;
        if (user is null || sessionStamp is null)
        {
            return RejectVoluntaryPasswordChange(PasswordChangeResult.SessionNotRecognized, user?.Id);
        }

        if (!string.Equals(request.NewPassword, request.ConfirmNewPassword, StringComparison.Ordinal))
        {
            return RejectVoluntaryPasswordChange(PasswordChangeResult.ConfirmationMismatch, user.Id);
        }

        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, request.NewPassword);
            if (!validation.Succeeded)
            {
                return RejectVoluntaryPasswordChange(PasswordChangeResult.PolicyViolation, user.Id);
            }
        }

        var userId = user.Id;
        var result = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "PasswordChangeTransaction",
            retryCancellationToken => ChangePasswordOnceAsync(
                userId,
                sessionStamp,
                request,
                retryCancellationToken),
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

        if (result != PasswordChangeResult.Succeeded)
        {
            return RejectVoluntaryPasswordChange(result, userId);
        }

        await signInManager.SignOutAsync();
        logger.LogInformation("User {UserId} changed the password", userId);
        return result;
    }

    private async Task<PasswordChangeResult> ChangePasswordOnceAsync(
        string userId,
        string sessionStamp,
        PasswordChangeRequestDto request,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: the user entity
        // loaded by the security stamp validator is dropped and the reads below are fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var user = await userManager.FindByIdAsync(userId);

            // A changed stamp means this session was revoked after the request was authenticated.
            if (user is null
                || !user.IsActive
                || !string.Equals(user.SecurityStamp, sessionStamp, StringComparison.Ordinal))
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return PasswordChangeResult.SessionNotRecognized;
            }

            if (user.MustChangePassword)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return PasswordChangeResult.NotNormalSession;
            }

            if (await userManager.IsLockedOutAsync(user))
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return PasswordChangeResult.ChangeLocked;
            }

            if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
            {
                // The failed attempt counts toward the sign-in lockout, so it is committed
                // although the change is rejected. The result is decided before the commit.
                EnsureSucceeded(
                    await userManager.AccessFailedAsync(user),
                    "Password change failure recording");
                var failure = await userManager.IsLockedOutAsync(user)
                    ? PasswordChangeResult.ChangeLocked
                    : PasswordChangeResult.CurrentPasswordIncorrect;
                await unitOfWork.CommitAsync(cancellationToken);
                return failure;
            }

            if (string.Equals(request.NewPassword, request.CurrentPassword, StringComparison.Ordinal))
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return PasswordChangeResult.PasswordUnchanged;
            }

            // Both password operations rotate the security stamp, which revokes every
            // existing session of this user on its next request.
            EnsureSucceeded(await userManager.RemovePasswordAsync(user), "Password change");
            EnsureSucceeded(await userManager.AddPasswordAsync(user, request.NewPassword), "Password change");
            EnsureSucceeded(await userManager.ResetAccessFailedCountAsync(user), "Password change");

            await unitOfWork.CommitAsync(cancellationToken);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }

        // No SQLite operation follows a successful commit, so a busy exception escaping
        // this attempt necessarily occurred before commit completed.
        return PasswordChangeResult.Succeeded;
    }

    public async Task<bool> SignOutAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var userId = userManager.GetUserId(principal);
        if (userId is null)
        {
            return false;
        }

        var stampRotated = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "SignOutStampRotation",
            _ => RotateSecurityStampOnceAsync(userId),
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

        if (!stampRotated)
        {
            logger.LogWarning("Sign-out rejected for unknown user {UserId}", userId);
            return false;
        }

        // The cookie is cleared only after the server-side revocation has been committed.
        await signInManager.SignOutAsync();
        logger.LogInformation("User {UserId} signed out", userId);
        return true;
    }

    private async Task<bool> RotateSecurityStampOnceAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return false;
        }

        // A single Identity save is atomic; rotating the stamp revokes every session of
        // this user on its next request.
        EnsureSucceeded(
            await userManager.UpdateSecurityStampAsync(user),
            "Security stamp rotation");
        return true;
    }

    private static void EnsureSucceeded(
        IdentityResult result,
        string operation = "Temporary password replacement")
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{operation} failed with Identity error codes: "
                + string.Join(", ", result.Errors.Select(error => error.Code)));
        }
    }

    private MandatoryPasswordChangeResult RejectPasswordChange(
        MandatoryPasswordChangeResult result,
        string? userId)
    {
        logger.LogWarning(
            "Temporary password replacement rejected for user {UserId} with reason {Reason}",
            userId,
            result);
        return result;
    }

    private PasswordChangeResult RejectVoluntaryPasswordChange(
        PasswordChangeResult result,
        string? userId)
    {
        logger.LogWarning(
            "Password change rejected for user {UserId} with reason {Reason}",
            userId,
            result);
        return result;
    }

    private static CurrentSessionDto ToSession(
        ApplicationUser user,
        string role,
        SessionLifetimeDto lifetime) => new(
        user.UserName!,
        user.FirstName,
        user.LastName,
        role,
        user.MustChangePassword,
        lifetime.IdleExpiresInSeconds,
        lifetime.AbsoluteExpiresInSeconds,
        lifetime.WarningLeadSeconds);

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
