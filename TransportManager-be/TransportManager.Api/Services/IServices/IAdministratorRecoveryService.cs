using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IAdministratorRecoveryService
{
    Task<AdministratorRecoveryCandidates> GetCandidatesAsync(
        CancellationToken cancellationToken = default);

    Task<bool> IsEligibleAsync(
        string username,
        CancellationToken cancellationToken = default);

    Task<AdministratorRecoveryResult> RecoverAsync(
        AdministratorRecoveryRequest request,
        CancellationToken cancellationToken = default);
}
