namespace TransportManager.Api.Services.Models;

/// <param name="ActiveAccountCount">
/// The number of active accounts, read inside the recovery transaction before commit; zero
/// unless the recovery succeeded.
/// </param>
public sealed record AdministratorRecoveryOutcome(
    AdministratorRecoveryResult Result,
    int ActiveAccountCount = 0);
