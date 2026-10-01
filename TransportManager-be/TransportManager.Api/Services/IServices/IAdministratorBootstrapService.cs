using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IAdministratorBootstrapService
{
    Task<bool> CanBootstrapAsync(CancellationToken cancellationToken = default);

    Task<AdministratorBootstrapResult> BootstrapAsync(
        AdministratorBootstrapRequest request,
        CancellationToken cancellationToken = default);
}
