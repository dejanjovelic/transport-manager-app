using System.Globalization;

namespace TransportManager.Api.Domain;

/// <summary>
/// The comparison values that decide whether two records are the same (docs/DESIGN.md, "Comparison
/// values"). They are calculated only here and uppercased with <c>sr-Latn-RS</c> casing, because
/// SQLite changes letter case only for ASCII.
/// </summary>
public static class ComparisonKey
{
    private static readonly CultureInfo SerbianLatin = CultureInfo.GetCultureInfo("sr-Latn-RS");

    /// <summary>
    /// A name without extra whitespace, in upper case: <c>šabac  trans</c> becomes <c>ŠABAC TRANS</c>,
    /// also when an accent was entered as a separate character.
    /// </summary>
    public static string ForName(string name) =>
        string.Join(' ', UnicodeText.Compose(name).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpper(SerbianLatin);

    /// <summary>
    /// A tax number without whitespace, hyphens, dots, and slashes, in upper case:
    /// <c>100-123.456</c> becomes <c>100123456</c>.
    /// </summary>
    public static string ForTaxNumber(string taxNumber) =>
        string.Concat(taxNumber.Where(character => !char.IsWhiteSpace(character) && character is not ('-' or '.' or '/')))
            .ToUpper(SerbianLatin);

    /// <summary>
    /// A postal code without whitespace and hyphens, in upper case: <c>110 00</c> becomes <c>11000</c>.
    /// </summary>
    public static string ForPostalCode(string postalCode) =>
        string.Concat(postalCode.Where(character => !char.IsWhiteSpace(character) && character is not '-'))
            .ToUpper(SerbianLatin);
}
