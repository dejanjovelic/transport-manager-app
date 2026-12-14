namespace TransportManager.Api.Domain.IRepositories;

public interface IVehicleRepository
{
    /// <summary>
    /// Reads every vehicle, active and inactive, with its operational status, without change
    /// tracking and in no defined order.
    /// </summary>
    Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default);
}
