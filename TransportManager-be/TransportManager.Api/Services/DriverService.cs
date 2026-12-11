using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class DriverService(
    IDriverRepository driverRepository,
    IUnitOfWork unitOfWork,
    IAuditEntryRepository auditEntryRepository,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    TimeProvider timeProvider,
    ILogger<DriverService> logger)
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

    public async Task<DriverDto> GetDriverAsync(int id, CancellationToken cancellationToken = default)
    {
        var driver = await ExecuteWithBusyRetryAsync(
            "DriverRead",
            retryCancellationToken => driverRepository.FindAsync(id, retryCancellationToken),
            cancellationToken);

        return driver is null ? throw DriverNotFound() : mapper.Map<DriverDto>(driver);
    }

    public async Task<DriverDto> CreateDriverAsync(
        ClaimsPrincipal actor,
        CreateDriverRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        // The authorization policy has already checked the role on claims that the security
        // stamp validator rebuilt for this request; the actor is recorded from them.
        var actorUserId = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorName = actor.Identity?.Name;
        if (actorUserId is null || actorName is null)
        {
            throw new UnauthorizedException();
        }

        // The request attributes have already validated the format; the values are normalized
        // here so that what is stored never depends on how the client formatted them.
        var firstName = UserFieldNormalization.NormalizeWhitespace(request.FirstName)
            ?? throw new ArgumentException("The first name was not validated before the service ran.", nameof(request));
        var lastName = UserFieldNormalization.NormalizeWhitespace(request.LastName)
            ?? throw new ArgumentException("The last name was not validated before the service ran.", nameof(request));

        var created = await ExecuteWithBusyRetryAsync(
            "DriverCreateTransaction",
            retryCancellationToken => CreateOnceAsync(
                actorUserId,
                actorName,
                new Driver
                {
                    FirstName = firstName,
                    LastName = lastName,
                    PhoneNumber = UserFieldNormalization.NormalizeWhitespace(request.PhoneNumber),
                    Note = UserFieldNormalization.TrimToNull(request.Note),
                    IsActive = true,
                    Version = 1
                },
                retryCancellationToken),
            cancellationToken);

        logger.LogInformation("Driver {DriverId} created by user {ActorUserId}", created.Id, actorUserId);
        return created;
    }

    private async Task<DriverDto> CreateOnceAsync(
        string actorUserId,
        string actorName,
        Driver driver,
        CancellationToken cancellationToken)
    {
        // A retry receives the same entity; a failed attempt may have given it an identifier.
        driver.Id = 0;
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // The driver is saved first, so that the audit entry can name its new identifier;
            // both saves commit together or not at all.
            driverRepository.Add(driver);
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.DriverCreated,
                EntityType = AuditEntityTypes.Driver,
                EntityId = driver.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = EntityKey(driver),
                Changes = JsonSerializer.Serialize(new
                {
                    FirstName = Created(driver.FirstName),
                    LastName = Created(driver.LastName),
                    PhoneNumber = Created(driver.PhoneNumber),
                    Note = Created(driver.Note),
                    IsActive = Created(driver.IsActive)
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var created = mapper.Map<DriverDto>(driver);
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    /// <summary>The driver's <c>Prezime Ime</c>, for example <c>Petrović Marko</c>.</summary>
    private static string EntityKey(Driver driver) => $"{driver.LastName} {driver.FirstName}";

    private static object Created<T>(T value) => new { Old = (object?)null, New = value };

    private static NotFoundException DriverNotFound() => new("DRIVER_NOT_FOUND", "Vozač nije pronađen.");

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
