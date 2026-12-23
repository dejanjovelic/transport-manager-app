using System.ComponentModel.DataAnnotations;

namespace TransportManager.Api.Services.Validation;

/// <summary>The Serbian validation message of each driver field (docs/DESIGN.md, "Vehicle and driver field error messages").</summary>
public static class DriverFieldMessages
{
    public const string FirstName = UserFieldMessages.FirstName;

    public const string LastName = UserFieldMessages.LastName;

    public const string PhoneNumber = UserFieldMessages.PhoneNumber;

    public const string Note = "Napomena može imati najviše 1000 karaktera.";

    public const string Version = "Verzija vozača je obavezna.";

    public const string DeactivationReason = VehicleFieldMessages.DeactivationReason;
}

/// <summary>Driver field limits (docs/DESIGN.md, "Vehicle and driver field limits").</summary>
public static class DriverFieldLimits
{
    public const int NameMaxLength = UserFieldLimits.NameMaxLength;

    public const int NoteMaxLength = 1000;

    public const int DeactivationReasonMaxLength = VehicleFieldLimits.DeactivationReasonMaxLength;
}

/// <summary>
/// At most the given number of characters after whitespace normalization: trimmed, with every
/// inner run of whitespace reduced to one space.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class NormalizedMaxLengthAttribute(int maximumLength) : TrimmedFormatAttribute
{
    public int MaximumLength { get; } = maximumLength;

    protected override bool IsValidTrimmed(string value) =>
        UserFieldNormalization.NormalizeWhitespace(value)!.Length <= MaximumLength;
}
