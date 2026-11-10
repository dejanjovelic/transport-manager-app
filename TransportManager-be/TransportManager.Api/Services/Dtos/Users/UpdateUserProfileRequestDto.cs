using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Users;

// Properties, not a positional record, for the same reasons as CreateUserRequestDto: camelCase
// validation keys and field errors (not JSON errors) for missing members. There is no username:
// it is immutable, and a username in the JSON body is ignored like any other unknown member.
public sealed record UpdateUserProfileRequestDto
{
    [Required(ErrorMessage = UserFieldMessages.FirstName)]
    [TrimmedMaxLength(UserFieldLimits.NameMaxLength, ErrorMessage = UserFieldMessages.FirstName)]
    public string FirstName { get; init; } = string.Empty;

    [Required(ErrorMessage = UserFieldMessages.LastName)]
    [TrimmedMaxLength(UserFieldLimits.NameMaxLength, ErrorMessage = UserFieldMessages.LastName)]
    public string LastName { get; init; } = string.Empty;

    [EmailFormat(ErrorMessage = UserFieldMessages.Email)]
    public string? Email { get; init; }

    [PhoneNumberLength(ErrorMessage = UserFieldMessages.PhoneNumber)]
    public string? PhoneNumber { get; init; }

    /// <summary>The account's version as the client last read it; compared, never trusted.</summary>
    [Required(ErrorMessage = UserFieldMessages.ConcurrencyStamp)]
    public string ConcurrencyStamp { get; init; } = string.Empty;
}
