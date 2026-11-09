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

        var actorUserId = userManager.GetUserId(actor);
        var actorSecurityStamp = actor.FindFirst(userManager.Options.ClaimsIdentity.SecurityStampClaimType)?.Value;
        if (actorUserId is null || actorSecurityStamp is null)
        {
            throw new UnauthorizedException();
        }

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
                throw new BadRequestException(
                    "ACTIVE_ACCOUNT_LIMIT_REACHED",
                    "Dostignut je najveći dozvoljeni broj aktivnih naloga.");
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

    private static NotFoundException UserNotFound() =>
        new("USER_NOT_FOUND", "Korisnik nije pronađen.");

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
}
