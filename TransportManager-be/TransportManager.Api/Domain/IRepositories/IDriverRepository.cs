namespace TransportManager.Api.Domain.IRepositories;

public interface IDriverRepository
{
    /// <summary>Reads every driver, active and inactive, without change tracking and in no defined order.</summary>
    Task<List<Driver>> ListAllAsync(CancellationToken cancellationToken = default);
}
