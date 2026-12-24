using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IDriverService
{
    /// <summary>
    /// Reads one page (from 1) of the drivers matching the query's filters and search, in the
    /// query's ascending sort in the Serbian alphabet, with last name, first name, and identifier
    /// as tie-breakers.
    /// </summary>
    Task<DriverListDto> GetDriversAsync(DriverListQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads, without paging, the drivers the driver picker offers: every active driver without a vehicle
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

    /// <summary>
    /// Deactivates an active driver with <paramref name="request"/>'s reason, on behalf of the
    /// signed-in administrator: an unknown identifier is <c>DRIVER_NOT_FOUND</c> and an inactive
    /// driver <c>DRIVER_ALREADY_INACTIVE</c>. Stores the reason, time, and administrator, raises the
    /// driver's version, and writes <c>DriverDeactivated</c>. A driver on a vehicle is taken off it:
    /// the vehicle's version rises and <c>VehicleDriverRemovedOnDriverDeactivation</c> is written,
    /// all in one transaction.
    /// </summary>
    Task<DriverDto> DeactivateDriverAsync(
        ClaimsPrincipal actor,
        int id,
        DeactivateDriverRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reactivates the driver on behalf of the signed-in administrator, without a version: an
    /// unknown identifier is <c>DRIVER_NOT_FOUND</c> and an active driver
    /// <c>DRIVER_ALREADY_ACTIVE</c>. Clears the stored reason, time, and administrator, keeps the
    /// driver without a vehicle (the earlier assignment is never restored), raises the version by 1,
    /// and adds one <c>DriverReactivated</c> audit entry in the same transaction.
    /// </summary>
    Task<DriverDto> ReactivateDriverAsync(
        ClaimsPrincipal actor,
        int id,
        CancellationToken cancellationToken = default);
}
