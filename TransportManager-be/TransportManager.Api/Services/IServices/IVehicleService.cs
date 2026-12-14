using TransportManager.Api.Services.Dtos.Vehicles;

namespace TransportManager.Api.Services.IServices;

public interface IVehicleService
{
    /// <summary>
    /// Reads one page (from 1) of the active vehicles, sorted by registration plate in the Serbian
    /// alphabet, with the expiry warnings calculated from the server's local calendar date.
    /// </summary>
    Task<VehicleListDto> GetVehiclesAsync(int page, CancellationToken cancellationToken = default);
}
