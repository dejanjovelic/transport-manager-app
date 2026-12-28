namespace TransportManager.Api.Services.Validation;

/// <summary>The Serbian validation message of each client field (docs/DESIGN.md, "Client and city pages").</summary>
public static class ClientFieldMessages
{
    public const string Name = "Naziv je obavezan i može imati najviše 200 karaktera.";

    public const string TaxNumber =
        "PIB je obavezan, mora imati od 2 do 30 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znakove - . / i mora imati bar jednu cifru.";

    public const string City = "Grad je obavezan i može imati najviše 100 karaktera.";

    public const string Version = "Verzija klijenta je obavezna.";
}

/// <summary>Client field limits (docs/DESIGN.md, "Client and city pages").</summary>
public static class ClientFieldLimits
{
    public const int NameMaxLength = 200;
    public const int TaxNumberMinLength = 2;
    public const int TaxNumberMaxLength = 30;
    public const int CityMaxLength = 100;
}

/// <summary>
/// 2 to 30 characters after trimming, only the Latin letters <c>A</c>–<c>Z</c> in any letter case,
/// the digits 0–9, spaces, <c>-</c>, <c>.</c>, and <c>/</c>, with at least one digit. A Cyrillic
/// <c>АТУ</c> looks like the Latin one, so it is refused rather than stored as a second tax number.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TaxNumberAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) =>
        value.Length is >= ClientFieldLimits.TaxNumberMinLength and <= ClientFieldLimits.TaxNumberMaxLength
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '.' or '/')
        && value.Any(char.IsAsciiDigit);
}
