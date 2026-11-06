using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

public sealed class UserManagementService(
    IUnitOfWork unitOfWork,
    UserManager<ApplicationUser> userManager,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    TimeProvider timeProvider)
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

    // Serbian casing (š finds Š) with an exact character match, so diacritics still count (s does
    // not find š). Culture collation is not used here: it treats dž, lj and nj as indivisible, so
    // "Kol" would not find "Koljević".
    private static bool ContainsSearch(string value, string upperSearch) =>
        value.ToUpper(SerbianCulture).Contains(upperSearch, StringComparison.Ordinal);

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
