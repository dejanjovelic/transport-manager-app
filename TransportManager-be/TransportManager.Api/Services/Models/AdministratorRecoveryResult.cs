namespace TransportManager.Api.Services.Models;

public enum AdministratorRecoveryResult
{
    Succeeded,
    NotEligible,
    PasswordPolicyRejected,
    PersistenceFailed
}
