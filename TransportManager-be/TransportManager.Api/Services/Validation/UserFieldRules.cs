using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using TransportManager.Api.Domain;

namespace TransportManager.Api.Services.Validation;

/// <summary>The Serbian validation message of each user field (docs/DESIGN.md, "User-management rejections").</summary>
public static class UserFieldMessages
{
    public const string Username =
        "Korisničko ime mora imati od 3 do 50 karaktera i može sadržati samo slova a-z i A-Z, cifre i znakove - . _ @ +.";

    public const string FirstName = "Ime je obavezno i može imati najviše 100 karaktera.";

    public const string LastName = "Prezime je obavezno i može imati najviše 100 karaktera.";

    public const string Email = "E-pošta nije u ispravnom formatu ili je duža od 256 karaktera.";

    public const string PhoneNumber = "Broj telefona može imati najviše 32 karaktera.";

    public const string Role = "Izabrana uloga nije ispravna.";

    public const string ConcurrencyStamp = "Verzija naloga je obavezna.";
}

/// <summary>Format limits for accounts created and edited through the web application.</summary>
public static class UserFieldLimits
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 50;
    public const int NameMaxLength = 100;
    public const int EmailMaxLength = 256;
    public const int PhoneNumberMaxLength = 32;

    /// <summary>Identity's default <c>AllowedUserNameCharacters</c>; no Serbian letters or spaces.</summary>
    public const string UsernameCharacters =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";
}

/// <summary>How submitted user fields are normalized before they are checked and stored.</summary>
public static class UserFieldNormalization
{
    /// <summary>Trims the value; a blank value becomes null.</summary>
    public static string? TrimToNull(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// Removes leading and trailing whitespace and reduces every inner run of whitespace to one
    /// space; a blank value becomes null.
    /// </summary>
    public static string? NormalizePhoneNumber(string? value) => NormalizeWhitespace(value);

    /// <summary>
    /// Removes leading and trailing whitespace and reduces every inner run of whitespace to one
    /// space; a blank value becomes null.
    /// </summary>
    public static string? NormalizeWhitespace(string? value) =>
        value is null
            ? null
            : TrimToNull(string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
}

/// <summary>
/// Base for the format attributes: a null or blank value is valid, so an empty required field
/// reports only its required message. The check runs on the trimmed value.
/// </summary>
public abstract class TrimmedFormatAttribute : ValidationAttribute
{
    public sealed override bool IsValid(object? value) =>
        value is not string text || string.IsNullOrWhiteSpace(text) || IsValidTrimmed(text.Trim());

    protected abstract bool IsValidTrimmed(string value);
}

/// <summary>3 to 50 characters from Identity's default username characters.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UsernameAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) =>
        value.Length is >= UserFieldLimits.UsernameMinLength and <= UserFieldLimits.UsernameMaxLength
        && value.All(character => UserFieldLimits.UsernameCharacters.Contains(character));
}

/// <summary>At most the given number of characters after trimming.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TrimmedMaxLengthAttribute(int maximumLength) : TrimmedFormatAttribute
{
    public int MaximumLength { get; } = maximumLength;

    protected override bool IsValidTrimmed(string value) => value.Length <= MaximumLength;
}

/// <summary>
/// At most 256 characters, no whitespace, parsed by <see cref="MailAddress"/> as exactly this
/// address (no display name), and a domain containing a dot that is neither its first nor its
/// last character.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class EmailFormatAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value)
    {
        if (value.Length > UserFieldLimits.EmailMaxLength
            || value.Any(char.IsWhiteSpace)
            || !MailAddress.TryCreate(value, out var address)
            || !string.Equals(address.Address, value, StringComparison.Ordinal))
        {
            return false;
        }

        var host = address.Host;
        return host.Length > 2 && host.AsSpan(1, host.Length - 2).Contains('.');
    }
}

/// <summary>At most 32 characters after whitespace normalization; no other format check.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PhoneNumberLengthAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) =>
        UserFieldNormalization.NormalizePhoneNumber(value)!.Length <= UserFieldLimits.PhoneNumberMaxLength;
}

/// <summary><c>Administrator</c>, <c>Operator</c>, or <c>Viewer</c>, in any letter case.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UserRoleAttribute : TrimmedFormatAttribute
{
    protected override bool IsValidTrimmed(string value) => UserRoles.TryGetRole(value, out _);
}
