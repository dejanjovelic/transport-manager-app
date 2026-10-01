namespace TransportManager.Api.Services.Models;

public enum AdministratorBootstrapResult
{
    Succeeded,
    AdministratorAlreadyExists,
    InvalidProfile,
    PasswordPolicyRejected,
    UsernameRejected,
    PersistenceFailed
}
