using System.Text;

namespace TransportManager.Api.Services.Dtos.Users;

/// <summary>
/// The created account and its server-generated temporary password. The password is returned
/// only here, exactly once; the client caches only <see cref="User"/>.
/// </summary>
public sealed record CreateUserResponseDto(UserDto User, string TemporaryPassword)
{
    // No logging level may expose the temporary password through this record's string form.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"{nameof(User)} = {User}, {nameof(TemporaryPassword)} = ***");
        return true;
    }
}
