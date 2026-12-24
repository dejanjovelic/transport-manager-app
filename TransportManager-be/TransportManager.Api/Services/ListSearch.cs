using System.Globalization;

namespace TransportManager.Api.Services;

/// <summary>
/// The text search of the business lists: Serbian casing (š finds Š) with an exact character
/// match, so diacritics still count (s does not find š). Culture collation is not used: it treats
/// dž, lj and nj as indivisible, so "Kol" would not find "Koljević" and "l" not "Ljubić".
/// </summary>
public static class ListSearch
{
    private static readonly CultureInfo SerbianCulture = CultureInfo.GetCultureInfo("sr-Latn-RS");

    /// <returns>The trimmed search text in Serbian upper case; null for a blank text, which means no search.</returns>
    public static string? Prepare(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToUpper(SerbianCulture);

    /// <summary>Whether <paramref name="value"/> contains a search text returned by <see cref="Prepare"/>.</summary>
    public static bool Contains(string value, string upperSearch) =>
        value.ToUpper(SerbianCulture).Contains(upperSearch, StringComparison.Ordinal);
}
