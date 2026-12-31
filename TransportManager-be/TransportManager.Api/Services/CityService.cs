using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Cities;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class CityService(
    ICityRepository cityRepository,
    ICountryRepository countryRepository,
    IAuditEntryRepository auditEntryRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    TimeProvider timeProvider,
    ILogger<CityService> logger)
    : ICityService
{
    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<CityListDto> GetCitiesAsync(int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var cities = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "CityListRead",
            cityRepository.ListAllAsync,
            cancellationToken);

        // The identifier decides between equal names, so cities keep their order across pages.
        var matching = cities
            .Where(city => city.IsActive)
            .OrderBy(city => city.Name, SerbianComparer)
            .ThenBy(city => city.Id)
            .ToList();

        var (pageCities, totalPages) = ListPaging.TakePage(matching, page);
        var items = mapper.Map<List<CityDto>>(pageCities);
        return new CityListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

    public async Task<CityDto> GetCityAsync(int id, CancellationToken cancellationToken = default)
    {
        var city = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "CityRead",
            retryCancellationToken => cityRepository.FindAsync(id, retryCancellationToken),
            cancellationToken);

        return city is null
            ? throw new NotFoundException("CITY_NOT_FOUND", "Grad nije pronađen.")
            : mapper.Map<CityDto>(city);
    }

    public async Task<CityDto> CreateCityAsync(
        ClaimsPrincipal actor,
        CreateCityRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);

        // The request attributes have already validated the format; the values are normalized here so
        // that what is stored never depends on how the client formatted them. The name is stored with
        // each accented letter as one character (docs/DESIGN.md, "Letters in one form").
        var name = UnicodeText.Compose(UserFieldNormalization.NormalizeWhitespace(request.Name)
            ?? throw new ArgumentException("The name was not validated before the service ran.", nameof(request)));
        var postalCode = UserFieldNormalization.TrimToNull(request.PostalCode)
            ?? throw new ArgumentException("The postal code was not validated before the service ran.", nameof(request));
        var countryId = request.CountryId
            ?? throw new ArgumentException("The country was not validated before the service ran.", nameof(request));

        var created = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "CityCreateTransaction",
            retryCancellationToken => CreateOnceAsync(
                actorUserId, actorName, name, postalCode, countryId, retryCancellationToken),
            cancellationToken);

        logger.LogInformation("City {CityId} created by user {ActorUserId}", created.Id, actorUserId);
        return created;
    }

    private async Task<CityDto> CreateOnceAsync(
        string actorUserId,
        string actorName,
        string name,
        string postalCode,
        int countryId,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();

        var country = await countryRepository.FindForReferenceAsync(countryId, cancellationToken)
            ?? throw new NotFoundException("COUNTRY_NOT_FOUND", "Država nije pronađena.");

        // A new entity for every attempt: a failed one may have given it an identifier.
        var city = new City
        {
            Name = name,
            PostalCode = postalCode,
            CountryId = country.Id,
            Country = country,
            IsActive = true,
            Version = 1
        };

        // Checked before the transaction, like the client's name. Two creates that pass this check at
        // the same moment are stopped by the unique index.
        await ThrowIfTakenAsync(city, cancellationToken);

        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // The city is saved first, so that the audit entry can name its new identifier; both
            // saves commit together or not at all.
            cityRepository.Add(city);
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.CityCreated,
                EntityType = AuditEntityTypes.City,
                EntityId = city.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = Describe(city),
                Changes = JsonSerializer.Serialize(new
                {
                    Name = Created(city.Name),
                    PostalCode = Created(city.PostalCode),
                    Country = Created(new { country.Id, country.Name }),
                    IsActive = Created(city.IsActive)
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var created = mapper.Map<CityDto>(city);
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception) when (IsCityUniqueViolation(exception))
        {
            // Another create committed the same city between the check above and this insert; nothing
            // of this attempt was committed.
            unitOfWork.DiscardFailedAttempt();
            await ThrowIfTakenAsync(city, cancellationToken);
            throw new InvalidOperationException(
                "The unique index rejected the insert, but no city holds the country, postal code, and name.", exception);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    /// <summary>The message shows the existing city's data as it was stored.</summary>
    private async Task ThrowIfTakenAsync(City city, CancellationToken cancellationToken)
    {
        var holder = await cityRepository.FindByKeysAsync(
            city.CountryId, city.PostalCodeKey, city.NameKey, cancellationToken);
        if (holder is not null)
        {
            throw new BadRequestException("CITY_TAKEN", $"Grad {Describe(holder)} već postoji.");
        }
    }

    /// <summary>The city as users tell it apart from others, for example <c>Bor (19210, Srbija)</c>.</summary>
    private static string Describe(City city) => $"{city.Name} ({city.PostalCode}, {city.Country.Name})";

    // SQLite names the columns of the violated index: Cities.CountryId, Cities.PostalCodeKey, Cities.NameKey.
    private static bool IsCityUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteException
        && sqliteException.Message.Contains("Cities.NameKey", StringComparison.Ordinal);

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
}
