using System.ComponentModel.DataAnnotations;
using System.Text;

namespace TransportManager.Api.Services.Dtos.Authentication;

// Properties, not a positional record: validation keys follow the JSON (camelCase) names only
// for properties. No C# 'required' modifier, so a missing field is a field error, not a JSON error.
public sealed record PasswordChangeRequestDto
{
    [Required]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required]
    public string NewPassword { get; init; } = string.Empty;

    [Required]
    public string ConfirmNewPassword { get; init; } = string.Empty;

    // Framework diagnostics may log action arguments; passwords are never printed.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(
            $"{nameof(CurrentPassword)} = ***, {nameof(NewPassword)} = ***, {nameof(ConfirmNewPassword)} = ***");
        return true;
    }
}
