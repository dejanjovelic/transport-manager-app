using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Identity;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Drivers;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class DriverService(
    IDriverRepository driverRepository,
    IVehicleRepository vehicleRepository,
    IUnitOfWork unitOfWork,
    IAuditEntryRepository auditEntryRepository,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    UserManager<ApplicationUser> userManager,
    TimeProvider timeProvider,
    ILogger<DriverService> logger)
    : IDriverService
{
    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<DriverListDto> GetDriversAsync(DriverListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = query.Page;
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var drivers = await ExecuteWithBusyRetryAsync("DriverListRead", driverRepository.ListAllAsync, cancellationToken);

        var search = ListSearch.Prepare(query.Search);
        // The phone is compared without its separators; with nothing left, it is not compared at all.
        var phoneSearch = search is null ? null : WithoutPhoneSeparators(search);
        var matching = Sort(
                drivers
                    .Where(driver => query.Status switch
                    {
                        DriverStatusFilter.Active => driver.IsActive,
                        DriverStatusFilter.Inactive => !driver.IsActive,
                        _ => true
                    })
                    .Where(driver => query.Assignment switch
                    {
                        DriverAssignmentFilter.Assigned => driver.CurrentVehicle is not null,
                        DriverAssignmentFilter.Unassigned => driver.CurrentVehicle is null,
                        _ => true
                    })
                    .Where(driver => search is null || MatchesSearch(driver, search, phoneSearch)),
                query.Sort)
            .ToList();

        var (pageDrivers, totalPages) = ListPaging.TakePage(matching, page);
        var items = mapper.Map<List<DriverDto>>(pageDrivers);
        return new DriverListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

    /// <summary>
    /// Ascending in the chosen order, then by last name, first name, and identifier, so drivers
    /// with the same name keep their order across pages.
    /// </summary>
    private static IOrderedEnumerable<Driver> Sort(IEnumerable<Driver> drivers, DriverSort sort)
    {
        var ordered = sort switch
        {
            DriverSort.FirstName => drivers.OrderBy(driver => driver.FirstName, SerbianComparer),
            // Drivers without a vehicle come after every driver with one.
            DriverSort.VehiclePlate => drivers
                .OrderBy(driver => driver.CurrentVehicle is null)
                .ThenBy(driver => driver.CurrentVehicle?.RegistrationPlate, SerbianComparer),
            _ => drivers.OrderBy(driver => driver.LastName, SerbianComparer)
        };
        return ordered
            .ThenBy(driver => driver.LastName, SerbianComparer)
            .ThenBy(driver => driver.FirstName, SerbianComparer)
            .ThenBy(driver => driver.Id);
    }

    private static bool MatchesSearch(Driver driver, string upperSearch, string? phoneSearch) =>
        ListSearch.Contains(driver.FirstName, upperSearch)
        || ListSearch.Contains(driver.LastName, upperSearch)
        || (phoneSearch is { Length: > 0 }
            && driver.PhoneNumber is { } phone
            && ListSearch.Contains(WithoutPhoneSeparators(phone), phoneSearch))
        || (driver.CurrentVehicle is { } vehicle && ListSearch.Contains(vehicle.RegistrationPlate, upperSearch));

    // Spaces, slashes, and hyphens do not count in a phone number (docs/DESIGN.md, "Driver list"),
    // so "064-1234" finds "064 123 4567". Every whitespace character counts as a space.
    private static string WithoutPhoneSeparators(string value) =>
        string.Concat(value.Where(character => !char.IsWhiteSpace(character) && character is not ('/' or '-')));

    public async Task<List<DriverDto>> GetAssignableDriversAsync(
        int? vehicleId,
        CancellationToken cancellationToken = default)
    {
        var drivers = await ExecuteWithBusyRetryAsync(
            "AssignableDriverListRead",
            async retryCancellationToken =>
            {
                // Read in one attempt, so a retry never pairs a vehicle check with a later driver list.
                if (vehicleId is { } id && await vehicleRepository.FindAsync(id, retryCancellationToken) is null)
                {
                    throw new NotFoundException("VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
                }

                return await driverRepository.ListAllAsync(retryCancellationToken);
            },
            cancellationToken);

        // Active drivers without a vehicle, plus the given vehicle's own driver (docs/DESIGN.md,
        // "Driver picker"). An inactive driver is never offered, also not as a vehicle's own driver.
        var assignable = drivers
            .Where(driver => driver.IsActive)
            .Where(driver => driver.CurrentVehicle is null
                || (vehicleId is not null && driver.CurrentVehicle.Id == vehicleId))
            .OrderBy(driver => driver.LastName, SerbianComparer)
            .ThenBy(driver => driver.FirstName, SerbianComparer)
            .ThenBy(driver => driver.Id)
            .ToList();

        return mapper.Map<List<DriverDto>>(assignable);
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

        var (actorUserId, actorName) = ReadActor(actor);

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

    public async Task<DriverDto> UpdateDriverAsync(
        ClaimsPrincipal actor,
        int id,
        UpdateDriverRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);

        // Normalized the same way as on create, so an unchanged save is recognized whatever the
        // formatting of the request.
        var values = new DriverValues(
            UserFieldNormalization.NormalizeWhitespace(request.FirstName)
                ?? throw new ArgumentException("The first name was not validated before the service ran.", nameof(request)),
            UserFieldNormalization.NormalizeWhitespace(request.LastName)
                ?? throw new ArgumentException("The last name was not validated before the service ran.", nameof(request)),
            UserFieldNormalization.NormalizeWhitespace(request.PhoneNumber),
            UserFieldNormalization.TrimToNull(request.Note));
        var sentVersion = request.Version
            ?? throw new ArgumentException("The version was not validated before the service ran.", nameof(request));

        var (updated, changed) = await ExecuteWithBusyRetryAsync(
            "DriverUpdateTransaction",
            retryCancellationToken => UpdateOnceAsync(
                actorUserId,
                actorName,
                id,
                sentVersion,
                values,
                retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation("Driver {DriverId} updated by user {ActorUserId}", updated.Id, actorUserId);
        }

        return updated;
    }

    private async Task<(DriverDto Driver, bool Changed)> UpdateOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        int sentVersion,
        DriverValues values,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: driver exists, then the version. The
            // transaction holds the write lock, so nothing changes between this read and the save.
            var driver = await driverRepository.FindForUpdateAsync(id, cancellationToken) ?? throw DriverNotFound();

            // The version the client sent is compared, never the one just loaded.
            if (driver.Version != sentVersion)
            {
                throw new ConflictException(
                    "DRIVER_VERSION_CONFLICT",
                    "Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.");
            }

            // After the version and before the unchanged-save check: an inactive driver is read-only
            // until reactivated (docs/DESIGN.md, "Vehicle and driver error codes").
            if (!driver.IsActive)
            {
                throw new BadRequestException(
                    "DRIVER_INACTIVE",
                    "Neaktivan vozač se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.");
            }

            // Checked explicitly, not through EF Core change tracking (docs/DESIGN.md, "Unchanged save").
            var changes = new Dictionary<string, object>(StringComparer.Ordinal);
            AddChange(changes, nameof(Driver.FirstName), driver.FirstName, values.FirstName);
            AddChange(changes, nameof(Driver.LastName), driver.LastName, values.LastName);
            AddChange(changes, nameof(Driver.PhoneNumber), driver.PhoneNumber, values.PhoneNumber);
            AddChange(changes, nameof(Driver.Note), driver.Note, values.Note);

            if (changes.Count == 0)
            {
                // The same values with a current version: nothing is written and nothing audited.
                var unchanged = mapper.Map<DriverDto>(driver);
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            driver.FirstName = values.FirstName;
            driver.LastName = values.LastName;
            driver.PhoneNumber = values.PhoneNumber;
            driver.Note = values.Note;
            driver.Version++;

            // The driver is saved before the audit entry is added, so the order of the writes is
            // fixed (one save may order them either way); both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.DriverUpdated,
                EntityType = AuditEntityTypes.Driver,
                EntityId = driver.Id.ToString(CultureInfo.InvariantCulture),
                // The name after the change; an old name stays in Changes.
                EntityKey = EntityKey(driver),
                Changes = JsonSerializer.Serialize(changes)
            });

            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var updated = mapper.Map<DriverDto>(driver);
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, true);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<DriverDto> DeactivateDriverAsync(
        ClaimsPrincipal actor,
        int id,
        DeactivateDriverRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);
        var reason = UserFieldNormalization.NormalizeWhitespace(request.Reason)
            ?? throw new ArgumentException("The reason was not validated before the service ran.", nameof(request));

        var (deactivated, removedFromVehicleId) = await ExecuteWithBusyRetryAsync(
            "DriverDeactivationTransaction",
            retryCancellationToken => DeactivateOnceAsync(actorUserId, actorName, id, reason, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Driver {DriverId} deactivated and removed from vehicle {RemovedFromVehicleId} by administrator {ActorUserId}",
            deactivated.Id,
            removedFromVehicleId,
            actorUserId);
        return deactivated;
    }

    private async Task<(DriverDto Driver, int? RemovedFromVehicleId)> DeactivateOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        string reason,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: driver exists, then it is still active.
            // There is no version. The transaction holds the write lock, so of two deactivations at
            // the same moment the second reads the first one's result, and no assignment can give
            // the driver a vehicle between this read and the save.
            var driver = await driverRepository.FindForUpdateAsync(id, cancellationToken) ?? throw DriverNotFound();

            if (!driver.IsActive)
            {
                throw new BadRequestException("DRIVER_ALREADY_INACTIVE", "Vozač je već neaktivan.");
            }

            // The administrator's full name as it is now, as for vehicle deactivation (docs/DESIGN.md,
            // "Vehicle and driver planning decisions"); an account that cannot be read is no session.
            var administrator = await userManager.FindByIdAsync(actorUserId) ?? throw new UnauthorizedException();
            var administratorName = $"{administrator.FirstName} {administrator.LastName}";

            var occurredAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            var vehicle = driver.CurrentVehicle;

            driver.IsActive = false;
            driver.DeactivationReason = reason;
            driver.DeactivatedAtUtc = occurredAtUtc;
            driver.DeactivatedByUserId = actorUserId;
            driver.DeactivatedByName = administratorName;
            driver.Version++;

            if (vehicle is not null)
            {
                // The assignment is stored on the vehicle, so its row changes too and its version
                // rises (docs/DESIGN.md, "Version storage for vehicles and drivers").
                vehicle.CurrentDriverId = null;
                vehicle.CurrentDriver = null;
                driver.CurrentVehicle = null;
                vehicle.Version++;
            }

            // The rows are saved before the audit entries are added, so the order of the writes is
            // fixed; everything commits together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = occurredAtUtc,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.DriverDeactivated,
                EntityType = AuditEntityTypes.Driver,
                EntityId = driver.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = EntityKey(driver),
                Changes = JsonSerializer.Serialize(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    [nameof(Driver.IsActive)] = new { Old = true, New = false },
                    [nameof(Driver.DeactivationReason)] = new { Old = (string?)null, New = reason }
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            if (vehicle is not null)
            {
                // A separate entry on the vehicle records the cause in its own history (docs/DESIGN.md,
                // "Vehicle and driver audit entries"). The name as it is now: a later rename does not
                // change this entry.
                auditEntryRepository.Add(new AuditEntry
                {
                    OccurredAtUtc = occurredAtUtc,
                    ActorType = AuditActorTypes.SignedInUser,
                    ActorUserId = actorUserId,
                    ActorName = actorName,
                    Operation = AuditOperations.VehicleDriverRemovedOnDriverDeactivation,
                    EntityType = AuditEntityTypes.Vehicle,
                    EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                    EntityKey = vehicle.RegistrationPlate,
                    Changes = JsonSerializer.Serialize(new
                    {
                        CurrentDriver = new
                        {
                            Old = new { driver.Id, Name = EntityKey(driver) },
                            New = (object?)null
                        }
                    })
                });
                await unitOfWork.SaveAsync(cancellationToken);
            }

            // Built before commit: no database operation follows a successful commit.
            var deactivated = mapper.Map<DriverDto>(driver);
            await unitOfWork.CommitAsync(cancellationToken);
            return (deactivated, vehicle?.Id);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<DriverDto> ReactivateDriverAsync(
        ClaimsPrincipal actor,
        int id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var (actorUserId, actorName) = ReadActor(actor);

        var reactivated = await ExecuteWithBusyRetryAsync(
            "DriverReactivationTransaction",
            retryCancellationToken => ReactivateOnceAsync(actorUserId, actorName, id, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Driver {DriverId} reactivated by administrator {ActorUserId}",
            reactivated.Id,
            actorUserId);
        return reactivated;
    }

    private async Task<DriverDto> ReactivateOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: driver exists, then it is still inactive.
            // There is no version. The transaction holds the write lock, so of two reactivations at
            // the same moment the second reads the first one's result.
            var driver = await driverRepository.FindForUpdateAsync(id, cancellationToken) ?? throw DriverNotFound();

            if (driver.IsActive)
            {
                throw new BadRequestException("DRIVER_ALREADY_ACTIVE", "Vozač je već aktivan.");
            }

            var oldReason = driver.DeactivationReason;

            // The deactivation already took the driver off their vehicle; the assignment is never
            // restored (docs/DESIGN.md, "Lifecycle, audit, and concurrent changes").
            driver.IsActive = true;
            driver.DeactivationReason = null;
            driver.DeactivatedAtUtc = null;
            driver.DeactivatedByUserId = null;
            driver.DeactivatedByName = null;
            driver.Version++;

            // The driver is saved before the audit entry is added, so the order of the writes is
            // fixed; both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.DriverReactivated,
                EntityType = AuditEntityTypes.Driver,
                EntityId = driver.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = EntityKey(driver),
                Changes = JsonSerializer.Serialize(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    [nameof(Driver.IsActive)] = new { Old = false, New = true },
                    [nameof(Driver.DeactivationReason)] = new { Old = oldReason, New = (string?)null }
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var reactivated = mapper.Map<DriverDto>(driver);
            await unitOfWork.CommitAsync(cancellationToken);
            return reactivated;
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    /// <summary>
    /// The acting user's identifier and username. The authorization policy has already checked the
    /// role on claims that the security stamp validator rebuilt for this request.
    /// </summary>
    private static (string UserId, string Name) ReadActor(ClaimsPrincipal actor)
    {
        var actorUserId = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorName = actor.Identity?.Name;
        return actorUserId is null || actorName is null
            ? throw new UnauthorizedException()
            : (actorUserId, actorName);
    }

    private static void AddChange(Dictionary<string, object> changes, string field, string? old, string? @new)
    {
        if (!string.Equals(old, @new, StringComparison.Ordinal))
        {
            changes[field] = new { Old = old, New = @new };
        }
    }

    /// <summary>The driver's <c>Prezime Ime</c>, for example <c>Petrović Marko</c>.</summary>
    private static string EntityKey(Driver driver) => $"{driver.LastName} {driver.FirstName}";

    private static object Created<T>(T value) => new { Old = (object?)null, New = value };

    private static NotFoundException DriverNotFound() => new("DRIVER_NOT_FOUND", "Vozač nije pronađen.");

    /// <summary>The driver's editable fields after normalization.</summary>
    private sealed record DriverValues(string FirstName, string LastName, string? PhoneNumber, string? Note);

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
