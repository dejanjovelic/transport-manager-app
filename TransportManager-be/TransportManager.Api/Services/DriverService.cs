using System.Globalization;
using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Services;

public sealed class DriverService(
    IDriverRepository driverRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper)
    : IDriverService
{
    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<DriverListDto> GetDriversAsync(int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var drivers = await ExecuteWithBusyRetryAsync("DriverListRead", driverRepository.ListAllAsync, cancellationToken);

        // The identifier is the final tie-breaker, so drivers with the same name keep their order across pages.
        var matching = drivers
            .Where(driver => driver.IsActive)
            .OrderBy(driver => driver.LastName, SerbianComparer)
            .ThenBy(driver => driver.FirstName, SerbianComparer)
            .ThenBy(driver => driver.Id)
            .ToList();

        var (pageDrivers, totalPages) = ListPaging.TakePage(matching, page);
        var items = mapper.Map<List<DriverDto>>(pageDrivers);
        return new DriverListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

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
