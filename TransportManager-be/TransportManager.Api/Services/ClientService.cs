using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Clients;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class ClientService(
    IClientRepository clientRepository,
    IAuditEntryRepository auditEntryRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    TimeProvider timeProvider,
    ILogger<ClientService> logger)
    : IClientService
{
    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<ClientListDto> GetClientsAsync(ClientListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = query.Page;
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var clients = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "ClientListRead",
            clientRepository.ListAllAsync,
            cancellationToken);

        // Names and cities are stored with each accented letter as one character, so the search text
        // is converted the same way (docs/DESIGN.md, "Letters in one form").
        var search = ListSearch.Prepare(query.Search is null ? null : UnicodeText.Compose(query.Search));
        var matching = Sort(
                clients
                    .Where(client => query.Status switch
                    {
                        ClientStatusFilter.Active => client.IsActive,
                        ClientStatusFilter.Inactive => !client.IsActive,
                        _ => true
                    })
                    .Where(client => search is null || MatchesSearch(client, search)),
                query.Sort)
            .ToList();

        var (pageClients, totalPages) = ListPaging.TakePage(matching, page);
        var items = mapper.Map<List<ClientDto>>(pageClients);
        return new ClientListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

    /// <summary>
    /// Ascending in the chosen order, then by name and identifier, so clients with an equal sort
    /// value keep their order across pages.
    /// </summary>
    private static IOrderedEnumerable<Client> Sort(IEnumerable<Client> clients, ClientSort sort)
    {
        var ordered = sort switch
        {
            ClientSort.City => clients
                .OrderBy(client => client.City, SerbianComparer)
                .ThenBy(client => client.Name, SerbianComparer),
            _ => clients.OrderBy(client => client.Name, SerbianComparer)
        };
        return ordered.ThenBy(client => client.Id);
    }

    private static bool MatchesSearch(Client client, string upperSearch) =>
        ListSearch.Contains(client.Name, upperSearch)
        || ListSearch.Contains(client.City, upperSearch)
        || ListSearch.Contains(client.TaxNumber, upperSearch);

    public async Task<ClientDto> GetClientAsync(int id, CancellationToken cancellationToken = default)
    {
        var client = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "ClientRead",
            retryCancellationToken => clientRepository.FindAsync(id, retryCancellationToken),
            cancellationToken);

        return client is null ? throw ClientNotFound() : mapper.Map<ClientDto>(client);
    }

    public async Task<ClientDto> CreateClientAsync(
        ClaimsPrincipal actor,
        CreateClientRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);

        var values = Normalize(request.Name, request.TaxNumber, request.City);

        var created = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "ClientCreateTransaction",
            // A new entity for every attempt: a failed one may have given it an identifier.
            retryCancellationToken => CreateOnceAsync(
                actorUserId,
                actorName,
                new Client
                {
                    Name = values.Name,
                    TaxNumber = values.TaxNumber,
                    City = values.City,
                    IsActive = true,
                    Version = 1
                },
                retryCancellationToken),
            cancellationToken);

        logger.LogInformation("Client {ClientId} created by user {ActorUserId}", created.Id, actorUserId);
        return created;
    }

    private async Task<ClientDto> CreateOnceAsync(
        string actorUserId,
        string actorName,
        Client client,
        CancellationToken cancellationToken)
    {
        // Checked before the transaction, like the plate on vehicle creation. Two creates that pass
        // this check at the same moment are stopped by the unique indexes.
        await ThrowIfTakenAsync(client.TaxNumberKey, client.NameKey, editedClientId: null, cancellationToken);

        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // The client is saved first, so that the audit entry can name its new identifier;
            // both saves commit together or not at all.
            clientRepository.Add(client);
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.ClientCreated,
                EntityType = AuditEntityTypes.Client,
                EntityId = client.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = client.Name,
                Changes = JsonSerializer.Serialize(new
                {
                    Name = Created(client.Name),
                    TaxNumber = Created(client.TaxNumber),
                    City = Created(client.City),
                    IsActive = Created(client.IsActive)
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var created = mapper.Map<ClientDto>(client);
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception) when (IsComparisonKeyUniqueViolation(exception))
        {
            // Another create committed the same name or tax number between the check above and this
            // insert; nothing of this attempt was committed. SQLite reports only one of the two
            // indexes, so both are read again, to keep the agreed check order.
            unitOfWork.DiscardFailedAttempt();
            await ThrowIfTakenAsync(client.TaxNumberKey, client.NameKey, editedClientId: null, cancellationToken);
            throw new InvalidOperationException(
                "A unique index rejected the insert, but no client holds the name or the tax number.", exception);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<ClientDto> UpdateClientAsync(
        ClaimsPrincipal actor,
        int id,
        UpdateClientRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);

        // Normalized the same way as on create, so an unchanged save is recognized whatever the
        // formatting of the request.
        var values = Normalize(request.Name, request.TaxNumber, request.City);
        var sentVersion = request.Version
            ?? throw new ArgumentException("The version was not validated before the service ran.", nameof(request));

        var (updated, changed) = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "ClientUpdateTransaction",
            retryCancellationToken => UpdateOnceAsync(actorUserId, actorName, id, sentVersion, values, retryCancellationToken),
            cancellationToken);

        if (changed)
        {
            logger.LogInformation("Client {ClientId} updated by user {ActorUserId}", updated.Id, actorUserId);
        }

        return updated;
    }

    private async Task<(ClientDto Client, bool Changed)> UpdateOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        int sentVersion,
        ClientValues values,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        var taxNumberKey = ComparisonKey.ForTaxNumber(values.TaxNumber);
        var nameKey = ComparisonKey.ForName(values.Name);
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: client exists, version, client is active, then
            // the tax number and the name. The transaction holds the write lock, so nothing changes
            // between these reads and the save.
            var client = await clientRepository.FindForUpdateAsync(id, cancellationToken) ?? throw ClientNotFound();

            // The version the client sent is compared, never the one just loaded.
            if (client.Version != sentVersion)
            {
                throw new ConflictException(
                    "CLIENT_VERSION_CONFLICT",
                    "Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.");
            }

            // Before the unchanged-save check: an inactive client is read-only until reactivated.
            if (!client.IsActive)
            {
                throw new BadRequestException(
                    "CLIENT_INACTIVE",
                    "Neaktivan klijent se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.");
            }

            // Checked explicitly, not through EF Core change tracking (docs/DESIGN.md, "Unchanged
            // save"). The stored text is compared, so a change of letter case only is a change.
            var changes = new Dictionary<string, object>(StringComparer.Ordinal);
            AddChange(changes, nameof(Client.Name), client.Name, values.Name);
            AddChange(changes, nameof(Client.TaxNumber), client.TaxNumber, values.TaxNumber);
            AddChange(changes, nameof(Client.City), client.City, values.City);

            if (changes.Count == 0)
            {
                // The same values with a current version: nothing is written and nothing audited.
                var unchanged = mapper.Map<ClientDto>(client);
                await unitOfWork.CommitAsync(cancellationToken);
                return (unchanged, false);
            }

            await ThrowIfTakenAsync(taxNumberKey, nameKey, client.Id, cancellationToken);

            client.Name = values.Name;
            client.TaxNumber = values.TaxNumber;
            client.City = values.City;
            client.Version++;

            // The client is saved before the audit entry is added, so the order of the writes is
            // fixed (one save may order them either way); both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.ClientUpdated,
                EntityType = AuditEntityTypes.Client,
                EntityId = client.Id.ToString(CultureInfo.InvariantCulture),
                // The name after the change; an old name stays in Changes.
                EntityKey = client.Name,
                Changes = JsonSerializer.Serialize(changes)
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var updated = mapper.Map<ClientDto>(client);
            await unitOfWork.CommitAsync(cancellationToken);
            return (updated, true);
        }
        catch (DbUpdateException exception) when (IsComparisonKeyUniqueViolation(exception))
        {
            // The check above runs under the write lock, so this guards only against a name or tax
            // number written past it; nothing of this attempt was committed.
            unitOfWork.DiscardFailedAttempt();
            await ThrowIfTakenAsync(taxNumberKey, nameKey, id, cancellationToken);
            throw new InvalidOperationException(
                "A unique index rejected the update, but no other client holds the name or the tax number.", exception);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    public async Task<ClientDto> DeactivateClientAsync(
        ClaimsPrincipal actor,
        int id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var (actorUserId, actorName) = ReadActor(actor);

        var deactivated = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "ClientDeactivationTransaction",
            retryCancellationToken => ChangeIsActiveOnceAsync(
                actorUserId, actorName, id, isActive: false, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Client {ClientId} deactivated by administrator {ActorUserId}", deactivated.Id, actorUserId);
        return deactivated;
    }

    public async Task<ClientDto> ReactivateClientAsync(
        ClaimsPrincipal actor,
        int id,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var (actorUserId, actorName) = ReadActor(actor);

        var reactivated = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "ClientReactivationTransaction",
            retryCancellationToken => ChangeIsActiveOnceAsync(
                actorUserId, actorName, id, isActive: true, retryCancellationToken),
            cancellationToken);

        logger.LogInformation(
            "Client {ClientId} reactivated by administrator {ActorUserId}", reactivated.Id, actorUserId);
        return reactivated;
    }

    /// <summary>Deactivates or reactivates the client; the two differ only in the state, the code, and the audit entry.</summary>
    private async Task<ClientDto> ChangeIsActiveOnceAsync(
        string actorUserId,
        string actorName,
        int id,
        bool isActive,
        CancellationToken cancellationToken)
    {
        // No transaction is open yet, so this only clears the change tracker: a retry reads fresh.
        unitOfWork.DiscardFailedAttempt();
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // Checks run in the order of docs/DESIGN.md: client exists, then its state still allows
            // the change. There is no version. The transaction holds the write lock, so of two
            // requests at the same moment the second reads the first one's result.
            var client = await clientRepository.FindForUpdateAsync(id, cancellationToken) ?? throw ClientNotFound();

            if (client.IsActive == isActive)
            {
                throw isActive
                    ? new BadRequestException("CLIENT_ALREADY_ACTIVE", "Klijent je već aktivan.")
                    : new BadRequestException("CLIENT_ALREADY_INACTIVE", "Klijent je već neaktivan.");
            }

            client.IsActive = isActive;
            client.Version++;

            // The client is saved before the audit entry is added, so the order of the writes is
            // fixed; both commit together or not at all.
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = isActive ? AuditOperations.ClientReactivated : AuditOperations.ClientDeactivated,
                EntityType = AuditEntityTypes.Client,
                EntityId = client.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = client.Name,
                Changes = JsonSerializer.Serialize(new { IsActive = new { Old = !isActive, New = isActive } })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var changed = mapper.Map<ClientDto>(client);
            await unitOfWork.CommitAsync(cancellationToken);
            return changed;
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    /// <summary>The client fields as they are stored.</summary>
    private sealed record ClientValues(string Name, string TaxNumber, string City);

    /// <summary>
    /// The request attributes have already validated the format; the values are normalized here so
    /// that what is stored never depends on how the client formatted them.
    /// </summary>
    private static ClientValues Normalize(string name, string taxNumber, string city) => new(
        UnicodeText.Compose(UserFieldNormalization.NormalizeWhitespace(name)
            ?? throw new ArgumentException("The name was not validated before the service ran.", nameof(name))),
        UserFieldNormalization.TrimToNull(taxNumber)
            ?? throw new ArgumentException("The tax number was not validated before the service ran.", nameof(taxNumber)),
        UnicodeText.Compose(UserFieldNormalization.NormalizeWhitespace(city)
            ?? throw new ArgumentException("The city was not validated before the service ran.", nameof(city))));

    /// <summary>
    /// The tax number comes first: when both are taken, also by two different clients, only its
    /// error is returned (docs/DESIGN.md, "Client and city pages"). The messages show the existing
    /// client's data as it was stored, and say so when that client is inactive. An edited client
    /// never conflicts with itself.
    /// </summary>
    private async Task ThrowIfTakenAsync(
        string taxNumberKey,
        string nameKey,
        int? editedClientId,
        CancellationToken cancellationToken)
    {
        var taxNumberHolder = await clientRepository.FindByTaxNumberKeyAsync(taxNumberKey, cancellationToken);
        if (taxNumberHolder is not null && taxNumberHolder.Id != editedClientId)
        {
            throw new BadRequestException(
                "CLIENT_TAX_NUMBER_TAKEN",
                $"Klijent sa PIB-om {taxNumberHolder.TaxNumber} već postoji: {taxNumberHolder.Name}."
                + InactiveHint(taxNumberHolder));
        }

        var nameHolder = await clientRepository.FindByNameKeyAsync(nameKey, cancellationToken);
        if (nameHolder is not null && nameHolder.Id != editedClientId)
        {
            throw new BadRequestException(
                "CLIENT_NAME_TAKEN",
                $"Klijent {nameHolder.Name} već postoji." + InactiveHint(nameHolder));
        }
    }

    /// <summary>Continues a "taken" message when the existing client is inactive; empty for an active one.</summary>
    private static string InactiveHint(Client holder) =>
        holder.IsActive ? string.Empty : " Neaktivan je. Obratite se administratoru da ga ponovo aktivira.";

    private static bool IsComparisonKeyUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteException
        && (sqliteException.Message.Contains("Clients.TaxNumberKey", StringComparison.Ordinal)
            || sqliteException.Message.Contains("Clients.NameKey", StringComparison.Ordinal));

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

    private static NotFoundException ClientNotFound() => new("CLIENT_NOT_FOUND", "Klijent nije pronađen.");

    private static void AddChange(Dictionary<string, object> changes, string field, string old, string @new)
    {
        if (!string.Equals(old, @new, StringComparison.Ordinal))
        {
            changes[field] = new { Old = old, New = @new };
        }
    }

    private static object Created<T>(T value) => new { Old = (object?)null, New = value };
}
