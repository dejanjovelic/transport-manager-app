namespace TransportManager.Api.Services;

/// <summary>Server-side paging of an already filtered and sorted business list: 25 rows per page.</summary>
public static class ListPaging
{
    public const int PageSize = 25;

    /// <returns>The rows of <paramref name="page"/> (from 1), empty beyond the last page, and the page count (zero when nothing matches).</returns>
    public static (IReadOnlyList<T> Items, int TotalPages) TakePage<T>(IReadOnlyList<T> matching, int page)
    {
        ArgumentNullException.ThrowIfNull(matching);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var totalPages = (matching.Count + PageSize - 1) / PageSize;
        // long arithmetic: a very large page number must not overflow into an earlier page.
        var skip = ((long)page - 1) * PageSize;
        IReadOnlyList<T> items = skip >= matching.Count
            ? []
            : matching.Skip((int)skip).Take(PageSize).ToList();
        return (items, totalPages);
    }
}
