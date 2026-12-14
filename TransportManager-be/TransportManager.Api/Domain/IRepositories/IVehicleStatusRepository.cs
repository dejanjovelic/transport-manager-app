namespace TransportManager.Api.Domain.IRepositories;

public interface IVehicleStatusRepository
{
    /// <summary>Reads the codes of every stored vehicle status.</summary>
    Task<List<string>> ListCodesAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds a new vehicle status; it is written by the next save of the unit of work.</summary>
    void Add(VehicleStatus status);
}
