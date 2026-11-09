using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Users;

// Properties, not a positional record: validation keys follow the JSON (camelCase) names only
// for properties. No C# 'required' modifier, so a missing field is a field error, not a JSON error.
// [Required] already treats a value of only whitespace as missing, and every format attribute
// ignores blank values, so a blank required field reports only its required message.
public sealed record CreateUserRequestDto
{
    [Required(ErrorMessage = UserFieldMessages.Username)]
    [Username(ErrorMessage = UserFieldMessages.Username)]
    public string Username { get; init; } = string.Empty;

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

    [Required(ErrorMessage = UserFieldMessages.Role)]
    [UserRole(ErrorMessage = UserFieldMessages.Role)]
    public string Role { get; init; } = string.Empty;
}
