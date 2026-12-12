using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Drivers;

// The fields and rules of CreateDriverRequestDto, for the same reasons, plus the version.
public sealed record UpdateDriverRequestDto
{
    [Required(ErrorMessage = DriverFieldMessages.FirstName)]
    [NormalizedMaxLength(DriverFieldLimits.NameMaxLength, ErrorMessage = DriverFieldMessages.FirstName)]
    public string FirstName { get; init; } = string.Empty;

    [Required(ErrorMessage = DriverFieldMessages.LastName)]
    [NormalizedMaxLength(DriverFieldLimits.NameMaxLength, ErrorMessage = DriverFieldMessages.LastName)]
    public string LastName { get; init; } = string.Empty;

    [PhoneNumberLength(ErrorMessage = DriverFieldMessages.PhoneNumber)]
    public string? PhoneNumber { get; init; }

    /// <summary>Trimmed only, so its line breaks are kept.</summary>
    [TrimmedMaxLength(DriverFieldLimits.NoteMaxLength, ErrorMessage = DriverFieldMessages.Note)]
    public string? Note { get; init; }

    /// <summary>
    /// The driver's version as the client last read it; compared, never trusted. Nullable so that
    /// a missing version is a field error, not a silent zero.
    /// </summary>
    [Required(ErrorMessage = DriverFieldMessages.Version)]
    public int? Version { get; init; }
}
