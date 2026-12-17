using System.ComponentModel.DataAnnotations;
using System.Globalization;
using TransportManager.Api.Domain;

namespace TransportManager.Api.Services.Validation;

/// <summary>The Serbian validation message of each vehicle field (docs/DESIGN.md, "Vehicle and driver field error messages").</summary>
public static class VehicleFieldMessages
{
    public const string Plate =
        "Registarska oznaka je obavezna, mora imati od 2 do 15 karaktera i može sadržati samo latinična slova (uključujući Č, Ć, Đ, Š, Ž), cifre, razmake i crtice.";

    public const string Make = "Marka je obavezna i može imati najviše 50 karaktera.";

    public const string Model = "Model je obavezan i može imati najviše 50 karaktera.";

    public const string StartingMileage = "Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.";

    public const string ConsumptionNorm =
        "Normativ potrošnje mora biti veći od 0 i najviše 100 l/100 km, sa najviše jednom decimalom.";

    public const string Version = "Verzija vozila je obavezna.";

    public const string Status = "Izabrani status nije ispravan.";

    public const string DeactivationReason = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
}

/// <summary>Vehicle field limits (docs/DESIGN.md, "Vehicle and driver field limits").</summary>
public static class VehicleFieldLimits
{
    public const int PlateMinLength = 2;
    public const int PlateMaxLength = 15;
    public const int MakeModelMaxLength = 50;
    public const int StartingMileageMax = 9_999_999;
    public const int ConsumptionNormMax = 100;
    public const int DeactivationReasonMaxLength = 500;
}

/// <summary>
/// The registration plate rules (docs/DESIGN.md, "Registration plate format"): how a submitted
/// plate is normalized, which normalized plates are valid, and the comparison key that decides
/// whether two plates are the same.
/// </summary>
public static class VehiclePlate
{
    private static readonly CultureInfo SerbianLatin = CultureInfo.GetCultureInfo("sr-Latn-RS");

    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZČĆĐŠŽ";

    /// <summary>
    /// Trimmed, every inner run of whitespace reduced to one space, and uppercased with
    /// <c>sr-Latn-RS</c> casing (<c>ča 123-ab</c> becomes <c>ČA 123-AB</c>); a blank value becomes null.
    /// </summary>
    public static string? Normalize(string? value) =>
        UserFieldNormalization.NormalizeWhitespace(value)?.ToUpper(SerbianLatin);

    /// <summary>
    /// 2 to 15 characters, only the Latin letters <c>A</c>–<c>Z</c>, <c>Č</c>, <c>Ć</c>, <c>Đ</c>,
    /// <c>Š</c>, <c>Ž</c>, the digits 0–9, spaces, and hyphens, with at least one letter or digit.
    /// </summary>
    public static bool IsValidNormalized(string normalized) =>
        normalized.Length is >= VehicleFieldLimits.PlateMinLength and <= VehicleFieldLimits.PlateMaxLength
        && normalized.All(character => IsLetterOrDigit(character) || character is ' ' or '-')
        && normalized.Any(IsLetterOrDigit);

    /// <summary>
    /// The normalized plate with every space and hyphen removed, for example <c>BG253KL</c>. The
    /// database computes the same key for the stored plate (see <c>AppDbContext</c>).
    /// </summary>
    public static string Key(string normalized) => normalized.Replace(" ", "", StringComparison.Ordinal)
        .Replace("-", "", StringComparison.Ordinal);

    private static bool IsLetterOrDigit(char character) =>
        character is >= '0' and <= '9' || Letters.Contains(character, StringComparison.Ordinal);
}

/// <summary>A plate that is valid after <see cref="VehiclePlate.Normalize"/>.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class VehiclePlateAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) =>
        VehiclePlate.IsValidNormalized(VehiclePlate.Normalize(value)!);
}

/// <summary>Absent, or greater than 0 and at most 100 with no more than one decimal place.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ConsumptionNormAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is not decimal norm
        || (norm > 0 && norm <= VehicleFieldLimits.ConsumptionNormMax && decimal.Round(norm, 1) == norm);
}

/// <summary><c>AVAILABLE</c>, <c>IN_SERVICE</c>, or <c>ON_TRIP</c>, in any letter case.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class VehicleStatusCodeAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) => VehicleStatusCodes.TryGetCode(value, out _);
}
