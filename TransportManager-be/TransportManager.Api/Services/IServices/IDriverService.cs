using TransportManager.Api.Services.Dtos.Drivers;

namespace TransportManager.Api.Services.IServices;

public interface IDriverService
{
    /// <summary>
    /// Reads one page (from 1) of the active drivers, sorted by last name, first name, and
    /// identifier in the Serbian alphabet.
    /// </summary>
    Task<DriverListDto> GetDriversAsync(int page, CancellationToken cancellationToken = default);
}
