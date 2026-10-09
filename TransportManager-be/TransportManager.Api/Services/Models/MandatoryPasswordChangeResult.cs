namespace TransportManager.Api.Services.Models;

public enum MandatoryPasswordChangeResult
{
    Succeeded,
    SessionNotRecognized,
    NotRestricted,
    ConfirmationMismatch,
    PolicyViolation,
    PasswordReused
}
