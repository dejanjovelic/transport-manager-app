namespace TransportManager.Api.Services.Validation;

/// <summary>The Serbian validation message of each city field (docs/DESIGN.md, "Client and city pages").</summary>
public static class CityFieldMessages
{
    public const string Name = "Naziv je obavezan i može imati najviše 100 karaktera.";

    public const string PostalCode =
        "Poštanski broj je obavezan, može imati najviše 12 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znak - i mora imati bar jednu cifru.";

    public const string Country = "Izaberite državu.";
}

/// <summary>City field limits (docs/DESIGN.md, "Client and city pages").</summary>
public static class CityFieldLimits
{
    public const int NameMaxLength = 100;
    public const int PostalCodeMaxLength = 12;
}

/// <summary>
/// At most 12 characters after trimming, only the Latin letters <c>A</c>–<c>Z</c> in any letter
/// case, the digits 0–9, spaces, and <c>-</c>, with at least one digit. A Cyrillic letter that looks
/// like a Latin one is refused rather than stored as a second postal code.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PostalCodeAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) =>
        value.Length <= CityFieldLimits.PostalCodeMaxLength
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is ' ' or '-')
        && value.Any(char.IsAsciiDigit);
}
