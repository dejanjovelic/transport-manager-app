using Microsoft.AspNetCore.Identity;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

public sealed class AdministratorBootstrapService(
    IUnitOfWork unitOfWork,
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
            unitOfWork.DiscardFailedAttempt,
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
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);
    }

    private async Task<AdministratorBootstrapResult> BootstrapOnceAsync(
        AdministratorBootstrapRequest request,
        CancellationToken cancellationToken)
    {
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var result = await CreateAdministratorAsync(request, cancellationToken);
            if (result != AdministratorBootstrapResult.Succeeded)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return result;
            }

            await unitOfWork.CommitAsync(cancellationToken);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }

        // No SQLite operation follows the successful commit, so a busy exception
        // escaping this attempt necessarily occurred before commit completed.
        logger.LogInformation("First administrator bootstrap completed successfully");
        return AdministratorBootstrapResult.Succeeded;
    }

    private async Task<AdministratorBootstrapResult> CreateAdministratorAsync(
        AdministratorBootstrapRequest request,
        CancellationToken cancellationToken)
    {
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

        return AdministratorBootstrapResult.Succeeded;
    }

    private async Task<bool> AdministratorExistsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var administrators = await userManager.GetUsersInRoleAsync(UserRoles.Administrator);
        return administrators.Count > 0;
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
