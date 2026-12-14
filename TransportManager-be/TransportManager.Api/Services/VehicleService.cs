using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Vehicles;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class VehicleService(
    IVehicleRepository vehicleRepository,
    IVehicleStatusRepository vehicleStatusRepository,
    IAuditEntryRepository auditEntryRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    TimeProvider timeProvider,
    ILogger<VehicleService> logger)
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

        // The request attributes have already validated the format; the values are normalized
        // here so that what is stored never depends on how the client formatted them. 32.50 and
        // 32.5 are the same norm; the stored, returned, and audited form is 32.5.
        var values = new NewVehicleValues(
            VehiclePlate.Normalize(request.Plate)
                ?? throw new ArgumentException("The plate was not validated before the service ran.", nameof(request)),
            UserFieldNormalization.NormalizeWhitespace(request.Make)
                ?? throw new ArgumentException("The make was not validated before the service ran.", nameof(request)),
            UserFieldNormalization.NormalizeWhitespace(request.Model)
                ?? throw new ArgumentException("The model was not validated before the service ran.", nameof(request)),
            request.StartingMileage
                ?? throw new ArgumentException("The starting mileage was not validated before the service ran.", nameof(request)),
            request.RegistrationExpiresOn,
            request.NextInspectionOn,
            request.ConsumptionNorm is { } norm ? decimal.Round(norm, 1) : null);

        var created = await ExecuteWithBusyRetryAsync(
            "VehicleCreateTransaction",
            retryCancellationToken => CreateOnceAsync(actorUserId, actorName, values, retryCancellationToken),
            cancellationToken);

        logger.LogInformation("Vehicle {VehicleId} created by user {ActorUserId}", created.Id, actorUserId);
        return created;
    }

    private async Task<VehicleDto> CreateOnceAsync(
        string actorUserId,
        string actorName,
        NewVehicleValues values,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry starts fresh.
        unitOfWork.DiscardFailedAttempt();
        var plateKey = VehiclePlate.Key(values.Plate);

        // Checked before the transaction, like the username on user creation. Two creates that
        // pass this check at the same moment are stopped by the unique index on the plate key.
        var existing = await vehicleRepository.FindByPlateKeyAsync(plateKey, cancellationToken);
        if (existing is not null)
        {
            throw PlateTaken(existing.RegistrationPlate);
        }

        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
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
                    // A new vehicle has no driver until Slice 09 lets one be chosen on creation.
                    CurrentDriver = Created<object?>(null),
                    IsActive = Created(vehicle.IsActive)
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var created = ToDto(vehicle, Today());
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception) when (IsPlateKeyUniqueViolation(exception))
        {
            // Another create committed the same plate between the check above and this insert.
            // Nothing of this attempt was committed; the error names the plate as it was stored.
            unitOfWork.DiscardFailedAttempt();
            var winner = await vehicleRepository.FindByPlateKeyAsync(plateKey, cancellationToken)
                ?? throw new InvalidOperationException(
                    "The plate key index rejected the insert, but no vehicle holds the key.", exception);
            throw PlateTaken(winner.RegistrationPlate);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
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

    private static BadRequestException PlateTaken(string existingPlate) =>
        new("VEHICLE_PLATE_TAKEN", $"Vozilo sa registarskom oznakom {existingPlate} već postoji.");

    private static NotFoundException VehicleNotFound() => new("VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");

    /// <summary>The fields of a new vehicle after normalization.</summary>
    private sealed record NewVehicleValues(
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
