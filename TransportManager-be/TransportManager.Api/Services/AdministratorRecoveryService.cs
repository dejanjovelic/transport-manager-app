using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

public sealed class AdministratorRecoveryService(
    IUnitOfWork unitOfWork,
    IAuditEntryRepository auditEntryRepository,
    UserManager<ApplicationUser> userManager,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    TimeProvider timeProvider,
    ILogger<AdministratorRecoveryService> logger)
    : IAdministratorRecoveryService
{
    public Task<AdministratorRecoveryCandidates> GetCandidatesAsync(
        CancellationToken cancellationToken = default) =>
        sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "AdministratorRecoveryCandidatesRead",
            ReadCandidatesAsync,
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

    public Task<bool> IsEligibleAsync(
        string username,
        CancellationToken cancellationToken = default) =>
        sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "AdministratorRecoveryEligibilityRead",
            async _ => await FindEligibleAsync(username) is not null,
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

    public async Task<AdministratorRecoveryOutcome> RecoverAsync(
        AdministratorRecoveryRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var attempt = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "AdministratorRecoveryTransaction",
            retryCancellationToken => RecoverOnceAsync(request, retryCancellationToken),
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

        if (attempt.Result != AdministratorRecoveryResult.Succeeded)
        {
            return new AdministratorRecoveryOutcome(
                Reject(attempt.Result, request.ActorName, attempt.Errors));
        }

        // Logged only after the retry policy has returned, outside the committed attempt.
        logger.LogInformation(
            "Administrator {UserId} recovered by local system operation of operating-system account {OperatingSystemAccount}",
            attempt.UserId,
            request.ActorName);
        return new AdministratorRecoveryOutcome(
            AdministratorRecoveryResult.Succeeded,
            attempt.ActiveAccountCount);
    }

    private async Task<AdministratorRecoveryCandidates> ReadCandidatesAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var now = timeProvider.GetUtcNow();
        var administrators = await userManager.GetUsersInRoleAsync(UserRoles.Administrator);
        var eligible = new List<RecoverableAdministrator>();

        foreach (var administrator in administrators)
        {
            if (await IsEligibleAsync(administrator))
            {
                eligible.Add(new RecoverableAdministrator(
                    administrator.UserName!,
                    administrator.IsActive,
                    administrator.LockoutEnd > now));
            }
        }

        return new AdministratorRecoveryCandidates(
            administrators.Count > 0,
            eligible.OrderBy(candidate => candidate.Username, StringComparer.Ordinal).ToList());
    }

    private async Task<RecoveryAttempt> RecoverOnceAsync(
        AdministratorRecoveryRequest request,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker and the
        // account is read fresh inside the transaction.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Eligibility is re-checked here: the account may have changed since it was listed.
            var user = await FindEligibleAsync(request.Username);
            if (user is null)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return RecoveryAttempt.Failed(AdministratorRecoveryResult.NotEligible);
            }

            foreach (var validator in userManager.PasswordValidators)
            {
                var validation = await validator.ValidateAsync(userManager, user, request.TemporaryPassword);
                if (!validation.Succeeded)
                {
                    await unitOfWork.RollbackAsync(cancellationToken);
                    return RecoveryAttempt.Failed(
                        AdministratorRecoveryResult.PasswordPolicyRejected,
                        validation.Errors);
                }
            }

            var now = timeProvider.GetUtcNow();
            var previousIsActive = user.IsActive;
            var previousLockoutEnd = user.LockoutEnd;
            var previousAccessFailedCount = user.AccessFailedCount;
            var previousMustChangePassword = user.MustChangePassword;

            // Both password operations rotate the security stamp, which revokes every
            // existing session of this administrator on its next request.
            var failure = await FirstFailureAsync(
                () => userManager.RemovePasswordAsync(user),
                () => userManager.AddPasswordAsync(user, request.TemporaryPassword),
                () =>
                {
                    // Assigned directly: SetLockoutEndDateAsync refuses accounts whose
                    // lockout is disabled, and LockoutEnabled is intentionally unchanged.
                    user.IsActive = true;
                    user.LockoutEnd = null;
                    user.AccessFailedCount = 0;
                    user.MustChangePassword = true;
                    return userManager.UpdateAsync(user);
                });

            if (failure is not null)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return RecoveryAttempt.Failed(
                    failure.Errors.Any(error => error.Code.StartsWith("Password", StringComparison.Ordinal))
                        ? AdministratorRecoveryResult.PasswordPolicyRejected
                        : AdministratorRecoveryResult.PersistenceFailed,
                    failure.Errors);
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = now.UtcDateTime,
                ActorType = AuditActorTypes.LocalSystemOperation,
                ActorName = request.ActorName,
                Operation = AuditOperations.AdministratorRecovery,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(new
                {
                    IsActive = new { Old = previousIsActive, New = true },
                    LockedOut = new { Old = previousLockoutEnd > now, New = false },
                    LockoutEnd = new { Old = previousLockoutEnd, New = (DateTimeOffset?)null },
                    AccessFailedCount = new { Old = previousAccessFailedCount, New = 0 },
                    MustChangePassword = new { Old = previousMustChangePassword, New = true },
                    PasswordReplaced = true,
                    SecurityStampRotated = true
                })
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Read before commit: a failed read rolls the recovery back instead of turning a
            // committed recovery into an error.
            var activeAccountCount = await userManager.Users.CountAsync(
                account => account.IsActive,
                cancellationToken);

            // No SQLite operation follows the successful commit, so a busy exception
            // escaping this attempt necessarily occurred before commit completed.
            await unitOfWork.CommitAsync(cancellationToken);
            return new RecoveryAttempt(AdministratorRecoveryResult.Succeeded, user.Id, [], activeAccountCount);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    private async Task<ApplicationUser?> FindEligibleAsync(string username)
    {
        var normalized = username.Trim();
        if (normalized.Length == 0)
        {
            return null;
        }

        var user = await userManager.FindByNameAsync(normalized);
        return user is not null && await IsEligibleAsync(user) ? user : null;
    }

    // The same single-role rule as sign-in, restricted to the Administrator role.
    private async Task<bool> IsEligibleAsync(ApplicationUser user) =>
        UserRoles.TryGetSingleRole(await userManager.GetRolesAsync(user), out var role)
        && string.Equals(role, UserRoles.Administrator, StringComparison.Ordinal);

    private static async Task<IdentityResult?> FirstFailureAsync(
        params Func<Task<IdentityResult>>[] operations)
    {
        foreach (var operation in operations)
        {
            var result = await operation();
            if (!result.Succeeded)
            {
                return result;
            }
        }

        return null;
    }

    private AdministratorRecoveryResult Reject(
        AdministratorRecoveryResult result,
        string actorName,
        IEnumerable<IdentityError>? errors = null)
    {
        logger.LogWarning(
            "Administrator recovery refused for operating-system account {OperatingSystemAccount} with reason {Reason} and Identity error codes {ErrorCodes}",
            actorName,
            result,
            errors?.Select(error => error.Code).ToArray() ?? []);
        return result;
    }

    private sealed record RecoveryAttempt(
        AdministratorRecoveryResult Result,
        string? UserId,
        IReadOnlyList<IdentityError> Errors,
        int ActiveAccountCount = 0)
    {
        public static RecoveryAttempt Failed(
            AdministratorRecoveryResult result,
            IEnumerable<IdentityError>? errors = null) =>
            new(result, null, errors?.ToList() ?? []);
    }
}
