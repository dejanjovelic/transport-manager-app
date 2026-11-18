using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class UserManagementService(
    IUnitOfWork unitOfWork,
    UserManager<ApplicationUser> userManager,
    IAuditEntryRepository auditEntryRepository,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    TemporaryPasswordGenerator temporaryPasswordGenerator,
    TimeProvider timeProvider,
    ILogger<UserManagementService> logger)
    : IUserManagementService
{
    public const int PageSize = 25;

    private static readonly CultureInfo SerbianCulture = CultureInfo.GetCultureInfo("sr-Latn-RS");

    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(SerbianCulture, ignoreCase: false);

    public async Task<UserListDto> GetUsersAsync(UserListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = query.Page;
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var users = await ExecuteWithBusyRetryAsync("UserListRead", ReadUsersAsync, cancellationToken);

        // Counted before filtering: the count is independent of the list's filters.
        var activeAccountCount = users.Count(user => user.IsActive);
        // An account without exactly one role has a null role, so no role filter matches it.
        var role = query.Role?.ToString();
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim().ToUpper(SerbianCulture);
        var matching = users
            .Where(user => query.Status switch
            {
                UserStatusFilter.Active => user.IsActive,
                UserStatusFilter.Inactive => !user.IsActive,
                _ => true
            })
            .Where(user => role is null || user.Role == role)
            .Where(user => search is null
                || ContainsSearch(user.Username, search)
                || ContainsSearch(user.FirstName, search)
                || ContainsSearch(user.LastName, search))
            .OrderBy(user => query.Sort switch
            {
                UserSort.FirstName => user.FirstName,
                UserSort.Username => user.Username,
                _ => user.LastName
            }, SerbianComparer)
            .ThenBy(user => user.Username, SerbianComparer)
            .ThenBy(user => user.Username, StringComparer.Ordinal)
            .ToList();

        var totalPages = (matching.Count + PageSize - 1) / PageSize;
        // long arithmetic: a very large page number must not overflow into an earlier page.
        var skip = ((long)page - 1) * PageSize;
        var items = skip >= matching.Count
            ? []
            : matching.Skip((int)skip).Take(PageSize).ToList();

        return new UserListDto(items, page, PageSize, matching.Count, totalPages, activeAccountCount);
    }

    public async Task<UserDto> GetUserAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        var user = await ExecuteWithBusyRetryAsync(
            "UserRead",
            retryCancellationToken => ReadUserAsync(id, retryCancellationToken),
            cancellationToken);

        return user ?? throw UserNotFound();
    }

    public async Task<CreateUserResponseDto> CreateUserAsync(
        ClaimsPrincipal actor,
        CreateUserRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        // The request attributes have already validated the format; the values are normalized
        // here so that what is stored never depends on how the client formatted them.
        if (!UserRoles.TryGetRole(request.Role, out var role))
        {
            throw new ArgumentException("The role was not validated before the service ran.", nameof(request));
        }

        var newUser = new NewUser(
            request.Username.Trim(),
            request.FirstName.Trim(),
            request.LastName.Trim(),
            UserFieldNormalization.TrimToNull(request.Email),
            UserFieldNormalization.NormalizePhoneNumber(request.PhoneNumber),
            role);
        var temporaryPassword = temporaryPasswordGenerator.Generate();

        var created = await ExecuteWithBusyRetryAsync(
            "UserCreateTransaction",
            retryCancellationToken => CreateOnceAsync(
                actorUserId,
                actorSecurityStamp,
                newUser,
                temporaryPassword,
                retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "User {UserId} with role {Role} created by administrator {ActorUserId}",
            created.Id,
            created.Role,
            actorUserId);
        return new CreateUserResponseDto(created, temporaryPassword);
    }

    private async Task<UserDto> CreateOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        NewUser newUser,
        string temporaryPassword,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: the user entity
        // loaded by the security stamp validator is dropped and the reads below are fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, then the state and
            // business rules, of which only the first failing one is reported. A rejection is
            // thrown from here; the catch below discards (rolls back) the transaction.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            // FindByNameAsync compares the normalized name, so a different letter case and a
            // deactivated account both count as taken.
            if (await userManager.FindByNameAsync(newUser.Username) is not null)
            {
                throw UsernameTaken();
            }

            var activeAccountCount = await userManager.Users.CountAsync(
                account => account.IsActive,
                cancellationToken);
            if (ActiveAccountLimit.IsReached(activeAccountCount))
            {
                throw ActiveAccountLimitReached();
            }

            var user = new ApplicationUser
            {
                UserName = newUser.Username,
                FirstName = newUser.FirstName,
                LastName = newUser.LastName,
                Email = newUser.Email,
                PhoneNumber = newUser.PhoneNumber,
                IsActive = true,
                MustChangePassword = true
            };

            var createResult = await userManager.CreateAsync(user, temporaryPassword);
            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(error =>
                        error.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
                {
                    throw UsernameTaken();
                }

                throw IdentityFailure("User creation", createResult);
            }

            var roleResult = await userManager.AddToRoleAsync(user, newUser.Role);
            if (!roleResult.Succeeded)
            {
                throw IdentityFailure("Role assignment", roleResult);
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserCreated,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(new
                {
                    Username = Created(user.UserName),
                    FirstName = Created(user.FirstName),
                    LastName = Created(user.LastName),
                    Email = Created(user.Email),
                    PhoneNumber = Created(user.PhoneNumber),
                    Role = Created(newUser.Role),
                    IsActive = Created(user.IsActive),
                    MustChangePassword = Created(user.MustChangePassword),
                    TemporaryPasswordGenerated = true
                })
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var created = ToUserDto(user, newUser.Role);
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception) when (IsUsernameUniqueViolation(exception))
        {
            // Another create committed the same username between the check above and this insert.
            unitOfWork.DiscardFailedAttempt();
            throw UsernameTaken();
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<UserDto> UpdateUserProfileAsync(
        ClaimsPrincipal actor,
        string id,
        UpdateUserProfileRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        // Normalized the same way as on create, so a no-op is recognized whatever the formatting.
        var profile = new UserProfile(
            request.FirstName.Trim(),
            request.LastName.Trim(),
            UserFieldNormalization.TrimToNull(request.Email),
            UserFieldNormalization.NormalizePhoneNumber(request.PhoneNumber));

        var (updated, changed) = await ExecuteWithBusyRetryAsync(
            "UserProfileUpdateTransaction",
            retryCancellationToken => UpdateProfileOnceAsync(
                actorUserId,
                actorSecurityStamp,
                id,
                request.ConcurrencyStamp,
                profile,
                retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation(
                "User {UserId} profile updated by administrator {ActorUserId}",
                updated.Id,
                actorUserId);
        }

        return updated;
    }

    private async Task<(UserDto User, bool Changed)> UpdateProfileOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        string id,
        string sentConcurrencyStamp,
        UserProfile profile,
        CancellationToken cancellationToken)
    {
        // As in CreateOnceAsync: no transaction is open yet, so this only clears the change
        // tracker, and every read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, target exists,
            // stale stamp, then state rules. A rejection is thrown from here; the catch below
            // discards (rolls back) the transaction.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            var user = await userManager.FindByIdAsync(id) ?? throw UserNotFound();

            // The stamp the client sent is compared, never the one just loaded: any write since the
            // client's read (including the user's own sign-in failure or sign-out) is a conflict.
            if (!string.Equals(user.ConcurrencyStamp, sentConcurrencyStamp, StringComparison.Ordinal))
            {
                throw UserVersionConflict();
            }

            if (!user.IsActive)
            {
                throw new BadRequestException(
                    "ACCOUNT_INACTIVE",
                    "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.");
            }

            var changes = new Dictionary<string, object>(StringComparer.Ordinal);
            AddChange(changes, nameof(ApplicationUser.FirstName), user.FirstName, profile.FirstName);
            AddChange(changes, nameof(ApplicationUser.LastName), user.LastName, profile.LastName);
            AddChange(changes, nameof(ApplicationUser.Email), user.Email, profile.Email);
            AddChange(changes, nameof(ApplicationUser.PhoneNumber), user.PhoneNumber, profile.PhoneNumber);

            var role = UserRoles.TryGetSingleRole(await userManager.GetRolesAsync(user), out var singleRole)
                ? singleRole
                : null;

            if (changes.Count == 0)
            {
                // The same values with a current stamp: nothing is written and nothing audited.
                var unchanged = ToUserDto(user, role);
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            // Set directly, not through SetEmailAsync or SetPhoneNumberAsync: those rotate the
            // security stamp, and editing a profile ends no session.
            user.FirstName = profile.FirstName;
            user.LastName = profile.LastName;
            user.Email = profile.Email;
            user.PhoneNumber = profile.PhoneNumber;

            // UpdateAsync saves with the loaded stamp as the original value and writes a new one,
            // so a write that slipped in after the read above still fails as a conflict.
            var updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                if (updateResult.Errors.Any(error =>
                        error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                {
                    throw UserVersionConflict();
                }

                throw IdentityFailure("Profile update", updateResult);
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserProfileUpdated,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(changes)
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var updated = ToUserDto(user, role);
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, true);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<UserDto> ChangeUserRoleAsync(
        ClaimsPrincipal actor,
        string id,
        ChangeUserRoleRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        // The request attributes have already validated the role; this yields its canonical name.
        if (!UserRoles.TryGetRole(request.Role, out var role))
        {
            throw new ArgumentException("The role was not validated before the service ran.", nameof(request));
        }

        var (updated, previousRoles) = await ExecuteWithBusyRetryAsync(
            "UserRoleChangeTransaction",
            retryCancellationToken => ChangeRoleOnceAsync(
                actorUserId,
                actorSecurityStamp,
                id,
                request.ConcurrencyStamp,
                role,
                retryCancellationToken),
            cancellationToken);

        if (previousRoles is not null)
        {
            logger.LogInformation(
                "User {UserId} role changed from {PreviousRoles} to {Role} by administrator {ActorUserId}",
                updated.Id,
                previousRoles,
                role,
                actorUserId);
        }

        return updated;
    }

    /// <returns>The user, and the previous roles when they changed (null for a no-op).</returns>
    private async Task<(UserDto User, IReadOnlyList<string>? PreviousRoles)> ChangeRoleOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        string id,
        string sentConcurrencyStamp,
        string role,
        CancellationToken cancellationToken)
    {
        // As in CreateOnceAsync: no transaction is open yet, so this only clears the change
        // tracker, and every read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, target exists, own
            // account, stale stamp, then state and business rules. A rejection is thrown from
            // here; the catch below discards (rolls back) the transaction, so it ends no session.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            var user = await userManager.FindByIdAsync(id) ?? throw UserNotFound();

            if (string.Equals(user.Id, administrator.Id, StringComparison.Ordinal))
            {
                throw OwnAccountActionForbidden();
            }

            // The sent stamp is compared, so a stale request that repeats the same role is a
            // conflict, not a no-op.
            if (!string.Equals(user.ConcurrencyStamp, sentConcurrencyStamp, StringComparison.Ordinal))
            {
                throw UserVersionConflict();
            }

            if (!user.IsActive)
            {
                throw new BadRequestException(
                    "ACCOUNT_INACTIVE",
                    "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.");
            }

            var previousRoles = (await userManager.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToList();

            if (previousRoles is [var only] && only == role)
            {
                // The same single role with a current stamp: nothing is written, nothing audited,
                // and no session ends.
                var unchanged = ToUserDto(user, role);
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, null);
            }

            // Evaluated on data read inside this transaction, so two administrators demoting each
            // other at the same time cannot both succeed.
            if (ActiveAdministrators.WouldLeaveNone(
                    ActiveAdministrators.Counts(user.IsActive, previousRoles),
                    role,
                    await CountOtherActiveAdministratorsAsync(user.Id)))
            {
                throw LastActiveAdministrator();
            }

            // Every role is replaced by exactly one, which also corrects an account with no role
            // or several roles. Each manager call saves with the loaded stamp as the original
            // value, so a write that slipped in after the read above still fails as a conflict.
            if (previousRoles.Count > 0)
            {
                ThrowIfFailed("Role removal", await userManager.RemoveFromRolesAsync(user, previousRoles));
            }

            ThrowIfFailed("Role assignment", await userManager.AddToRoleAsync(user, role));

            // Role membership changes do not rotate the security stamp themselves; rotating it ends
            // every session of the user on its next request.
            ThrowIfFailed("Security stamp rotation", await userManager.UpdateSecurityStampAsync(user));

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserRoleChanged,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(new
                {
                    Roles = new { Old = previousRoles, New = new[] { role } },
                    SecurityStampRotated = true
                })
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var updated = ToUserDto(user, role);
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, previousRoles);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<UserDto> DeactivateUserAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(id);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        var deactivated = await ExecuteWithBusyRetryAsync(
            "UserDeactivationTransaction",
            retryCancellationToken => DeactivateOnceAsync(actorUserId, actorSecurityStamp, id, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "User {UserId} deactivated by administrator {ActorUserId}",
            deactivated.Id,
            actorUserId);
        return deactivated;
    }

    private async Task<UserDto> DeactivateOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        string id,
        CancellationToken cancellationToken)
    {
        // As in CreateOnceAsync: no transaction is open yet, so this only clears the change
        // tracker, and every read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, target exists, own
            // account, then state and business rules; there is no version. A rejection is thrown
            // from here; the catch below discards (rolls back) the transaction, so it ends no session.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            var user = await userManager.FindByIdAsync(id) ?? throw UserNotFound();

            if (string.Equals(user.Id, administrator.Id, StringComparison.Ordinal))
            {
                throw OwnAccountActionForbidden();
            }

            if (!user.IsActive)
            {
                throw new BadRequestException("ACCOUNT_ALREADY_INACTIVE", "Nalog je već neaktivan.");
            }

            var roles = await userManager.GetRolesAsync(user);

            // Evaluated on data read inside this transaction, so two administrators deactivating
            // each other at the same time cannot both succeed.
            if (ActiveAdministrators.WouldDeactivationLeaveNone(
                    ActiveAdministrators.Counts(user.IsActive, roles),
                    await CountOtherActiveAdministratorsAsync(user.Id)))
            {
                throw LastActiveAdministrator();
            }

            user.IsActive = false;

            // Saves IsActive together with the new stamp; rotating it ends every session of the
            // user on its next request. The save uses the loaded ConcurrencyStamp as the original
            // value, so a write that slipped in after the read above fails instead of being lost.
            var result = await userManager.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
            {
                throw IdentityFailure("Deactivation", result);
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserDeactivated,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(new
                {
                    IsActive = new { Old = true, New = false },
                    SecurityStampRotated = true
                })
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var deactivated = ToUserDto(user, UserRoles.TryGetSingleRole(roles, out var role) ? role : null);
            await unitOfWork.CommitAsync(cancellationToken);
            return deactivated;
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<CreateUserResponseDto> ReactivateUserAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(id);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        // Generated once: a retried attempt stores the same password that the response returns.
        var temporaryPassword = temporaryPasswordGenerator.Generate();

        var reactivated = await ExecuteWithBusyRetryAsync(
            "UserReactivationTransaction",
            retryCancellationToken => ReactivateOnceAsync(
                actorUserId,
                actorSecurityStamp,
                id,
                temporaryPassword,
                retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "User {UserId} reactivated by administrator {ActorUserId}",
            reactivated.Id,
            actorUserId);
        return new CreateUserResponseDto(reactivated, temporaryPassword);
    }

    private async Task<UserDto> ReactivateOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        string id,
        string temporaryPassword,
        CancellationToken cancellationToken)
    {
        // As in CreateOnceAsync: no transaction is open yet, so this only clears the change
        // tracker, and every read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, target exists, then
            // state and business rules; there is no version. The own account needs no check: the
            // acting administrator is active, so their own account is rejected as already active.
            // A rejection is thrown from here; the catch below discards (rolls back) the transaction.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            var user = await userManager.FindByIdAsync(id) ?? throw UserNotFound();

            if (user.IsActive)
            {
                throw new BadRequestException("ACCOUNT_ALREADY_ACTIVE", "Nalog je već aktivan.");
            }

            // Counted inside this transaction, so two reactivations at five active accounts cannot
            // both succeed.
            var activeAccountCount = await userManager.Users.CountAsync(
                account => account.IsActive,
                cancellationToken);
            if (ActiveAccountLimit.IsReached(activeAccountCount))
            {
                throw ActiveAccountLimitReached();
            }

            var now = timeProvider.GetUtcNow();
            var previousLockoutEnd = user.LockoutEnd;
            var previousAccessFailedCount = user.AccessFailedCount;
            var previousMustChangePassword = user.MustChangePassword;

            user.IsActive = true;
            await IssueTemporaryPasswordAsync(user, temporaryPassword, "Reactivation");

            // The same fields as the administrator recovery entry (confirmed by the user in Slice 08).
            // LockedOut records whether a running lockout was cleared.
            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = now.UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserReactivated,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(new
                {
                    IsActive = new { Old = false, New = true },
                    LockedOut = new { Old = previousLockoutEnd > now, New = false },
                    LockoutEnd = new { Old = previousLockoutEnd, New = (DateTimeOffset?)null },
                    AccessFailedCount = new { Old = previousAccessFailedCount, New = 0 },
                    MustChangePassword = new { Old = previousMustChangePassword, New = true },
                    PasswordReplaced = true,
                    SecurityStampRotated = true
                })
            });

            await unitOfWork.SaveAsync(cancellationToken);

            var roles = await userManager.GetRolesAsync(user);

            // Built before commit: no database operation follows a successful commit.
            var reactivated = ToUserDto(user, UserRoles.TryGetSingleRole(roles, out var role) ? role : null);
            await unitOfWork.CommitAsync(cancellationToken);
            return reactivated;
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<CreateUserResponseDto> ResetUserPasswordAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(id);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        // Generated once: a retried attempt stores the same password that the response returns.
        var temporaryPassword = temporaryPasswordGenerator.Generate();

        var reset = await ExecuteWithBusyRetryAsync(
            "UserPasswordResetTransaction",
            retryCancellationToken => ResetPasswordOnceAsync(
                actorUserId,
                actorSecurityStamp,
                id,
                temporaryPassword,
                retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Password of user {UserId} reset by administrator {ActorUserId}",
            reset.Id,
            actorUserId);
        return new CreateUserResponseDto(reset, temporaryPassword);
    }

    private async Task<UserDto> ResetPasswordOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        string id,
        string temporaryPassword,
        CancellationToken cancellationToken)
    {
        // As in CreateOnceAsync: no transaction is open yet, so this only clears the change
        // tracker, and every read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, target exists, own
            // account, then state; there is no version, and a repeated reset runs again. A rejection
            // is thrown from here; the catch below discards (rolls back) the transaction, so it ends
            // no session.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            var user = await userManager.FindByIdAsync(id) ?? throw UserNotFound();

            if (string.Equals(user.Id, administrator.Id, StringComparison.Ordinal))
            {
                throw OwnAccountActionForbidden();
            }

            if (!user.IsActive)
            {
                throw new BadRequestException(
                    "ACCOUNT_INACTIVE",
                    "Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.");
            }

            var now = timeProvider.GetUtcNow();
            var lockoutWasRunning = user.LockoutEnd > now;

            await IssueTemporaryPasswordAsync(user, temporaryPassword, "Password reset");

            // Facts only (confirmed by the user in Slice 09): LockoutCleared appears only when a
            // running lockout was cleared.
            var changes = new Dictionary<string, object>
            {
                ["PasswordReplaced"] = true,
                ["SecurityStampRotated"] = true
            };
            if (lockoutWasRunning)
            {
                changes["LockoutCleared"] = true;
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = now.UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserPasswordReset,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(changes)
            });

            await unitOfWork.SaveAsync(cancellationToken);

            var roles = await userManager.GetRolesAsync(user);

            // Built before commit: no database operation follows a successful commit.
            var reset = ToUserDto(user, UserRoles.TryGetSingleRole(roles, out var role) ? role : null);
            await unitOfWork.CommitAsync(cancellationToken);
            return reset;
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<UserDto> UnlockUserAsync(
        ClaimsPrincipal actor,
        string id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(id);

        var (actorUserId, actorSecurityStamp) = ReadActor(actor);

        var (unlocked, changed) = await ExecuteWithBusyRetryAsync(
            "UserUnlockTransaction",
            retryCancellationToken => UnlockOnceAsync(actorUserId, actorSecurityStamp, id, retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation(
                "User {UserId} unlocked by administrator {ActorUserId}",
                unlocked.Id,
                actorUserId);
        }

        return unlocked;
    }

    private async Task<(UserDto User, bool Changed)> UnlockOnceAsync(
        string actorUserId,
        string actorSecurityStamp,
        string id,
        CancellationToken cancellationToken)
    {
        // As in CreateOnceAsync: no transaction is open yet, so this only clears the change
        // tracker, and every read below is fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: acting administrator, target exists, own
            // account, then state; there is no version. A rejection is thrown from here; the catch
            // below discards (rolls back) the transaction.
            var administrator = await RequireActingAdministratorAsync(actorUserId, actorSecurityStamp);

            var user = await userManager.FindByIdAsync(id) ?? throw UserNotFound();

            if (string.Equals(user.Id, administrator.Id, StringComparison.Ordinal))
            {
                throw OwnAccountActionForbidden();
            }

            if (!user.IsActive)
            {
                throw new BadRequestException("ACCOUNT_INACTIVE", "Nalog je neaktivan i ne može se otključati.");
            }

            var role = UserRoles.TryGetSingleRole(await userManager.GetRolesAsync(user), out var singleRole)
                ? singleRole
                : null;

            var now = timeProvider.GetUtcNow();
            if (!(user.LockoutEnd > now))
            {
                // Not locked (no lockout, or one that has already ended): nothing is written and
                // nothing audited, so a repeated unlock is harmless.
                var unchanged = ToUserDto(user, role);
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            // Only the fields that change (confirmed by the user in Slice 10): Identity usually
            // resets the failed-access count when it locks an account, so it is often already 0.
            var changes = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [nameof(ApplicationUser.LockoutEnd)] = new { Old = user.LockoutEnd, New = (DateTimeOffset?)null }
            };
            if (user.AccessFailedCount != 0)
            {
                changes[nameof(ApplicationUser.AccessFailedCount)] = new { Old = user.AccessFailedCount, New = 0 };
            }

            // Assigned directly, as in IssueTemporaryPasswordAsync: SetLockoutEndDateAsync refuses
            // accounts whose lockout is disabled. UpdateAsync keeps the password and the security
            // stamp, so no session ends.
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            var updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw IdentityFailure("Unlock", updateResult);
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = now.UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = administrator.Id,
                ActorName = administrator.UserName,
                Operation = AuditOperations.UserUnlocked,
                EntityType = AuditEntityTypes.User,
                EntityId = user.Id,
                EntityKey = user.UserName,
                Changes = JsonSerializer.Serialize(changes)
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var unlocked = ToUserDto(user, role);
            await unitOfWork.CommitAsync(cancellationToken);
            return (unlocked, true);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    /// <summary>
    /// Replaces the password with the temporary password, requires a change at the next sign-in,
    /// and clears the lockout and the failed-access count, saving any other pending change of
    /// the user with it. The previous password never works again. Both password operations
    /// rotate the security stamp, which ends every session of the user on its next request.
    /// </summary>
    private async Task IssueTemporaryPasswordAsync(ApplicationUser user, string temporaryPassword, string operation)
    {
        var removeResult = await userManager.RemovePasswordAsync(user);
        if (!removeResult.Succeeded)
        {
            throw IdentityFailure("Password removal", removeResult);
        }

        var addResult = await userManager.AddPasswordAsync(user, temporaryPassword);
        if (!addResult.Succeeded)
        {
            throw IdentityFailure("Password assignment", addResult);
        }

        // Assigned directly, as in the recovery: SetLockoutEndDateAsync refuses accounts whose
        // lockout is disabled, and LockoutEnabled stays unchanged.
        user.MustChangePassword = true;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            throw IdentityFailure(operation, updateResult);
        }
    }

    /// <summary>Active administrators other than the given account, read in the current transaction.</summary>
    private async Task<int> CountOtherActiveAdministratorsAsync(string userId)
    {
        var count = 0;
        foreach (var candidate in await userManager.GetUsersInRoleAsync(UserRoles.Administrator))
        {
            if (!string.Equals(candidate.Id, userId, StringComparison.Ordinal)
                && ActiveAdministrators.Counts(candidate.IsActive, await userManager.GetRolesAsync(candidate)))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// The acting administrator's id and the security stamp of their session; a principal
    /// without them is not a valid session.
    /// </summary>
    private (string UserId, string SecurityStamp) ReadActor(ClaimsPrincipal actor)
    {
        var actorUserId = userManager.GetUserId(actor);
        var actorSecurityStamp = actor.FindFirst(userManager.Options.ClaimsIdentity.SecurityStampClaimType)?.Value;
        if (actorUserId is null || actorSecurityStamp is null)
        {
            throw new UnauthorizedException();
        }

        return (actorUserId, actorSecurityStamp);
    }

    /// <summary>A concurrency failure is a version conflict; any other failure is unexpected.</summary>
    private static void ThrowIfFailed(string operation, IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            throw UserVersionConflict();
        }

        throw IdentityFailure(operation, result);
    }

    /// <summary>Records a field's previous and new value when they differ (ordinal).</summary>
    private static void AddChange(Dictionary<string, object> changes, string field, string? old, string? @new)
    {
        if (!string.Equals(old, @new, StringComparison.Ordinal))
        {
            changes[field] = new { Old = old, New = @new };
        }
    }

    /// <summary>
    /// Re-checks the acting administrator on freshly read data inside the transaction: a missing
    /// or inactive account or a changed security stamp is <c>401</c>; any other failure of the
    /// administrator check is an empty <c>403</c>.
    /// </summary>
    private async Task<ApplicationUser> RequireActingAdministratorAsync(string actorUserId, string actorSecurityStamp)
    {
        var administrator = await userManager.FindByIdAsync(actorUserId);
        if (administrator is null
            || !administrator.IsActive
            || !string.Equals(administrator.SecurityStamp, actorSecurityStamp, StringComparison.Ordinal))
        {
            throw new UnauthorizedException();
        }

        var roles = await userManager.GetRolesAsync(administrator);
        if (administrator.MustChangePassword
            || !UserRoles.TryGetSingleRole(roles, out var role)
            || role != UserRoles.Administrator)
        {
            throw new ForbiddenException();
        }

        return administrator;
    }

    private async Task<T> ExecuteWithBusyRetryAsync<T>(
        string operationName,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
                operationName,
                operation,
                unitOfWork.DiscardFailedAttempt,
                cancellationToken);
        }
        catch (Exception exception) when (SqliteBusyRetryPolicy.IsBusy(exception))
        {
            throw new ServiceUnavailableException(
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }
    }

    private static object Created<T>(T value) => new { Old = (object?)null, New = value };

    private static bool IsUsernameUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteException
        && sqliteException.Message.Contains("AspNetUsers.NormalizedUserName", StringComparison.Ordinal);

    private static BadRequestException UsernameTaken() =>
        new("USERNAME_TAKEN", "Korisničko ime je već zauzeto.");

    private static BadRequestException ActiveAccountLimitReached() =>
        new("ACTIVE_ACCOUNT_LIMIT_REACHED", "Dostignut je najveći dozvoljeni broj aktivnih naloga.");

    private static NotFoundException UserNotFound() =>
        new("USER_NOT_FOUND", "Korisnik nije pronađen.");

    private static ForbiddenException OwnAccountActionForbidden() =>
        new("OWN_ACCOUNT_ACTION_FORBIDDEN", "Ovu radnju nad vašim nalogom može da izvrši drugi administrator.");

    private static BadRequestException LastActiveAdministrator() =>
        new("LAST_ACTIVE_ADMINISTRATOR", "Mora ostati bar jedan aktivan administrator.");

    private static ConflictException UserVersionConflict() =>
        new("USER_VERSION_CONFLICT", "Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.");

    private static InvalidOperationException IdentityFailure(string operation, IdentityResult result) =>
        new($"{operation} failed: {string.Join(", ", result.Errors.Select(error => error.Code))}");

    // Serbian casing (š finds Š) with an exact character match, so diacritics still count (s does
    // not find š). Culture collation is not used here: it treats dž, lj and nj as indivisible, so
    // "Kol" would not find "Koljević".
    private static bool ContainsSearch(string value, string upperSearch) =>
        value.ToUpper(SerbianCulture).Contains(upperSearch, StringComparison.Ordinal);

    private async Task<UserDto?> ReadUserAsync(string id, CancellationToken cancellationToken)
    {
        var user = await userManager.Users.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Id == id,
            cancellationToken);
        if (user is null)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        return ToUserDto(user, UserRoles.TryGetSingleRole(roles, out var role) ? role : null);
    }

    private UserDto ToUserDto(ApplicationUser user, string? role) =>
        new(
            user.Id,
            user.UserName!,
            user.FirstName,
            user.LastName,
            role,
            user.IsActive,
            user.Email,
            user.PhoneNumber,
            user.LockoutEnd > timeProvider.GetUtcNow(),
            user.MustChangePassword,
            user.ConcurrencyStamp!);

    private async Task<List<UserListItemDto>> ReadUsersAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var users = await userManager.Users.AsNoTracking().ToListAsync(cancellationToken);
        var rows = new List<UserListItemDto>(users.Count);

        foreach (var user in users)
        {
            var roles = await userManager.GetRolesAsync(user);
            rows.Add(new UserListItemDto(
                user.Id,
                user.UserName!,
                user.FirstName,
                user.LastName,
                UserRoles.TryGetSingleRole(roles, out var role) ? role : null,
                user.IsActive,
                user.Email,
                user.PhoneNumber,
                user.LockoutEnd > now,
                user.MustChangePassword));
        }

        return rows;
    }

    private sealed record NewUser(
        string Username,
        string FirstName,
        string LastName,
        string? Email,
        string? PhoneNumber,
        string Role);

    private sealed record UserProfile(
        string FirstName,
        string LastName,
        string? Email,
        string? PhoneNumber);
}
