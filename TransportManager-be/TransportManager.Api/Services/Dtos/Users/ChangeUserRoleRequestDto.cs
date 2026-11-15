using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Users;

// Properties, not a positional record, for the same reasons as CreateUserRequestDto: camelCase
// validation keys and field errors (not JSON errors) for missing members.
public sealed record ChangeUserRoleRequestDto
{
    [Required(ErrorMessage = UserFieldMessages.Role)]
    [UserRole(ErrorMessage = UserFieldMessages.Role)]
    public string Role { get; init; } = string.Empty;

    /// <summary>The account's version as the client last read it; compared, never trusted.</summary>
    [Required(ErrorMessage = UserFieldMessages.ConcurrencyStamp)]
    public string ConcurrencyStamp { get; init; } = string.Empty;
}
