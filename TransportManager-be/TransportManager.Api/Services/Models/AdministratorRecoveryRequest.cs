using System.Text;

namespace TransportManager.Api.Services.Models;

public sealed record AdministratorRecoveryRequest(
    string Username,
    string TemporaryPassword,
    string ActorName)
{
    // Diagnostics may print the request; the temporary password is never included.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(
            $"{nameof(Username)} = {Username}, {nameof(TemporaryPassword)} = ***, {nameof(ActorName)} = {ActorName}");
        return true;
    }
}
