namespace TransportManager.Api.Services.Models;

public enum PasswordChangeResult
{
    Succeeded,
    SessionNotRecognized,
    NotNormalSession,
    ConfirmationMismatch,
    PolicyViolation,
    ChangeLocked,
    CurrentPasswordIncorrect,
    PasswordUnchanged
}
