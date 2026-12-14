namespace TransportManager.Api.Domain.IRepositories;

public interface IVehicleStatusRepository
{
    /// <summary>Reads the codes of every stored vehicle status.</summary>
    Task<List<string>> ListCodesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the status with the given code, tracked, so that a new vehicle can reference it
    /// without the status being inserted again.
    /// </summary>
    Task<VehicleStatus?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Adds a new vehicle status; it is written by the next save of the unit of work.</summary>
    void Add(VehicleStatus status);
}
