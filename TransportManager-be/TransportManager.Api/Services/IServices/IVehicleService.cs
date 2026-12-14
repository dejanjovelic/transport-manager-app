using System.Security.Claims;
using TransportManager.Api.Services.Dtos.Vehicles;

namespace TransportManager.Api.Services.IServices;

public interface IVehicleService
{
    /// <summary>
    /// Reads one page (from 1) of the active vehicles, sorted by registration plate in the Serbian
    /// alphabet, with the expiry warnings calculated from the server's local calendar date.
    /// </summary>
    Task<VehicleListDto> GetVehiclesAsync(int page, CancellationToken cancellationToken = default);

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
}
