using System.Globalization;
using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Services;

public sealed class VehicleService(
    IVehicleRepository vehicleRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    TimeProvider timeProvider)
    : IVehicleService
{
    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<VehicleListDto> GetVehiclesAsync(int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var vehicles = await ExecuteWithBusyRetryAsync("VehicleListRead", vehicleRepository.ListAllAsync, cancellationToken);

        // The identifier only keeps the order stable should two rows ever share a plate.
        var matching = vehicles
            .Where(vehicle => vehicle.IsActive)
            .OrderBy(vehicle => vehicle.RegistrationPlate, SerbianComparer)
            .ThenBy(vehicle => vehicle.Id)
            .ToList();

        var (pageVehicles, totalPages) = ListPaging.TakePage(matching, page);
        // One date for the whole response, so every row is judged against the same day.
        var today = Today();
        var items = pageVehicles.Select(vehicle => ToDto(vehicle, today)).ToList();
        return new VehicleListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

    /// <summary>The server's local calendar date: "today" for the expiry warnings.</summary>
    private DateOnly Today() => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    private VehicleDto ToDto(Vehicle vehicle, DateOnly today) =>
        mapper.Map<VehicleDto>(vehicle) with
        {
            RegistrationExpiryWarning = ExpiryWarnings.For(vehicle.RegistrationExpiresOn, today),
            NextInspectionWarning = ExpiryWarnings.For(vehicle.NextInspectionOn, today)
        };

    private async Task<T> ExecuteWithBusyRetryAsync<T>(
        string operationName,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
                operationName,
                operation,
                unitOfWork.DiscardFailedAttempt,
                cancellationToken);
        }
        catch (Exception exception) when (SqliteBusyRetryPolicy.IsBusy(exception))
        {
            throw new ServiceUnavailableException(
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }
    }
}
