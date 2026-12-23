using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IVehicleService
{
    /// <summary>
    /// Reads one page (from 1) of the vehicles matching the query's filters and search, in the
    /// query's ascending sort with the registration plate as the final tie-breaker. The expiry
    /// warnings, and so the warning filter, use the server's local calendar date.
    /// </summary>
    Task<VehicleListDto> GetVehiclesAsync(VehicleListQuery query, CancellationToken cancellationToken = default);

    /// <summary>Reads one vehicle; an unknown identifier is <c>VEHICLE_NOT_FOUND</c>.</summary>
    Task<VehicleDto> GetVehicleAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an active vehicle with the status <c>AVAILABLE</c>, no driver, and version 1, and
    /// its <c>VehicleCreated</c> audit entry in one transaction, on behalf of the signed-in
    /// <paramref name="actor"/>. A plate that is the same as an existing vehicle's after removing
    /// spaces and hyphens is <c>VEHICLE_PLATE_TAKEN</c>, naming the existing vehicle's plate.
    /// </summary>
    Task<VehicleDto> CreateVehicleAsync(
        ClaimsPrincipal actor,
        CreateVehicleRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the vehicle's plate, make, model, starting mileage, dates, and consumption norm when
    /// <see cref="UpdateVehicleRequestDto.Version"/> is current: an unknown identifier is
    /// <c>VEHICLE_NOT_FOUND</c>, a stale version <c>VEHICLE_VERSION_CONFLICT</c>, an inactive
    /// vehicle <c>VEHICLE_INACTIVE</c> (also for an unchanged save), and a plate that is the same
    /// as another vehicle's <c>VEHICLE_PLATE_TAKEN</c>. A change raises the version by
    /// 1 and adds one <c>VehicleUpdated</c> audit entry in the same transaction; an unchanged save
    /// writes nothing. The status and the driver are never changed.
    /// </summary>
    Task<VehicleDto> UpdateVehicleAsync(
        ClaimsPrincipal actor,
        int id,
        UpdateVehicleRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the vehicle's operational status when <see cref="ChangeVehicleStatusRequestDto.Version"/>
    /// is current: an unknown identifier is <c>VEHICLE_NOT_FOUND</c>, a stale version
    /// <c>VEHICLE_VERSION_CONFLICT</c>, and an inactive vehicle <c>VEHICLE_INACTIVE</c>. A change raises the version by 1 and adds one
    /// <c>VehicleStatusChanged</c> audit entry in the same transaction; choosing the current status
    /// (in any letter case) writes nothing and returns the unchanged vehicle.
    /// </summary>
    Task<VehicleDto> ChangeVehicleStatusAsync(
        ClaimsPrincipal actor,
        int id,
        ChangeVehicleStatusRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Assigns the driver <see cref="AssignVehicleDriverRequestDto.DriverId"/> to the vehicle, or
    /// removes its driver when that is null, when the version is current. Checks in order: an
    /// unknown vehicle is <c>VEHICLE_NOT_FOUND</c>, a stale version <c>VEHICLE_VERSION_CONFLICT</c>,
    /// an inactive vehicle <c>VEHICLE_INACTIVE</c>, an unknown driver <c>DRIVER_NOT_FOUND</c>, and a driver on another vehicle
    /// <c>DRIVER_ALREADY_ASSIGNED</c> naming that vehicle's plate. A change raises the version by 1
    /// and adds one <c>VehicleDriverChanged</c> audit entry in the same transaction; choosing the
    /// current driver, or none for a vehicle without one, writes nothing and returns the unchanged
    /// vehicle. The driver is never moved from another vehicle.
    /// </summary>
    Task<VehicleDto> AssignDriverAsync(
        ClaimsPrincipal actor,
        int id,
        AssignVehicleDriverRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deactivates the vehicle on behalf of the signed-in administrator, without a version: an
    /// unknown identifier is <c>VEHICLE_NOT_FOUND</c> and an inactive vehicle
    /// <c>VEHICLE_ALREADY_INACTIVE</c>. Stores the normalized reason, the time, and the
    /// administrator's identifier and full name, removes the current driver (the driver stays
    /// active), keeps the operational status, raises the version by 1, and adds one
    /// <c>VehicleDeactivated</c> audit entry in the same transaction.
    /// </summary>
    Task<VehicleDto> DeactivateVehicleAsync(
        ClaimsPrincipal actor,
        int id,
        DeactivateVehicleRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reactivates the vehicle on behalf of the signed-in administrator, without a version: an
    /// unknown identifier is <c>VEHICLE_NOT_FOUND</c> and an active vehicle
    /// <c>VEHICLE_ALREADY_ACTIVE</c>. Clears the stored reason, time, and administrator, sets the
    /// operational status to <c>AVAILABLE</c>, keeps the vehicle without a driver (the earlier
    /// status and driver are never restored), raises the version by 1, and adds one
    /// <c>VehicleReactivated</c> audit entry in the same transaction.
    /// </summary>
    Task<VehicleDto> ReactivateVehicleAsync(
        ClaimsPrincipal actor,
        int id,
        CancellationToken cancellationToken = default);
}
