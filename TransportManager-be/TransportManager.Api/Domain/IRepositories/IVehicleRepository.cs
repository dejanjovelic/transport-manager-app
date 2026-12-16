namespace TransportManager.Api.Domain.IRepositories;

public interface IVehicleRepository
{
    /// <summary>
    /// Reads every vehicle, active and inactive, with its operational status and current driver, without change
    /// tracking and in no defined order.
    /// </summary>
    Task<List<Vehicle>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads one vehicle with its operational status and current driver, without change tracking.</summary>
    Task<Vehicle?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one vehicle with its operational status and current driver, and with change tracking, so changes to it are
    /// written by the next save of the unit of work; null when no vehicle has the identifier.
    /// </summary>
    Task<Vehicle?> FindForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the vehicle, active or inactive, whose plate comparison key equals
    /// <paramref name="registrationPlateKey"/>, without change tracking.
    /// </summary>
    Task<Vehicle?> FindByPlateKeyAsync(string registrationPlateKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the vehicle, active or inactive, whose current driver is <paramref name="driverId"/>,
    /// without change tracking; null when the driver is on no vehicle.
    /// </summary>
    Task<Vehicle?> FindByCurrentDriverAsync(int driverId, CancellationToken cancellationToken = default);

    /// <summary>Adds a new vehicle; it is written by the next save of the unit of work.</summary>
    void Add(Vehicle vehicle);
}
