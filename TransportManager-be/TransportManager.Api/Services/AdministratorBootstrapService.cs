using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

public sealed class AdministratorBootstrapService(
    AppDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    ILogger<AdministratorBootstrapService> logger)
    : IAdministratorBootstrapService
{
    public async Task<bool> CanBootstrapAsync(CancellationToken cancellationToken = default)
    {
        var administratorExists = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "AdministratorBootstrapAvailabilityRead",
            AdministratorExistsAsync,
            dbContext.ChangeTracker.Clear,
            cancellationToken);

        if (!administratorExists)
        {
            return true;
        }

        logger.LogWarning(
            "Administrator bootstrap rejected with reason {Reason}",
            nameof(AdministratorBootstrapResult.AdministratorAlreadyExists));
        return false;
    }

    public async Task<AdministratorBootstrapResult> BootstrapAsync(
        AdministratorBootstrapRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Username)
            || string.IsNullOrWhiteSpace(request.FirstName)
            || string.IsNullOrWhiteSpace(request.LastName))
        {
            return Reject(AdministratorBootstrapResult.InvalidProfile);
        }

        return await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "AdministratorBootstrapTransaction",
            retryCancellationToken => BootstrapOnceAsync(request, retryCancellationToken),
            dbContext.ChangeTracker.Clear,
            cancellationToken);
    }

    private async Task<AdministratorBootstrapResult> BootstrapOnceAsync(
        AdministratorBootstrapRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        if (await AdministratorExistsAsync(cancellationToken))
        {
            return Reject(AdministratorBootstrapResult.AdministratorAlreadyExists);
        }

        var role = await roleManager.FindByNameAsync(UserRoles.Administrator);
        if (role is null)
        {
            role = new IdentityRole(UserRoles.Administrator);
            var roleResult = await roleManager.CreateAsync(role);
            if (!roleResult.Succeeded)
            {
                LogIdentityFailure(
                    AdministratorBootstrapResult.PersistenceFailed,
                    roleResult.Errors);
                return AdministratorBootstrapResult.PersistenceFailed;
            }
        }

        var user = new ApplicationUser
        {
            UserName = request.Username.Trim(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            IsActive = true,
            MustChangePassword = true
        };

        var createResult = await userManager.CreateAsync(user, request.TemporaryPassword);
        if (!createResult.Succeeded)
        {
            var result = createResult.Errors.Any(error =>
                error.Code.StartsWith("Password", StringComparison.Ordinal))
                ? AdministratorBootstrapResult.PasswordPolicyRejected
                : AdministratorBootstrapResult.UsernameRejected;

            LogIdentityFailure(result, createResult.Errors);
            return result;
        }

        var roleAssignmentResult = await userManager.AddToRoleAsync(
            user,
            UserRoles.Administrator);
        if (!roleAssignmentResult.Succeeded)
        {
            LogIdentityFailure(
                AdministratorBootstrapResult.PersistenceFailed,
                roleAssignmentResult.Errors);
            return AdministratorBootstrapResult.PersistenceFailed;
        }

        await transaction.CommitAsync(cancellationToken);

        // No SQLite operation follows the successful commit, so a busy exception
        // escaping this attempt necessarily occurred before commit completed.
        logger.LogInformation("First administrator bootstrap completed successfully");
        return AdministratorBootstrapResult.Succeeded;
    }

    private async Task<bool> AdministratorExistsAsync(CancellationToken cancellationToken)
    {
        var normalizedRoleName = roleManager.NormalizeKey(UserRoles.Administrator);

        return await (
            from userRole in dbContext.UserRoles
            join role in dbContext.Roles on userRole.RoleId equals role.Id
            where role.NormalizedName == normalizedRoleName
            select userRole.UserId)
            .AnyAsync(cancellationToken);
    }

    private AdministratorBootstrapResult Reject(AdministratorBootstrapResult result)
    {
        logger.LogWarning(
            "Administrator bootstrap rejected with reason {Reason}",
            result);
        return result;
    }

    private void LogIdentityFailure(
        AdministratorBootstrapResult result,
        IEnumerable<IdentityError> errors)
    {
        logger.LogWarning(
            "Administrator bootstrap rejected with reason {Reason} and Identity error codes {ErrorCodes}",
            result,
            errors.Select(error => error.Code).ToArray());
    }
}
