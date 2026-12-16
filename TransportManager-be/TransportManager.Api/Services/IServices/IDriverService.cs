using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Drivers;

namespace TransportManager.Api.Services.IServices;

public interface IDriverService
{
    /// <summary>
    /// Reads one page (from 1) of the active drivers, sorted by last name, first name, and
    /// identifier in the Serbian alphabet.
    /// </summary>
    Task<DriverListDto> GetDriversAsync(int page, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads, without paging, the drivers the driver picker offers: every driver without a vehicle
    /// plus, when <paramref name="vehicleId"/> is given, that vehicle's current driver; sorted by
    /// last name, first name, and identifier in the Serbian alphabet. An unknown vehicle is
    /// <c>VEHICLE_NOT_FOUND</c>.
    /// </summary>
    Task<List<DriverDto>> GetAssignableDriversAsync(int? vehicleId, CancellationToken cancellationToken = default);

    /// <summary>Reads one driver; an unknown identifier is <c>DRIVER_NOT_FOUND</c>.</summary>
    Task<DriverDto> GetDriverAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an active driver at version 1 and its <c>DriverCreated</c> audit entry in one
    /// transaction, on behalf of the signed-in <paramref name="actor"/>.
    /// </summary>
    Task<DriverDto> CreateDriverAsync(
        ClaimsPrincipal actor,
        CreateDriverRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the driver's names, phone, and note when <see cref="UpdateDriverRequestDto.Version"/>
    /// is current: an unknown identifier is <c>DRIVER_NOT_FOUND</c> and a stale version
    /// <c>DRIVER_VERSION_CONFLICT</c>. A change raises the version by 1 and adds one
    /// <c>DriverUpdated</c> audit entry in the same transaction; an unchanged save writes nothing.
    /// </summary>
    Task<DriverDto> UpdateDriverAsync(
        ClaimsPrincipal actor,
        int id,
        UpdateDriverRequestDto request,
        CancellationToken cancellationToken = default);
}
