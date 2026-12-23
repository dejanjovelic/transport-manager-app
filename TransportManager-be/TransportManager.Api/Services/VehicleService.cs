using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class VehicleService(
    IVehicleRepository vehicleRepository,
    IVehicleStatusRepository vehicleStatusRepository,
    IDriverRepository driverRepository,
    IAuditEntryRepository auditEntryRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    UserManager<ApplicationUser> userManager,
    TimeProvider timeProvider,
    ILogger<VehicleService> logger)
    : IVehicleService
{
    private static readonly CultureInfo SerbianCulture = CultureInfo.GetCultureInfo("sr-Latn-RS");

    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer = StringComparer.Create(SerbianCulture, ignoreCase: false);

    private static readonly StringComparer SerbianIgnoreCaseComparer = StringComparer.Create(SerbianCulture, ignoreCase: true);

    public async Task<VehicleListDto> GetVehiclesAsync(VehicleListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = query.Page;
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var vehicles = await ExecuteWithBusyRetryAsync("VehicleListRead", vehicleRepository.ListAllAsync, cancellationToken);

        // One date for the whole response, so the warning filter and every row's badges are
        // judged against the same day.
        var today = Today();
        var operationalStatus = query.OperationalStatus is { } filter ? StatusCode(filter) : null;
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim().ToUpper(SerbianCulture);
        var matching = Sort(
                vehicles
                    .Where(vehicle => query.Status switch
                    {
                        VehicleStatusFilter.Active => vehicle.IsActive,
                        VehicleStatusFilter.Inactive => !vehicle.IsActive,
                        _ => true
                    })
                    .Where(vehicle => operationalStatus is null || vehicle.Status.Code == operationalStatus)
                    .Where(vehicle => !query.WarningsOnly || HasWarning(vehicle, today))
                    .Where(vehicle => search is null || MatchesSearch(vehicle, search)),
                query.Sort)
            .ToList();

        var (pageVehicles, totalPages) = ListPaging.TakePage(matching, page);
        var items = pageVehicles.Select(vehicle => ToDto(vehicle, today)).ToList();
        return new VehicleListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

    /// <summary>
    /// Ascending in the chosen order, then by registration plate, so paging stays stable. The
    /// identifier only keeps the order stable should two rows ever share a plate.
    /// </summary>
    private static IOrderedEnumerable<Vehicle> Sort(IEnumerable<Vehicle> vehicles, VehicleSort sort)
    {
        var ordered = sort switch
        {
            // Letter case is ignored, so "Volvo" and "VOLVO" form one group ordered by model
            // (decided by the user on 2026-12-22, vehicles-and-drivers Slice 11).
            VehicleSort.MakeModel => vehicles
                .OrderBy(vehicle => vehicle.Make, SerbianIgnoreCaseComparer)
                .ThenBy(vehicle => vehicle.Model, SerbianIgnoreCaseComparer)
                .ThenBy(vehicle => vehicle.RegistrationPlate, SerbianComparer),
            VehicleSort.EstimatedMileage => vehicles
                // Until trips exist, the estimate equals the starting mileage.
                .OrderBy(vehicle => vehicle.StartingMileage)
                .ThenBy(vehicle => vehicle.RegistrationPlate, SerbianComparer),
            // The earlier of the two dates, so expired dates come first; a vehicle without
            // either date comes after every vehicle with at least one.
            VehicleSort.NearestExpiration => vehicles
                .OrderBy(vehicle => NearestExpiration(vehicle) is null)
                .ThenBy(NearestExpiration)
                .ThenBy(vehicle => vehicle.RegistrationPlate, SerbianComparer),
            _ => vehicles.OrderBy(vehicle => vehicle.RegistrationPlate, SerbianComparer)
        };
        return ordered.ThenBy(vehicle => vehicle.Id);
    }

    private static DateOnly? NearestExpiration(Vehicle vehicle) =>
        (vehicle.RegistrationExpiresOn, vehicle.NextInspectionOn) switch
        {
            ({ } registration, { } inspection) => registration < inspection ? registration : inspection,
            ({ } registration, null) => registration,
            (null, var inspection) => inspection
        };

    private static bool HasWarning(Vehicle vehicle, DateOnly today) =>
        ExpiryWarnings.For(vehicle.RegistrationExpiresOn, today) != ExpiryWarning.None
        || ExpiryWarnings.For(vehicle.NextInspectionOn, today) != ExpiryWarning.None;

    private static bool MatchesSearch(Vehicle vehicle, string upperSearch) =>
        ContainsSearch(vehicle.RegistrationPlate, upperSearch)
        || ContainsSearch(vehicle.Make, upperSearch)
        || ContainsSearch(vehicle.Model, upperSearch)
        || (vehicle.CurrentDriver is { } driver
            && (ContainsSearch(driver.FirstName, upperSearch) || ContainsSearch(driver.LastName, upperSearch)));

    // Serbian casing (š finds Š) with an exact character match, so diacritics still count (s does
    // not find š), as in the user list. Culture collation is not used here: it treats dž, lj and
    // nj as indivisible, so "l" would not find "Ljubić".
    private static bool ContainsSearch(string value, string upperSearch) =>
        value.ToUpper(SerbianCulture).Contains(upperSearch, StringComparison.Ordinal);

    private static string StatusCode(VehicleOperationalStatusFilter filter) => filter switch
    {
        VehicleOperationalStatusFilter.Available => VehicleStatusCodes.Available,
        VehicleOperationalStatusFilter.InService => VehicleStatusCodes.InService,
        VehicleOperationalStatusFilter.OnTrip => VehicleStatusCodes.OnTrip,
        _ => throw new ArgumentOutOfRangeException(nameof(filter))
    };

    public async Task<VehicleDto> GetVehicleAsync(int id, CancellationToken cancellationToken = default)
    {
        var vehicle = await ExecuteWithBusyRetryAsync(
            "VehicleRead",
            retryCancellationToken => vehicleRepository.FindAsync(id, retryCancellationToken),
            cancellationToken);

        return vehicle is null ? throw VehicleNotFound() : ToDto(vehicle, Today());
    }

    public async Task<VehicleDto> CreateVehicleAsync(
        ClaimsPrincipal actor,
        CreateVehicleRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);
        var values = Normalize(
            request.Plate,
            request.Make,
            request.Model,
            request.StartingMileage,
            request.RegistrationExpiresOn,
            request.NextInspectionOn,
            request.ConsumptionNorm);

        var created = await ExecuteWithBusyRetryAsync(
            "VehicleCreateTransaction",
            retryCancellationToken => CreateOnceAsync(actorUserId, actorName, values, request.DriverId, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Vehicle {VehicleId} created with driver {DriverId} by user {ActorUserId}",
            created.Id,
            created.CurrentDriver?.Id,
            actorUserId);
        return created;
    }

    private async Task<VehicleDto> CreateOnceAsync(
        string actorUserId,
        string actorName,
        VehicleValues values,
        int? driverId,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry starts fresh.
        unitOfWork.DiscardFailedAttempt();
        var plateKey = VehiclePlate.Key(values.Plate);

        // Checks run in the order of docs/DESIGN.md, "Vehicle creation check order": the driver
        // exists (404), the plate is free, the driver is active, then the driver is on no other
        // vehicle (all 400).
        // Read without change tracking, so that the insert below writes only the new vehicle.
        Driver? driver = null;
        if (driverId is { } chosenDriverId)
        {
            driver = await driverRepository.FindAsync(chosenDriverId, cancellationToken)
                ?? throw new NotFoundException("DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        }

        // Checked before the transaction, like the username on user creation. Two creates that
        // pass these checks at the same moment are stopped by the unique indexes on the plate key
        // and on the current driver.
        var existing = await vehicleRepository.FindByPlateKeyAsync(plateKey, cancellationToken);
        if (existing is not null)
        {
            throw PlateTaken(existing.RegistrationPlate);
        }

        if (driver is not null)
        {
            ThrowIfDriverInactive(driver);

            var holder = await vehicleRepository.FindByCurrentDriverAsync(driver.Id, cancellationToken);
            if (holder is not null)
            {
                throw DriverAlreadyAssigned(holder.RegistrationPlate);
            }
        }

        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            if (driver is not null)
            {
                // Read again under the write lock: a deactivation committed after the check above
                // would otherwise put an inactive driver on the new vehicle, and no index stops that.
                var current = await driverRepository.FindAsync(driver.Id, cancellationToken)
                    ?? throw new InvalidOperationException("Drivers are never deleted, but the chosen driver is gone.");
                ThrowIfDriverInactive(current);
            }

            var available = await vehicleStatusRepository.FindByCodeAsync(VehicleStatusCodes.Available, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"The vehicle status {VehicleStatusCodes.Available} is missing; the production seed guarantees it.");

            var vehicle = new Vehicle
            {
                RegistrationPlate = values.Plate,
                Make = values.Make,
                Model = values.Model,
                StartingMileage = values.StartingMileage,
                RegistrationExpiresOn = values.RegistrationExpiresOn,
                NextInspectionOn = values.NextInspectionOn,
                ConsumptionNorm = values.ConsumptionNorm,
                StatusId = available.Id,
                Status = available,
                // Only the foreign key: the driver read above is not tracked.
                CurrentDriverId = driver?.Id,
                IsActive = true,
                Version = 1
            };

            // The vehicle is saved first, so that the audit entry can name its new identifier;
            // both saves commit together or not at all.
            vehicleRepository.Add(vehicle);
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.VehicleCreated,
                EntityType = AuditEntityTypes.Vehicle,
                EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = vehicle.RegistrationPlate,
                // Property names of the entity; dates serialize as yyyy-MM-dd and the norm as a number.
                Changes = JsonSerializer.Serialize(new
                {
                    RegistrationPlate = Created(vehicle.RegistrationPlate),
                    Make = Created(vehicle.Make),
                    Model = Created(vehicle.Model),
                    StartingMileage = Created(vehicle.StartingMileage),
                    RegistrationExpiresOn = Created(vehicle.RegistrationExpiresOn),
                    NextInspectionOn = Created(vehicle.NextInspectionOn),
                    ConsumptionNorm = Created(vehicle.ConsumptionNorm),
                    Status = Created(available.Code),
                    // The driver's name as it is now: a later rename does not change this entry.
                    CurrentDriver = Created(DriverReference(driver)),
                    IsActive = Created(vehicle.IsActive)
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit. The driver is
            // not tracked, so the reply takes it from the driver read above.
            var created = ToDto(vehicle, Today()) with
            {
                CurrentDriver = driver is null ? null : mapper.Map<VehicleCurrentDriverDto>(driver)
            };
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception)
            when (IsPlateKeyUniqueViolation(exception) || (driver is not null && IsCurrentDriverUniqueViolation(exception)))
        {
            // Another create committed the same plate or the same driver between the checks above
            // and this insert; nothing of this attempt was committed. SQLite reports only one of the
            // two indexes, so both are read again, the plate first, to keep the agreed check order.
            // The error names the plate as it was stored.
            unitOfWork.DiscardFailedAttempt();
            var plateHolder = await vehicleRepository.FindByPlateKeyAsync(plateKey, cancellationToken);
            if (plateHolder is not null)
            {
                throw PlateTaken(plateHolder.RegistrationPlate);
            }

            var driverHolder = driver is null
                ? null
                : await vehicleRepository.FindByCurrentDriverAsync(driver.Id, cancellationToken);
            throw driverHolder is not null
                ? DriverAlreadyAssigned(driverHolder.RegistrationPlate)
                : new InvalidOperationException(
                    "A unique index rejected the insert, but no vehicle holds the plate key or the driver.", exception);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<VehicleDto> UpdateVehicleAsync(
        ClaimsPrincipal actor,
        int id,
        UpdateVehicleRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);
        // Normalized the same way as on create, so an unchanged save is recognized whatever the
        // formatting of the request.
        var values = Normalize(
            request.Plate,
            request.Make,
            request.Model,
            request.StartingMileage,
            request.RegistrationExpiresOn,
            request.NextInspectionOn,
            request.ConsumptionNorm);
        var sentVersion = request.Version
            ?? throw new ArgumentException("The version was not validated before the service ran.", nameof(request));

        var (updated, changed) = await ExecuteWithBusyRetryAsync(
            "VehicleUpdateTransaction",
            retryCancellationToken => UpdateOnceAsync(actorUserId, actorName, id, sentVersion, values, retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation("Vehicle {VehicleId} updated by user {ActorUserId}", updated.Id, actorUserId);
        }

        return updated;
    }

    private async Task<(VehicleDto Vehicle, bool Changed)> UpdateOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        int sentVersion,
        VehicleValues values,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        var plateKey = VehiclePlate.Key(values.Plate);
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: vehicle exists, version, vehicle is active,
            // then the plate. The transaction holds the write lock, so nothing changes between these
            // reads and the save.
            var vehicle = await vehicleRepository.FindForUpdateAsync(id, cancellationToken) ?? throw VehicleNotFound();

            // The version the client sent is compared, never the one just loaded.
            if (vehicle.Version != sentVersion)
            {
                throw VersionConflict();
            }

            // Also before the unchanged-save check: an inactive vehicle returns its code even then.
            ThrowIfInactive(vehicle);

            // Checked explicitly, not through EF Core change tracking (docs/DESIGN.md, "Unchanged
            // save"). Make and model keep their letter case, so a case change is a change.
            var changes = new Dictionary<string, object>(StringComparer.Ordinal);
            AddChange(changes, nameof(Vehicle.RegistrationPlate), vehicle.RegistrationPlate, values.Plate);
            AddChange(changes, nameof(Vehicle.Make), vehicle.Make, values.Make);
            AddChange(changes, nameof(Vehicle.Model), vehicle.Model, values.Model);
            AddChange(changes, nameof(Vehicle.StartingMileage), vehicle.StartingMileage, values.StartingMileage);
            AddChange(changes, nameof(Vehicle.RegistrationExpiresOn), vehicle.RegistrationExpiresOn, values.RegistrationExpiresOn);
            AddChange(changes, nameof(Vehicle.NextInspectionOn), vehicle.NextInspectionOn, values.NextInspectionOn);
            AddChange(changes, nameof(Vehicle.ConsumptionNorm), vehicle.ConsumptionNorm, values.ConsumptionNorm);

            if (changes.Count == 0)
            {
                // The same values with a current version: nothing is written and nothing audited.
                var unchanged = ToDto(vehicle, Today());
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            // The vehicle's own plate never conflicts with itself, also when typed in another format.
            var plateHolder = await vehicleRepository.FindByPlateKeyAsync(plateKey, cancellationToken);
            if (plateHolder is not null && plateHolder.Id != vehicle.Id)
            {
                throw PlateTaken(plateHolder.RegistrationPlate);
            }

            // The status and the driver are never changed by an edit.
            vehicle.RegistrationPlate = values.Plate;
            vehicle.Make = values.Make;
            vehicle.Model = values.Model;
            vehicle.StartingMileage = values.StartingMileage;
            vehicle.RegistrationExpiresOn = values.RegistrationExpiresOn;
            vehicle.NextInspectionOn = values.NextInspectionOn;
            vehicle.ConsumptionNorm = values.ConsumptionNorm;
            vehicle.Version++;

            // The vehicle is saved before the audit entry is added, so the order of the writes is
            // fixed (one save may order them either way); both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.VehicleUpdated,
                EntityType = AuditEntityTypes.Vehicle,
                EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                // The plate after the change; an old plate stays in Changes.
                EntityKey = vehicle.RegistrationPlate,
                Changes = JsonSerializer.Serialize(changes)
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var updated = ToDto(vehicle, Today());
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, true);
        }
        catch (DbUpdateException exception) when (IsPlateKeyUniqueViolation(exception))
        {
            // The check above runs under the write lock, so this guards only against a plate
            // written past it; nothing of this attempt was committed.
            unitOfWork.DiscardFailedAttempt();
            var holder = await vehicleRepository.FindByPlateKeyAsync(plateKey, cancellationToken)
                ?? throw new InvalidOperationException(
                    "The plate key index rejected the update, but no vehicle holds the key.", exception);
            throw PlateTaken(holder.RegistrationPlate);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<VehicleDto> ChangeVehicleStatusAsync(
        ClaimsPrincipal actor,
        int id,
        ChangeVehicleStatusRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);
        // Normalized to the upper-case code first, so choosing the current status in another
        // letter case is recognized as no change.
        if (!VehicleStatusCodes.TryGetCode(request.Status, out var newCode))
        {
            throw new ArgumentException("The status was not validated before the service ran.", nameof(request));
        }

        var sentVersion = request.Version
            ?? throw new ArgumentException("The version was not validated before the service ran.", nameof(request));

        var (updated, changed) = await ExecuteWithBusyRetryAsync(
            "VehicleStatusChangeTransaction",
            retryCancellationToken => ChangeStatusOnceAsync(actorUserId, actorName, id, sentVersion, newCode, retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation(
                "Vehicle {VehicleId} status changed to {Status} by user {ActorUserId}",
                updated.Id,
                updated.Status,
                actorUserId);
        }

        return updated;
    }

    private async Task<(VehicleDto Vehicle, bool Changed)> ChangeStatusOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        int sentVersion,
        string newCode,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: vehicle exists, version, then vehicle is active.
            var vehicle = await vehicleRepository.FindForUpdateAsync(id, cancellationToken) ?? throw VehicleNotFound();

            // The version the client sent is compared, never the one just loaded.
            if (vehicle.Version != sentVersion)
            {
                throw VersionConflict();
            }

            // Also before the no-op check: choosing the current status of an inactive vehicle is refused.
            ThrowIfInactive(vehicle);

            var oldCode = vehicle.Status.Code;
            if (string.Equals(oldCode, newCode, StringComparison.Ordinal))
            {
                // The current status with a current version: nothing is written and nothing audited.
                var unchanged = ToDto(vehicle, Today());
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            var status = await vehicleStatusRepository.FindByCodeAsync(newCode, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"The vehicle status {newCode} is missing; the production seed guarantees it.");

            vehicle.StatusId = status.Id;
            vehicle.Status = status;
            vehicle.Version++;

            // The vehicle is saved before the audit entry is added, so the order of the writes is
            // fixed; both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.VehicleStatusChanged,
                EntityType = AuditEntityTypes.Vehicle,
                EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = vehicle.RegistrationPlate,
                // Codes, not labels (docs/DESIGN.md, "Vehicle and driver audit entries").
                Changes = JsonSerializer.Serialize(new { Status = new { Old = oldCode, New = newCode } })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var updated = ToDto(vehicle, Today());
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, true);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<VehicleDto> AssignDriverAsync(
        ClaimsPrincipal actor,
        int id,
        AssignVehicleDriverRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);
        var sentVersion = request.Version
            ?? throw new ArgumentException("The version was not validated before the service ran.", nameof(request));

        var (updated, changed) = await ExecuteWithBusyRetryAsync(
            "VehicleDriverAssignmentTransaction",
            retryCancellationToken => AssignDriverOnceAsync(
                actorUserId,
                actorName,
                id,
                sentVersion,
                request.DriverId,
                retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation(
                "Vehicle {VehicleId} driver changed to {DriverId} by user {ActorUserId}",
                updated.Id,
                updated.CurrentDriver?.Id,
                actorUserId);
        }

        return updated;
    }

    private async Task<(VehicleDto Vehicle, bool Changed)> AssignDriverOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        int sentVersion,
        int? newDriverId,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: vehicle exists, version, vehicle is active,
            // driver exists, driver is active, then the driver is not on another vehicle. The transaction holds the
            // write lock, so nothing changes between these reads and the save.
            var vehicle = await vehicleRepository.FindForUpdateAsync(id, cancellationToken) ?? throw VehicleNotFound();

            // The version the client sent is compared, never the one just loaded.
            if (vehicle.Version != sentVersion)
            {
                throw VersionConflict();
            }

            // Before the driver checks and the no-op check (docs/DESIGN.md, "Vehicle and driver audit entries").
            ThrowIfInactive(vehicle);

            Driver? newDriver = null;
            if (newDriverId is { } driverId)
            {
                // Read without change tracking: a tracked driver would bring its tracked vehicle along,
                // and EF Core would then take the driver off that vehicle on its own, moving the driver.
                newDriver = await driverRepository.FindAsync(driverId, cancellationToken)
                    ?? throw new NotFoundException("DRIVER_NOT_FOUND", "Vozač nije pronađen.");

                ThrowIfDriverInactive(newDriver);

                // The driver's own vehicle is never "another vehicle": choosing the current driver is a no-op.
                var holder = await vehicleRepository.FindByCurrentDriverAsync(driverId, cancellationToken);
                if (holder is not null && holder.Id != vehicle.Id)
                {
                    throw DriverAlreadyAssigned(holder.RegistrationPlate);
                }
            }

            // Checked explicitly, not through EF Core change tracking (docs/DESIGN.md, "Dodeli vozača").
            if (vehicle.CurrentDriverId == newDriverId)
            {
                // The current driver (or none) with a current version: nothing is written or audited.
                var unchanged = ToDto(vehicle, Today());
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            // The names as they are now: a later rename does not change this entry.
            var oldDriver = DriverReference(vehicle.CurrentDriver);
            // Only the foreign key changes, so this save writes the edited vehicle's row and nothing else.
            vehicle.CurrentDriverId = newDriver?.Id;
            vehicle.Version++;

            // The vehicle is saved before the audit entry is added, so the order of the writes is
            // fixed; both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.VehicleDriverChanged,
                EntityType = AuditEntityTypes.Vehicle,
                EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = vehicle.RegistrationPlate,
                Changes = JsonSerializer.Serialize(new
                {
                    CurrentDriver = new { Old = oldDriver, New = DriverReference(newDriver) }
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit. The new driver
            // is not tracked, so the reply takes it from the driver read above.
            var updated = ToDto(vehicle, Today()) with
            {
                CurrentDriver = newDriver is null ? null : mapper.Map<VehicleCurrentDriverDto>(newDriver)
            };
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, true);
        }
        catch (DbUpdateException exception) when (newDriverId is { } driverId && IsCurrentDriverUniqueViolation(exception))
        {
            // The unique index caught a driver who reached another vehicle past the check above;
            // nothing of this attempt was committed, and the error names that vehicle's plate.
            unitOfWork.DiscardFailedAttempt();
            var holder = await vehicleRepository.FindByCurrentDriverAsync(driverId, cancellationToken)
                ?? throw new InvalidOperationException(
                    "The current-driver index rejected the assignment, but no vehicle holds the driver.", exception);
            throw DriverAlreadyAssigned(holder.RegistrationPlate);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<VehicleDto> DeactivateVehicleAsync(
        ClaimsPrincipal actor,
        int id,
        DeactivateVehicleRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);
        var reason = UserFieldNormalization.NormalizeWhitespace(request.Reason)
            ?? throw new ArgumentException("The reason was not validated before the service ran.", nameof(request));

        var (deactivated, removedDriverId) = await ExecuteWithBusyRetryAsync(
            "VehicleDeactivationTransaction",
            retryCancellationToken => DeactivateOnceAsync(actorUserId, actorName, id, reason, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Vehicle {VehicleId} deactivated with driver {RemovedDriverId} removed by administrator {ActorUserId}",
            deactivated.Id,
            removedDriverId,
            actorUserId);
        return deactivated;
    }

    private async Task<(VehicleDto Vehicle, int? RemovedDriverId)> DeactivateOnceAsync(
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
            // Checks run in the order of docs/DESIGN.md: vehicle exists, then it is still active.
            // There is no version. The transaction holds the write lock, so of two deactivations at
            // the same moment the second reads the first one's result.
            var vehicle = await vehicleRepository.FindForUpdateAsync(id, cancellationToken) ?? throw VehicleNotFound();

            if (!vehicle.IsActive)
            {
                throw new BadRequestException("VEHICLE_ALREADY_INACTIVE", "Vozilo je već neaktivno.");
            }

            // The administrator's full name as it is now (docs/DESIGN.md, "Lifecycle, audit, and
            // concurrent changes"). The policy has checked the role on claims rebuilt for this
            // request, as for the other vehicle writes; an account that cannot be read is no session.
            var administrator = await userManager.FindByIdAsync(actorUserId) ?? throw new UnauthorizedException();
            var administratorName = $"{administrator.FirstName} {administrator.LastName}";

            // The names as they are now: a later rename does not change this entry.
            var removedDriver = vehicle.CurrentDriver;
            var removedDriverReference = DriverReference(removedDriver);

            vehicle.IsActive = false;
            vehicle.DeactivationReason = reason;
            vehicle.DeactivatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            vehicle.DeactivatedByUserId = actorUserId;
            vehicle.DeactivatedByName = administratorName;
            // The assignment is stored on the vehicle, so only the vehicle's row changes; the driver
            // stays active. The operational status is not changed.
            vehicle.CurrentDriver = null;
            vehicle.CurrentDriverId = null;
            vehicle.Version++;

            // The vehicle is saved before the audit entry is added, so the order of the writes is
            // fixed; both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            var changes = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [nameof(Vehicle.IsActive)] = new { Old = true, New = false },
                [nameof(Vehicle.DeactivationReason)] = new { Old = (string?)null, New = reason }
            };
            if (removedDriver is not null)
            {
                changes[nameof(Vehicle.CurrentDriver)] = new { Old = removedDriverReference, New = (object?)null };
            }

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = vehicle.DeactivatedAtUtc.Value,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.VehicleDeactivated,
                EntityType = AuditEntityTypes.Vehicle,
                EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = vehicle.RegistrationPlate,
                Changes = JsonSerializer.Serialize(changes)
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var deactivated = ToDto(vehicle, Today());
            await unitOfWork.CommitAsync(cancellationToken);
            return (deactivated, removedDriver?.Id);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<VehicleDto> ReactivateVehicleAsync(
        ClaimsPrincipal actor,
        int id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var (actorUserId, actorName) = ReadActor(actor);

        var reactivated = await ExecuteWithBusyRetryAsync(
            "VehicleReactivationTransaction",
            retryCancellationToken => ReactivateOnceAsync(actorUserId, actorName, id, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Vehicle {VehicleId} reactivated by administrator {ActorUserId}",
            reactivated.Id,
            actorUserId);
        return reactivated;
    }

    private async Task<VehicleDto> ReactivateOnceAsync(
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
            // Checks run in the order of docs/DESIGN.md: vehicle exists, then it is still inactive.
            // There is no version. The transaction holds the write lock, so of two reactivations at
            // the same moment the second reads the first one's result.
            var vehicle = await vehicleRepository.FindForUpdateAsync(id, cancellationToken) ?? throw VehicleNotFound();

            if (vehicle.IsActive)
            {
                throw new BadRequestException("VEHICLE_ALREADY_ACTIVE", "Vozilo je već aktivno.");
            }

            var oldReason = vehicle.DeactivationReason;
            var oldCode = vehicle.Status.Code;

            // A reactivated vehicle is AVAILABLE and stays without a driver: the earlier status and
            // driver are never restored (docs/DESIGN.md, "Lifecycle, audit, and concurrent changes").
            if (!string.Equals(oldCode, VehicleStatusCodes.Available, StringComparison.Ordinal))
            {
                var available = await vehicleStatusRepository.FindByCodeAsync(VehicleStatusCodes.Available, cancellationToken)
                    ?? throw new InvalidOperationException(
                        $"The vehicle status {VehicleStatusCodes.Available} is missing; the production seed guarantees it.");
                vehicle.StatusId = available.Id;
                vehicle.Status = available;
            }

            vehicle.IsActive = true;
            vehicle.DeactivationReason = null;
            vehicle.DeactivatedAtUtc = null;
            vehicle.DeactivatedByUserId = null;
            vehicle.DeactivatedByName = null;
            vehicle.Version++;

            // The vehicle is saved before the audit entry is added, so the order of the writes is
            // fixed; both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            var changes = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [nameof(Vehicle.IsActive)] = new { Old = false, New = true },
                [nameof(Vehicle.DeactivationReason)] = new { Old = oldReason, New = (string?)null }
            };
            // Codes, not labels (docs/DESIGN.md, "Vehicle and driver audit entries").
            AddChange(changes, nameof(Vehicle.Status), oldCode, VehicleStatusCodes.Available);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.VehicleReactivated,
                EntityType = AuditEntityTypes.Vehicle,
                EntityId = vehicle.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = vehicle.RegistrationPlate,
                Changes = JsonSerializer.Serialize(changes)
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var reactivated = ToDto(vehicle, Today());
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
    /// The audit form of a driver reference: <c>{ "Id": 7, "Name": "Petrović Marko" }</c>, or null
    /// for no driver (docs/DESIGN.md, "Vehicle and driver audit entries").
    /// </summary>
    private static object? DriverReference(Driver? driver) =>
        driver is null ? null : new { driver.Id, Name = $"{driver.LastName} {driver.FirstName}" };

    /// <summary>
    /// The request attributes have already validated the format; the values are normalized here so
    /// that what is stored never depends on how the client formatted them. Only the plate is
    /// uppercased; make and model keep their letter case. 32.50 and 32.5 are the same norm; the
    /// stored, returned, and audited form is 32.5.
    /// </summary>
    private static VehicleValues Normalize(
        string plate,
        string make,
        string model,
        int? startingMileage,
        DateOnly? registrationExpiresOn,
        DateOnly? nextInspectionOn,
        decimal? consumptionNorm) =>
        new(
            VehiclePlate.Normalize(plate)
                ?? throw new ArgumentException("The plate was not validated before the service ran.", nameof(plate)),
            UserFieldNormalization.NormalizeWhitespace(make)
                ?? throw new ArgumentException("The make was not validated before the service ran.", nameof(make)),
            UserFieldNormalization.NormalizeWhitespace(model)
                ?? throw new ArgumentException("The model was not validated before the service ran.", nameof(model)),
            startingMileage
                ?? throw new ArgumentException("The starting mileage was not validated before the service ran.", nameof(startingMileage)),
            registrationExpiresOn,
            nextInspectionOn,
            consumptionNorm is { } norm ? decimal.Round(norm, 1) : null);

    private static void AddChange<T>(Dictionary<string, object> changes, string field, T old, T @new)
    {
        if (!EqualityComparer<T>.Default.Equals(old, @new))
        {
            changes[field] = new { Old = old, New = @new };
        }
    }

    /// <summary>The server's local calendar date: "today" for the expiry warnings.</summary>
    private DateOnly Today() => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    private VehicleDto ToDto(Vehicle vehicle, DateOnly today) =>
        mapper.Map<VehicleDto>(vehicle) with
        {
            RegistrationExpiryWarning = ExpiryWarnings.For(vehicle.RegistrationExpiresOn, today),
            NextInspectionWarning = ExpiryWarnings.For(vehicle.NextInspectionOn, today)
        };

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

    private static object Created<T>(T value) => new { Old = (object?)null, New = value };

    private static bool IsPlateKeyUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteException
        && sqliteException.Message.Contains("Vehicles.RegistrationPlateKey", StringComparison.Ordinal);

    private static bool IsCurrentDriverUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteException
        && sqliteException.Message.Contains("Vehicles.CurrentDriverId", StringComparison.Ordinal);

    private static BadRequestException DriverAlreadyAssigned(string plate) =>
        new("DRIVER_ALREADY_ASSIGNED", $"Vozač je već dodeljen vozilu {plate}.");

    private static BadRequestException PlateTaken(string existingPlate) =>
        new("VEHICLE_PLATE_TAKEN", $"Vozilo sa registarskom oznakom {existingPlate} već postoji.");

    private static ConflictException VersionConflict() =>
        new("VEHICLE_VERSION_CONFLICT", "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.");

    /// <summary>An inactive vehicle is read-only until it is reactivated (docs/DESIGN.md, "Vehicle and driver error codes").</summary>
    private static void ThrowIfInactive(Vehicle vehicle)
    {
        if (!vehicle.IsActive)
        {
            throw new BadRequestException(
                "VEHICLE_INACTIVE",
                "Neaktivno vozilo se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.");
        }
    }

    /// <summary>An inactive driver cannot be chosen for a vehicle (docs/DESIGN.md, "Vehicle and driver error codes").</summary>
    private static void ThrowIfDriverInactive(Driver driver)
    {
        if (!driver.IsActive)
        {
            throw new BadRequestException("DRIVER_INACTIVE", "Neaktivan vozač se ne može dodeliti vozilu.");
        }
    }

    private static NotFoundException VehicleNotFound() => new("VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");

    /// <summary>The editable fields of a vehicle after normalization.</summary>
    private sealed record VehicleValues(
        string Plate,
        string Make,
        string Model,
        int StartingMileage,
        DateOnly? RegistrationExpiresOn,
        DateOnly? NextInspectionOn,
        decimal? ConsumptionNorm);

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
