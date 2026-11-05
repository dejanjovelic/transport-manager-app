using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Services;

public sealed class UserManagementService(
    IUnitOfWork unitOfWork,
    UserManager<ApplicationUser> userManager,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    TimeProvider timeProvider)
    : IUserManagementService
{
    public const int PageSize = 25;

    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<UserListDto> GetUsersAsync(int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        List<UserListItemDto> users;
        try
        {
            users = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
                "UserListRead",
                ReadUsersAsync,
                unitOfWork.DiscardFailedAttempt,
                cancellationToken);
        }
        catch (Exception exception) when (SqliteBusyRetryPolicy.IsBusy(exception))
        {
            throw new ServiceUnavailableException(
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }

        var activeAccountCount = users.Count(user => user.IsActive);
        var matching = users
            .Where(user => user.IsActive)
            .OrderBy(user => user.LastName, SerbianComparer)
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
}
