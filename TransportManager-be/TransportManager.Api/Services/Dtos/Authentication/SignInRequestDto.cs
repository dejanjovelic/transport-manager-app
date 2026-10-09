using System.ComponentModel.DataAnnotations;
using System.Text;

namespace TransportManager.Api.Services.Dtos.Authentication;

public sealed record SignInRequestDto(
    [Required] string Username,
    [Required] string Password)
{
    // Framework diagnostics may log action arguments; submitted credentials are never printed.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"{nameof(Username)} = ***, {nameof(Password)} = ***");
        return true;
    }
}
