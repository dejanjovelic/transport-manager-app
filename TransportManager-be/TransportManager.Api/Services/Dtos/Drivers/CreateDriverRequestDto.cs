using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Drivers;

// Properties, not a positional record, for the same reasons as CreateUserRequestDto: camelCase
// validation keys and field errors (not JSON errors) for missing members. [Required] treats a
// value of only whitespace as missing, and the length attributes ignore blank values, so a blank
// name reports only its message once.
public sealed record CreateDriverRequestDto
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
}
