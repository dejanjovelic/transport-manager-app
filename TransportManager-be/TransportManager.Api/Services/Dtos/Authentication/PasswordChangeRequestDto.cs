using System.ComponentModel.DataAnnotations;
using System.Text;

namespace TransportManager.Api.Services.Dtos.Authentication;

public sealed record PasswordChangeRequestDto(
    [Required] string CurrentPassword,
    [Required] string NewPassword,
    [Required] string ConfirmNewPassword)
{
    // Framework diagnostics may log action arguments; passwords are never printed.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(
            $"{nameof(CurrentPassword)} = ***, {nameof(NewPassword)} = ***, {nameof(ConfirmNewPassword)} = ***");
        return true;
    }
}
